using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.EocLogFeature;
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

    private const decimal BalanceTolerance = 0.001m;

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
        ILoginService loginService)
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
    }

    // ════════════════════════════════════════════════════════════════════════
    // ENTRY POINT
    // ════════════════════════════════════════════════════════════════════════

    public async Task ProcessAsync(EocRequestModel model, CancellationToken cancellationToken = default)
    {
        var processingDate = DateOnly.Parse(model.coreBankingDate);
        var batchId = $"CPNPAY_{processingDate:yyyyMMdd}_{model.eocRunId:N[..8]}";

        _logger.LogInformation(
            "Coupon Payment EOD Engine started — RunId: {RunId}, Date: {Date}, BatchId: {BatchId}",
            model.eocRunId, processingDate, batchId);

        await PublishLog(model, "Initiated",
            $"Coupon Payment EOD Engine started for date {processingDate}",
            hasEnded: false, success: 0, failed: 0, isSuccess: true);

        int successCount = 0, failedCount = 0, skippedCount = 0;
        var eodRecords = new List<CouponPaymentEodRecord>();
        var schedulesToUpdate = new List<CouponSchedule>();
        var bookingsToUpdate = new List<SecurityBooking>();

        try
        {
            // ── Step 1: Identify due coupon schedules ────────────────────────
            var dueSchedules = await _couponScheduleRepo.GetAsync(s =>
                s.CouponDate == processingDate &&
                s.ProcessingStatus != CouponProcessingStatus.Completed &&
                !s.Deleted);

            if (!dueSchedules.Any())
            {
                _logger.LogInformation(
                    "Coupon Payment EOD: no due coupon schedules for {Date} — RunId: {RunId}",
                    processingDate, model.eocRunId);
                await PublishLog(model, "NoRecord",
                    $"No coupon schedules due on {processingDate}.",
                    hasEnded: true, success: 0, failed: 0, isSuccess: true);
                return;
            }

            _logger.LogInformation(
                "Coupon Payment EOD: found {Count} due schedules — RunId: {RunId}",
                dueSchedules.Count, model.eocRunId);

            // Pre-load products (keyed by SecurityCode for fast lookup)
            var securityCodes = dueSchedules.Select(s => s.SecurityCode).Distinct().ToList();
            var products = (await _productRepo.GetAsync(p => securityCodes.Contains(p.SecurityCode)))
                .ToDictionary(p => p.SecurityCode!, p => p);

            // Acquire system token once for the whole run
            var token = await _loginService.SystemUserLogin(model);
            var eodUser = Environment.GetEnvironmentVariable(EnvNames.EodUser) ?? "SYSTEM";

            // ── Step 2–10: Process each due schedule ─────────────────────────
            foreach (var schedule in dueSchedules)
            {
                if (cancellationToken.IsCancellationRequested) break;

                // Mark as processing
                schedule.ProcessingStatus = CouponProcessingStatus.Processing;
                schedulesToUpdate.Add(schedule);

                // Find active positions for this instrument
                var positions = await _bookingRepo.GetAsync(b =>
                    b.SecurityCode == schedule.SecurityCode &&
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
                if (failedCount == 0 || successCount > 0)
                {
                    schedule.ProcessingStatus = failedCount == 0
                        ? CouponProcessingStatus.Completed
                        : CouponProcessingStatus.PartiallyProcessed;
                    schedule.IsProcessed = failedCount == 0;
                    schedule.ProcessedDate = processingDate;
                    schedule.SuccessfulPayments = successCount;
                    schedule.FailedPayments = failedCount;
                    schedule.ProcessedAmount = eodRecords
                        .Where(r => r.CouponScheduleId == schedule.Id)
                        .Sum(r => r.CouponReceived);
                }
                else
                {
                    schedule.ProcessingStatus = CouponProcessingStatus.Failed;
                    schedule.FailedPayments = failedCount;
                    schedule.RetryCount++;
                }
            }

            // ── Step 5: Persist all changes ───────────────────────────────────
            if (bookingsToUpdate.Any())
                await _bookingRepo.UpdateRangeAsync(bookingsToUpdate);

            if (schedulesToUpdate.Any())
                await _couponScheduleRepo.UpdateRangeAsync(schedulesToUpdate);

            if (eodRecords.Any())
                await _eodRecordRepo.AddManyAsync(eodRecords);

            _logger.LogInformation(
                "Coupon Payment EOD Engine completed — Successful: {Success}, Failed: {Failed}, Skipped: {Skipped}, RunId: {RunId}",
                successCount, failedCount, skippedCount, model.eocRunId);

            await PublishLog(model,
                failedCount == 0 ? "Successful" : "PartialFailure",
                $"Coupon Payment EOD completed. Processed: {successCount}, Failed: {failedCount}, Skipped: {skippedCount}",
                hasEnded: true, success: successCount, failed: failedCount,
                isSuccess: failedCount == 0);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Coupon Payment EOD Engine failed — RunId: {RunId}, Date: {Date}",
                model.eocRunId, processingDate);

            // Still persist any records collected before the fatal error
            if (eodRecords.Any())
            {
                try { await _eodRecordRepo.AddManyAsync(eodRecords); } catch { /* best-effort */ }
            }

            await PublishLog(model, "Failed",
                $"Coupon Payment EOD Engine failed: {ex.Message}",
                hasEnded: true, success: successCount, failed: failedCount + 1, isSuccess: false);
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
            InitiatedByBranchCode = model.branchName ?? Guid.Empty.ToString(),
            PostedByBranchCode = model.branchName ?? Guid.Empty.ToString(),
            ApprovedByBranchCode = model.branchName ?? Guid.Empty.ToString()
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
        var totalDebits  = journal.debitEntries.Sum(d => d.debitAmount);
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
        bool hasEnded, int success, int failed, bool isSuccess)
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
            LogObjects = new List<LogObject>()
        });
    }
}
