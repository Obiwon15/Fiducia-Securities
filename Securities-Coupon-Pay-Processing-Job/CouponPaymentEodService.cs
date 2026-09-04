using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.EocLogFeature;
using RetailCore_Securities_Management.Service.Features.EodStageFeature;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using RetailCore_Securities_Management.Service.Features.LoginFeature;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace Securities_Coupon_Pay_Processing_Job;

/// <summary>
/// EOD Coupon Payment Processing Engine.
///
/// EOD Sequence: runs after Interest Engine, before Valuation Engine.
///
/// For each CouponSchedule due today:
///   1. Identify active positions holding the instrument
///   2. Read coupon due from accumulated accruals (booking.AccruedInterest)
///   3. Determine payment scenario (Normal / Partial / Missed) from IssuerAmountReceived
///   4. Post settlement journal: Dr Settlement Account / Cr Coupon Receivable
///   5. Advance coupon schedule status
///   6. Write CouponPaymentEodRecord for the full audit trail
/// After the loop, for each instrument that settled: advance the Product's Last/Next Coupon
/// Date (PRD Steps 7-8 — Next Coupon Date = the earliest future CouponSchedule).
/// </summary>
public class CouponPaymentEodService : ICouponPaymentEodService
{
    private readonly ILogger<CouponPaymentEodService> _logger;
    private readonly IGenericRepository<CouponSchedule> _couponScheduleRepo;
    private readonly IGenericRepository<SecurityBooking> _bookingRepo;
    private readonly IGenericRepository<Product> _productRepo;
    private readonly IGenericRepository<PortfolioCategory> _portfolioCategoryRepo;
    private readonly IGenericRepository<CouponAccrualAndAmortizationEod> _accrualRepo;
    private readonly IGenericRepository<CouponPaymentEodRecord> _eodRecordRepo;
    private readonly IJournalPostService _journalPostService;
    private readonly IEocLogService _eocLogService;
    private readonly ILoginService _loginService;
    private readonly IEodStageService _eodStage;

    private const decimal BalanceTolerance = 0.001m;
    // Max seconds to wait for the system-user auth token before failing the run fast.
    private const int AuthTimeoutSeconds = 45;

    public CouponPaymentEodService(
        ILogger<CouponPaymentEodService> logger,
        IGenericRepository<CouponSchedule> couponScheduleRepo,
        IGenericRepository<SecurityBooking> bookingRepo,
        IGenericRepository<Product> productRepo,
        IGenericRepository<PortfolioCategory> portfolioCategoryRepo,
        IGenericRepository<CouponAccrualAndAmortizationEod> accrualRepo,
        IGenericRepository<CouponPaymentEodRecord> eodRecordRepo,
        IJournalPostService journalPostService,
        IEocLogService eocLogService,
        ILoginService loginService,
        IEodStageService eodStage)
    {
        _logger = logger;
        _couponScheduleRepo = couponScheduleRepo;
        _bookingRepo = bookingRepo;
        _productRepo = productRepo;
        _portfolioCategoryRepo = portfolioCategoryRepo;
        _accrualRepo = accrualRepo;
        _eodRecordRepo = eodRecordRepo;
        _journalPostService = journalPostService;
        _eocLogService = eocLogService;
        _loginService = loginService;
        _eodStage = eodStage;
    }

    // ════════════════════════════════════════════════════════════════════════
    // ENTRY POINT
    // ════════════════════════════════════════════════════════════════════════

    public async Task ProcessAsync(EocRequestModel model, CancellationToken cancellationToken = default)
    {
        var processingDate = DateOnly.TryParse(model?.coreBankingDate, out var parsedDate)
            ? parsedDate
            : DateOnly.FromDateTime(DateTime.Now);
        var batchId = $"CPNPAY_{processingDate:yyyyMMdd}_{model.eocRunId.ToString("N")[..8]}";

        _logger.LogInformation(
            "Coupon Payment EOD Engine started — RunId: {RunId}, Date: {Date}, BatchId: {BatchId}, RequestPayload: {Payload}",
            model.eocRunId, processingDate, batchId, LogObjectFactory.SafeSerialize(model));

        await PublishLog(model, "Initiated",
            $"Coupon Payment EOD Engine started for date {processingDate} (RunId {model.eocRunId}, BatchId {batchId}). " +
            "Scope: coupon schedules due today with active positions. Runs after the Interest Engine, before Valuation.",
            hasEnded: false, success: 0, failed: 0, isSuccess: true,
            logObjects: new List<LogObject> { LogObjectFactory.RequestPayload(model) });

        int successCount = 0, failedCount = 0, skippedCount = 0;
        var eodRecords = new List<CouponPaymentEodRecord>();
        var schedulesToUpdate = new List<CouponSchedule>();
        var bookingsToUpdate = new List<SecurityBooking>();
        var failingStep = "initialization";
        var recordsPersisted = false;

        try
        {
            // ── Step 0: Record stage start and gate on the previous stage (Interest Engine) ──
            failingStep = "dependency gate (Interest Engine)";
            await _eodStage.BeginStageAsync(EodStage.CouponPayment, model, processingDate);
            var dependency = await _eodStage.CheckDependenciesAsync(EodStage.CouponPayment, processingDate);
            if (!dependency.CanRun)
            {
                _logger.LogWarning(
                    "Coupon Payment EOD blocked — {Message}, RunId: {RunId}", dependency.Message, model.eocRunId);
                await _eodStage.CompleteStageAsync(EodStage.CouponPayment, model, processingDate,
                    EodStageOutcome.Blocked(dependency.Message));
                await PublishLog(model, "Blocked",
                    $"Coupon Payment EOD cannot run for {processingDate} — {dependency.Message}",
                    hasEnded: true, success: 0, failed: 0, isSuccess: false, errors: dependency.Message);
                return;
            }

            // ── Step 1: Identify due coupon schedules ────────────────────────
            failingStep = "identify due coupon schedules";
            var dueSchedules = await _couponScheduleRepo.GetAsync(s =>
                s.CouponDate == processingDate &&
                s.ProcessingStatus != CouponProcessingStatus.Completed &&
                !s.Deleted);

            if (!dueSchedules.Any())
            {
                _logger.LogInformation(
                    "Coupon Payment EOD: no due coupon schedules for {Date} — RunId: {RunId}",
                    processingDate, model.eocRunId);
                await _eodStage.CompleteStageAsync(EodStage.CouponPayment, model, processingDate,
                    EodStageOutcome.NoRecord($"No coupon schedules due on {processingDate}."));
                await PublishLog(model, "NoRecord",
                    $"No coupon schedules due on {processingDate}.",
                    hasEnded: true, success: 0, failed: 0, isSuccess: true);
                return;
            }

            _logger.LogInformation(
                "Coupon Payment EOD: found {Count} due schedule(s) for {Date} — RunId: {RunId}",
                dueSchedules.Count, processingDate, model.eocRunId);

            // Pre-load products (keyed by SecurityCode for fast lookup)
            failingStep = "pre-load products and acquire system token";
            var securityCodes = dueSchedules.Select(s => s.SecurityCode).Distinct().ToList();
            var products = (await _productRepo.GetAsync(p => securityCodes.Contains(p.SecurityCode)))
                .ToDictionary(p => p.SecurityCode!, p => p);

            // Instruments whose coupon SETTLED this run — their Product statistics (Last/Next Coupon
            // Date, PRD Steps 7-8) are rolled forward after the processing loop.
            var settledInstruments = new HashSet<string>();
            var productsToUpdate = new List<Product>();
            // Guards against double-posting a booking's coupon within a SINGLE run — the persisted
            // idempotency check below can't see records from this run (they persist only at the end).
            var processedThisRun = new HashSet<(Guid BookingId, DateOnly CouponDate)>();

            // Acquire system token once for the whole run — bounded so a hung/unreachable auth
            // service fails fast with a terminal "Failed" instead of an indefinite "Processing".
            var loginTask = _loginService.SystemUserLogin(model);
            if (await Task.WhenAny(loginTask, Task.Delay(TimeSpan.FromSeconds(AuthTimeoutSeconds))) != loginTask)
                throw new TimeoutException(
                    $"System-user login did not respond within {AuthTimeoutSeconds}s — the auth service " +
                    "(AUTH_SERVICE_API_URL) is unreachable or slow from this environment.");
            var token = await loginTask;
            var eodUser = Environment.GetEnvironmentVariable(EnvNames.EodUser) ?? "SYSTEM";

            // ── Step 2–10: Process each due schedule ─────────────────────────
            foreach (var schedule in dueSchedules)
            {
                if (cancellationToken.IsCancellationRequested) break;

                // Mark as processing
                schedule.ProcessingStatus = CouponProcessingStatus.Processing;
                schedulesToUpdate.Add(schedule);

                // Load the booking THIS schedule belongs to. A CouponSchedule is per-booking
                // (SecurityBookingId), so an instrument with N holdings has N schedules due today —
                // keying on SecurityCode pulled ALL N bookings into EVERY schedule, settling each booking
                // N times: double journal posting (double payment), duplicate CouponPaymentEodRecords,
                // and an EF "another instance with the same key is already being tracked" conflict on the
                // batched booking update. Key on the schedule's own SecurityBookingId instead.
                var positions = await _bookingRepo.GetAsync(b =>
                    b.Id == schedule.SecurityBookingId &&
                    b.FaceValue > 0 &&
                    b.MaturityDate > processingDate &&
                    !b.Deleted);

                if (!positions.Any())
                {
                    _logger.LogInformation(
                        "Coupon Payment EOD: no active positions for {Code} on {Date} — skipping",
                        schedule.SecurityCode, processingDate);
                    schedule.ProcessingStatus = CouponProcessingStatus.Completed;
                    schedule.IsProcessed = true;
                    schedule.ProcessedDate = processingDate;
                    skippedCount++;
                    continue;
                }

                products.TryGetValue(schedule.SecurityCode, out var product);

                foreach (var booking in positions)
                {
                    var record = new CouponPaymentEodRecord
                    {
                        Id = Guid.NewGuid(),
                        RunId = model.eocRunId,
                        BatchId = batchId,
                        ProcessingDate = processingDate,
                        ProcessingTimestamp = DateTime.UtcNow,
                        CouponScheduleId = schedule.Id,
                        BookingId = booking.Id,
                        InstrumentName = product?.InstrumentName,
                        ISIN = product?.ISIN,
                        SecurityCode = booking.SecurityCode,
                        Currency = booking.Currency,
                        Portfolio = booking.Portfolio_Type_Category,
                        SubPortfolioId = booking.SubPortfolioId,
                        CouponDate = schedule.CouponDate,
                        Created_By = eodUser
                    };

                    try
                    {
                        // ── In-run guard (prevents double payment WITHIN this run) ───────
                        // The persisted check below cannot see records from THIS run (batched, saved at
                        // the end), so a booking reached twice in one run — e.g. a duplicate schedule for
                        // the same booking — would double-post. Skip the second occurrence.
                        if (!processedThisRun.Add((booking.Id, schedule.CouponDate)))
                        {
                            record.PaymentStatus = CouponPaymentEodStatus.Skipped;
                            record.ErrorMessage = "Already processed earlier in this run — skipped to avoid double payment";
                            eodRecords.Add(record);
                            skippedCount++;
                            continue;
                        }

                        // ── Idempotency guard (prevents double payment) ───────
                        // A schedule left Partial/Failed is re-runnable, and settlement journals
                        // post per-booking BEFORE the batched AccruedInterest reduction persists.
                        // If a prior run already settled this booking for this coupon date, re-posting
                        // would double the journal and the receivable clearance — so skip it.
                        // (This engine does not model incremental top-ups; a partially-settled
                        // booking is treated as already handled for the date.)
                        var priorSettlement = await _eodRecordRepo.GetBy(r =>
                            r.BookingId == booking.Id &&
                            r.CouponDate == schedule.CouponDate &&
                            (r.PaymentStatus == CouponPaymentEodStatus.Settled ||
                             r.PaymentStatus == CouponPaymentEodStatus.PartiallySettled) &&
                            !r.Deleted);

                        if (priorSettlement != null)
                        {
                            _logger.LogInformation(
                                "Coupon Payment EOD: booking {Id} already settled for coupon {Date} " +
                                "(record {Rec}, run {Run}) — skipping to avoid double payment",
                                booking.Id, schedule.CouponDate, priorSettlement.Id, priorSettlement.RunId);
                            record.CouponDue = priorSettlement.CouponDue;
                            record.CouponReceived = 0;
                            record.PaymentStatus = CouponPaymentEodStatus.Skipped;
                            record.ErrorMessage =
                                $"Already settled on {priorSettlement.ProcessingDate} (record {priorSettlement.Id}); " +
                                "skipped to avoid double payment";
                            eodRecords.Add(record);
                            skippedCount++;
                            continue;
                        }

                        // ── Step 3: Verify Interest Engine completion ─────────
                        var accrualExists = await _accrualRepo.GetBy(a =>
                            a.SecurityBookingId == booking.Id &&
                            a.AccrualDate == processingDate);

                        if (accrualExists == null)
                        {
                            _logger.LogWarning(
                                "Coupon Payment EOD: Interest Engine accrual not found for BookingId: {Id}, Date: {Date} — skipped",
                                booking.Id, processingDate);
                            record.PaymentStatus = CouponPaymentEodStatus.Skipped;
                            record.ErrorMessage = "Interest Engine accrual record not found for processing date";
                            eodRecords.Add(record);
                            skippedCount++;
                            continue;
                        }

                        // ── Step 4 & 5: Determine coupon due ─────────────────
                        // AccruedInterest on the booking = total receivable built up by Interest Engine
                        var couponDue = booking.AccruedInterest;

                        if (couponDue <= 0)
                        {
                            _logger.LogInformation(
                                "Coupon Payment EOD: zero accrued interest for BookingId: {Id} — skipped",
                                booking.Id);
                            record.CouponDue = 0;
                            record.PaymentStatus = CouponPaymentEodStatus.Skipped;
                            record.ErrorMessage = "Accrued interest is zero";
                            eodRecords.Add(record);
                            skippedCount++;
                            continue;
                        }

                        // ── Step 6: Determine payment scenario ────────────────
                        var couponReceived = schedule.IssuerAmountReceived ?? couponDue;

                        var scenario = couponReceived >= couponDue
                            ? CouponPaymentScenario.Normal
                            : couponReceived > 0
                                ? CouponPaymentScenario.Partial
                                : CouponPaymentScenario.Missed;

                        var outstanding = Math.Max(0, couponDue - couponReceived);

                        record.CouponDue = couponDue;
                        record.CouponReceived = couponReceived;
                        record.OutstandingCoupon = outstanding;
                        record.PaymentScenario = scenario;

                        // Resolve GL mapping
                        var glMapping = await ResolveGlMapping(booking, product);
                        if (glMapping == null)
                        {
                            _logger.LogWarning(
                                "Coupon Payment EOD: GL mapping not found for BookingId: {Id} — skipped",
                                booking.Id);
                            record.PaymentStatus = CouponPaymentEodStatus.Failed;
                            record.ErrorMessage = "PortfolioCategory GL mapping not found";
                            eodRecords.Add(record);
                            failedCount++;
                            continue;
                        }

                        record.SettlementAccount = glMapping.CBN_NostroAccount;
                        record.CouponReceivableAccount = glMapping.CouponRecievableAccount;

                        if (scenario == CouponPaymentScenario.Missed)
                        {
                            // Spec Scenario 3: no journal, receivable stays open
                            _logger.LogWarning(
                                "Coupon Payment EOD: MISSED payment for {Code}, BookingId: {Id}, CouponDue: {Due}",
                                booking.SecurityCode, booking.Id, couponDue);
                            record.PaymentStatus = CouponPaymentEodStatus.Defaulted;
                            eodRecords.Add(record);
                            failedCount++;
                            continue;
                        }

                        // ── Post settlement journal ───────────────────────────
                        // Dr Settlement Account (Nostro) / Cr Coupon Receivable
                        var (journalRef, journalPayload, journalResponse) =
                            await PostSettlementJournal(
                                glMapping, booking, product, couponReceived,
                                processingDate, eodUser, model, token.access);

                        record.JournalReference = journalRef;
                        record.JournalPayload = journalPayload;
                        record.JournalResponse = journalResponse;
                        record.PaymentStatus = scenario == CouponPaymentScenario.Normal
                            ? CouponPaymentEodStatus.Settled
                            : CouponPaymentEodStatus.PartiallySettled;

                        eodRecords.Add(record);

                        // ── Update booking AccruedInterest ────────────────────
                        // Clear or reduce accrued interest by amount received
                        booking.AccruedInterest = Math.Max(0, booking.AccruedInterest - couponReceived);
                        bookingsToUpdate.Add(booking);

                        _logger.LogInformation(
                            "Coupon Payment EOD: processed {Scenario} for {Code} BookingId: {Id}, " +
                            "Due: {Due}, Received: {Received}, Outstanding: {Outstanding}, RunId: {RunId}",
                            scenario, booking.SecurityCode, booking.Id, couponDue, couponReceived, outstanding, model.eocRunId);

                        successCount++;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex,
                            "Coupon Payment EOD: error processing BookingId: {Id}, RunId: {RunId}",
                            booking.Id, model.eocRunId);
                        record.PaymentStatus = CouponPaymentEodStatus.Failed;
                        record.ErrorMessage = ex.Message;
                        eodRecords.Add(record);
                        failedCount++;
                    }
                }

                // ── Step 7: Advance coupon schedule ──────────────────────────
                // Outcome is scoped to THIS schedule's own records — the run-wide
                // successCount/failedCount tallies bleed across schedules and must not
                // drive a single schedule's status.
                var scheduleRecords = eodRecords.Where(r => r.CouponScheduleId == schedule.Id).ToList();
                var scheduleSuccess = scheduleRecords.Count(r =>
                    r.PaymentStatus is CouponPaymentEodStatus.Settled or CouponPaymentEodStatus.PartiallySettled);
                var scheduleFailed = scheduleRecords.Count(r =>
                    r.PaymentStatus is CouponPaymentEodStatus.Failed or CouponPaymentEodStatus.Defaulted);

                if (scheduleFailed == 0)
                {
                    // No hard failures — every position settled or was legitimately skipped
                    // (zero coupon due). Skips do not count as failures.
                    schedule.ProcessingStatus = CouponProcessingStatus.Completed;
                    schedule.IsProcessed = true;
                    schedule.ProcessedDate = processingDate;
                    schedule.SuccessfulPayments = scheduleSuccess;
                    schedule.FailedPayments = 0;
                    schedule.ProcessedAmount = scheduleRecords.Sum(r => r.CouponReceived);

                    // PRD Step 7: "Once coupon settles successfully" — roll this instrument's Product
                    // dates (below). Guarded on an actual settlement (a schedule that only SKIPPED,
                    // e.g. zero coupon due, completes but pays nothing, so its dates should not move).
                    if (scheduleSuccess > 0)
                        settledInstruments.Add(schedule.SecurityCode);
                }
                else if (scheduleSuccess > 0)
                {
                    schedule.ProcessingStatus = CouponProcessingStatus.PartiallyProcessed;
                    schedule.IsProcessed = false;
                    schedule.ProcessedDate = processingDate;
                    schedule.SuccessfulPayments = scheduleSuccess;
                    schedule.FailedPayments = scheduleFailed;
                    schedule.ProcessedAmount = scheduleRecords.Sum(r => r.CouponReceived);
                }
                else
                {
                    schedule.ProcessingStatus = CouponProcessingStatus.Failed;
                    schedule.SuccessfulPayments = 0;
                    schedule.FailedPayments = scheduleFailed;
                    schedule.RetryCount++;
                }
            }

            // ── Step 7/8: Advance instrument coupon statistics ────────────────────
            // For each instrument whose coupon settled this run, set Last Coupon Date to the settled
            // date and roll Next Coupon Date to the next scheduled coupon (null once the final coupon
            // before maturity has been paid). Coupon dates are pre-generated one CouponSchedule per
            // period, so the next date is the earliest FUTURE schedule for the instrument — the source
            // of truth, rather than recomputing from CouponFrequency.
            failingStep = "advance instrument coupon dates (Last/Next Coupon Date)";
            if (settledInstruments.Any())
            {
                var futureSchedules = await _couponScheduleRepo.GetAsync(s =>
                    settledInstruments.Contains(s.SecurityCode) && s.CouponDate > processingDate);

                foreach (var code in settledInstruments)
                {
                    if (!products.TryGetValue(code, out var product) || product == null) continue;

                    var nextCouponDate = futureSchedules
                        .Where(s => s.SecurityCode == code)
                        .OrderBy(s => s.CouponDate)
                        .Select(s => (DateOnly?)s.CouponDate)
                        .FirstOrDefault();

                    product.LastCouponDate = processingDate;   // the coupon that just settled
                    product.NextCouponDate = nextCouponDate;   // next scheduled coupon, or null if none remain
                    productsToUpdate.Add(product);
                }
            }

            // ── Step 5: Persist all changes ───────────────────────────────────
            failingStep = "persist bookings, schedules, products and coupon payment records";
            if (bookingsToUpdate.Any())
                await _bookingRepo.UpdateRangeAsync(bookingsToUpdate);

            if (schedulesToUpdate.Any())
                await _couponScheduleRepo.UpdateRangeAsync(schedulesToUpdate);

            if (productsToUpdate.Any())
                await _productRepo.UpdateRangeAsync(productsToUpdate);

            if (eodRecords.Any())
                await _eodRecordRepo.AddManyAsync(eodRecords);
            recordsPersisted = true;

            // ── Build a rich, per-record activity log ─────────────────────────
            var settled = eodRecords.Count(r => r.PaymentStatus == CouponPaymentEodStatus.Settled);
            var partial = eodRecords.Count(r => r.PaymentStatus == CouponPaymentEodStatus.PartiallySettled);
            var defaulted = eodRecords.Count(r => r.PaymentStatus == CouponPaymentEodStatus.Defaulted);
            var failedItems = eodRecords.Where(r => r.PaymentStatus == CouponPaymentEodStatus.Failed).ToList();

            var totalDue = eodRecords.Sum(r => r.CouponDue);
            var totalReceived = eodRecords.Sum(r => r.CouponReceived);
            var totalOutstanding = eodRecords.Sum(r => r.OutstandingCoupon);

            // Headline buckets, shared by the stage completion AND the activity log so they never
            // diverge. A Defaulted coupon (issuer did not pay) is a business exception the run must
            // surface — it counts as a non-clean outcome, NOT a success. (Previously the activity log
            // reported defaulted coupons under `successCount` and marked the run "Successful", while
            // the stage row was correctly CompletedWithErrors — the two disagreed.)
            var couponProcessed = settled + partial;
            var couponFailed = failedItems.Count + defaulted;

            var errorSummary = (defaulted > 0 || failedItems.Any())
                ? string.Join(" | ", eodRecords
                    .Where(r => r.PaymentStatus is CouponPaymentEodStatus.Failed or CouponPaymentEodStatus.Defaulted)
                    .Select(r => $"{r.SecurityCode}/{r.BookingId}: {DeriveStep(r)}{(r.ErrorMessage != null ? " — " + r.ErrorMessage : "")}"))
                : null;

            var summaryMessage =
                $"Coupon Payment EOD completed for {processingDate:dd-MMM-yyyy} (RunId {model.eocRunId}, BatchId {batchId}). " +
                $"Schedules due: {dueSchedules.Count}. Positions treated: {eodRecords.Count}. " +
                $"Settled: {settled}, Partial: {partial}, Defaulted: {defaulted}, Failed: {failedItems.Count}, Skipped: {skippedCount}. " +
                $"Coupon due: {totalDue:N2}, received: {totalReceived:N2}, outstanding: {totalOutstanding:N2}.";

            _logger.LogInformation(
                "Coupon Payment EOD Engine completed — Date: {Date}, Settled: {Settled}, Partial: {Partial}, " +
                "Defaulted: {Defaulted}, Failed: {Failed}, Skipped: {Skipped}, Received: {Received:N2}, RunId: {RunId}",
                processingDate, settled, partial, defaulted, failedItems.Count, skippedCount, totalReceived, model.eocRunId);

            await _eodStage.CompleteStageAsync(EodStage.CouponPayment, model, processingDate, new EodStageOutcome
            {
                Eligible = eodRecords.Count,
                Processed = couponProcessed,
                Skipped = skippedCount,
                Failed = couponFailed,
                Details = summaryMessage,
                FailureReason = errorSummary
            });

            await PublishLog(model,
                couponFailed == 0 ? "Successful" : "PartialFailure",
                summaryMessage,
                hasEnded: true, success: couponProcessed, failed: couponFailed,
                isSuccess: couponFailed == 0,
                logObjects: MapToLogObjects(eodRecords),
                errors: errorSummary);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Coupon Payment EOD Engine failed — RunId: {RunId}, Date: {Date}, Step: {Step}, Error: {Error}",
                model.eocRunId, processingDate, failingStep, ex.Message);

            await _eodStage.CompleteStageAsync(EodStage.CouponPayment, model, processingDate,
                EodStageOutcome.Failure($"{failingStep}: {ex.Message}"));

            // Persist any records collected before the fatal error so the audit trail is not lost —
            // but only if the normal persist step did not already run (avoid duplicate rows).
            if (eodRecords.Any() && !recordsPersisted)
            {
                try { await _eodRecordRepo.AddManyAsync(eodRecords); }
                catch (Exception persistEx)
                {
                    _logger.LogError(persistEx,
                        "Coupon Payment EOD: failed to persist {Count} record(s) after fatal error — RunId: {RunId}",
                        eodRecords.Count, model.eocRunId);
                }
            }

            await PublishLog(model, "Failed",
                $"Coupon Payment EOD Engine failed for {processingDate} (RunId {model.eocRunId}) " +
                $"at step '{failingStep}': {ex.Message}",
                hasEnded: true, success: successCount, failed: failedCount + 1, isSuccess: false,
                logObjects: MapToLogObjects(eodRecords),
                errors: $"{failingStep}: {ex}");
        }
    }

    // ════════════════════════════════════════════════════════════════════════
    // JOURNAL POSTING
    // ════════════════════════════════════════════════════════════════════════

    private async Task<(string journalRef, string journalPayload, string journalResponse)> PostSettlementJournal(
        PortfolioCategory glMapping,
        SecurityBooking booking,
        Product product,
        decimal couponReceived,
        DateOnly processingDate,
        string eodUser,
        EocRequestModel model,
        string accessToken)
    {
        var instrumentName = product?.InstrumentName ?? booking.SecurityCode;

        if (string.IsNullOrWhiteSpace(glMapping.CBN_NostroAccount))
            throw new ValidationException(
                $"CBN_NostroAccount (Settlement Account) not configured on PortfolioCategory for {booking.SecurityCode}");

        if (string.IsNullOrWhiteSpace(glMapping.CouponRecievableAccount))
            throw new ValidationException(
                $"CouponRecievableAccount not configured on PortfolioCategory for {booking.SecurityCode}");

        // Spec: Dr Settlement Account (Nostro) / Cr Coupon Receivable
        var journal = new JournalPostModel
        {
            requestId = Guid.NewGuid().ToString(),
            currencyCode = booking.Currency ?? "NGN",
            reconciliationRemarks =
                $"Coupon settlement — {instrumentName} — {processingDate:dd-MMM-yyyy}",
            transactionCategory = TransactionCategory.SI,
            transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
            valueDate = processingDate,
            ChannelId = "CPNPAY_001",
            approvedBy = eodUser,
            postedBy = eodUser,
            InitiatedBy = eodUser,
            InitiatedByBranchCode = model.ResolveJournalBranchCode(),
            PostedByBranchCode = model.ResolveJournalBranchCode(),
            ApprovedByBranchCode = model.ResolveJournalBranchCode()
        };

        // Dr Settlement Account — cash received from issuer
        journal.AddDebitEntry(new Debitentry
        {
            debitAccountNumber = glMapping.CBN_NostroAccount,
            debitAmount = couponReceived,
            debitNarration = $"Coupon received from issuer — {instrumentName}"
        });

        // Cr Coupon Receivable — clear the receivable
        journal.AddCreditEntry(new Creditentry
        {
            creditAccountNumber = glMapping.CouponRecievableAccount,
            creditAmount = couponReceived,
            creditNarration = $"Coupon receivable cleared — {instrumentName}"
        });

        // Validate balance
        var totalDebits = journal.debitEntries.Sum(d => d.debitAmount);
        var totalCredits = journal.creditEntries.Sum(c => c.creditAmount);
        if (Math.Abs(totalDebits - totalCredits) > BalanceTolerance)
            throw new ValidationException(
                $"Coupon settlement journal does not balance. DR: {totalDebits}, CR: {totalCredits}");

        var serializedPayload = JsonSerializer.Serialize(journal);
        var result = await _journalPostService.PostJournal(journal, null, accessToken);
        var serializedResponse = JsonSerializer.Serialize(result);

        _logger.LogInformation(
            "Coupon settlement journal posted — BookingId: {Id}, Amount: {Amount}, JournalRef: {Ref}, RunId: {RunId}",
            booking.Id, couponReceived, result.value?.transactionId, model.eocRunId);

        return (result.value?.transactionId, serializedPayload, serializedResponse);
    }

    // ════════════════════════════════════════════════════════════════════════
    // HELPERS
    // ════════════════════════════════════════════════════════════════════════

    private async Task<PortfolioCategory?> ResolveGlMapping(SecurityBooking booking, Product product)
    {
        if (product?.InterestBearingInstrumentType == null) return null;

        var matches = await _portfolioCategoryRepo.GetAsync(c =>
            c.Category == booking.Portfolio_Type_Category &&
            c.Sub_Category == product.InterestBearingInstrumentType.Value &&
            !c.Deleted);

        return matches.FirstOrDefault();
    }

    private async Task PublishLog(EocRequestModel model, string status, string message,
        bool hasEnded, int success, int failed, bool isSuccess,
        List<LogObject>? logObjects = null, string? errors = null)
    {
        await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
        {
            RequestModel = model,
            ActivityStatus = status,
            LogMessage = message,
            LogLevel = (isSuccess ? LogLevel.Information : LogLevel.Error).ToString(),
            AuditLogToken = "Null",
            ImpactedDatabaseTables = new List<string>
                { "CouponSchedules", "SecurityBookings", "CouponPaymentEodRecords" },
            HasActivityRunEnded = hasEnded,
            TotalSuccessful = success,
            TotalFailed = failed,
            IsSuccess = isSuccess,
            Errors = errors,
            LogObjects = logObjects ?? new List<LogObject>()
        });
    }

    /// <summary>
    /// Projects each coupon settlement record into a structured LogObject so the activity log
    /// carries the key details of every record treated — instrument, coupon due/received/outstanding,
    /// the GL accounts, the scenario/outcome, and (for records that posted) the serialized settlement
    /// journal request and response.
    /// </summary>
    private static List<LogObject> MapToLogObjects(IEnumerable<CouponPaymentEodRecord> records) =>
        records.Select(r => new LogObject
        {
            accountNumber = r.SettlementAccount,
            interestAccrualLedgerCode = r.CouponReceivableAccount,
            interestExpenseLedgerCode = r.SettlementAccount,
            amount = r.CouponReceived,
            amountToAccrue = r.CouponDue,
            availableBalance = r.OutstandingCoupon,
            securityCode = r.SecurityCode,
            instrumentName = r.InstrumentName,
            bookingId = r.BookingId.ToString(),
            transactionId = r.CouponScheduleId.ToString(),
            recordStatus = r.PaymentStatus.ToString(),
            processingStep = DeriveStep(r),
            journalReference = r.JournalReference,
            journalRequest = r.JournalPayload,
            journalResponse = r.JournalResponse,
            reasonForFailure = r.ErrorMessage
        }).ToList();

    /// <summary>
    /// Names the pipeline step each record reached, so a reader can see exactly where a coupon
    /// settled, was skipped, defaulted, or failed — without cross-referencing the code.
    /// </summary>
    private static string DeriveStep(CouponPaymentEodRecord r) => r.PaymentStatus switch
    {
        CouponPaymentEodStatus.Settled => "Settled: full coupon received, journal posted",
        CouponPaymentEodStatus.PartiallySettled => "Partially settled: partial receipt, journal posted",
        CouponPaymentEodStatus.Defaulted => "Defaulted: no coupon received (Scenario 3), receivable left open",
        CouponPaymentEodStatus.Skipped => r.ErrorMessage != null && r.ErrorMessage.Contains("Interest Engine")
            ? "Skipped: Interest Engine accrual missing (Step 3 gate)"
            : "Skipped: no accrued coupon due",
        CouponPaymentEodStatus.Failed => r.ErrorMessage != null && r.ErrorMessage.Contains("GL mapping")
            ? "Failed at: resolve GL mapping"
            : "Failed at: post settlement journal",
        _ => "Unknown"
    };
}
