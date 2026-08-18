using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.EocLogFeature;
using RetailCore_Securities_Management.Service.Features.EodStageFeature;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using RetailCore_Securities_Management.Service.Features.LoginFeature;
using RetailCore_Securities_Management.Service.Util;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.Json;

namespace Securities_OCI_Recycling_Job.Services
{
    /// <summary>
    /// OCI Recycling Engine — FVOCI Only.
    ///
    /// Runs AFTER the Valuation Engine and BEFORE Impairment Engine / Snapshot &amp; Freeze.
    ///
    /// For each settled FVOCI sell that has not yet been recycled:
    ///   1. Compute RecyclingRatio = FaceValueSold / OpeningFaceValue
    ///   2. OCIRecycled = AccumulatedOCI × RecyclingRatio
    ///   3. Post journal: DR/CR OCI Reserve ↔ Realised P&amp;L
    ///   4. Reduce the holding's OCI reserve by the recycled amount
    ///   5. Mark the transaction as OciRecycled = true
    ///
    /// Multiple sells on the same day are processed sequentially in Created_At order;
    /// the running OCI balance reduces progressively after each sell.
    /// </summary>
    public class OciRecyclingService : IOciRecyclingService
    {
        private readonly ILogger<OciRecyclingService> _logger;
        private readonly IGenericRepository<SecurityBooking> _bookingRepo;
        private readonly IGenericRepository<SecurityTransaction> _transactionRepo;
        private readonly IGenericRepository<Product> _productRepo;
        private readonly IGenericRepository<PortfolioCategory> _portfolioCategoryRepo;
        private readonly IGenericRepository<OciRecyclingRecord> _ociRecordRepo;
        private readonly IGenericRepository<SecurityValuationEodEntry> _valuationRepo;
        private readonly IJournalPostService _journalPostService;
        private readonly IEocLogService _eocLogService;
        private readonly ILoginService _loginService;
        private readonly IEodStageService _eodStage;

        private const decimal BalanceTolerance = 0.000001m;
        private const decimal MinRecyclingThreshold = 0.01m;
        // Max seconds to wait for the system-user auth token before failing the run fast.
        private const int AuthTimeoutSeconds = 45;

        public OciRecyclingService(
            ILogger<OciRecyclingService> logger,
            IGenericRepository<SecurityBooking> bookingRepo,
            IGenericRepository<SecurityTransaction> transactionRepo,
            IGenericRepository<Product> productRepo,
            IGenericRepository<PortfolioCategory> portfolioCategoryRepo,
            IGenericRepository<OciRecyclingRecord> ociRecordRepo,
            IGenericRepository<SecurityValuationEodEntry> valuationRepo,
            IJournalPostService journalPostService,
            IEocLogService eocLogService,
            ILoginService loginService,
            IEodStageService eodStage)
        {
            _logger = logger;
            _bookingRepo = bookingRepo;
            _transactionRepo = transactionRepo;
            _productRepo = productRepo;
            _portfolioCategoryRepo = portfolioCategoryRepo;
            _ociRecordRepo = ociRecordRepo;
            _valuationRepo = valuationRepo;
            _journalPostService = journalPostService;
            _eocLogService = eocLogService;
            _loginService = loginService;
            _eodStage = eodStage;
        }

        // ════════════════════════════════════════════════════════════════════════
        // ENTRY POINT
        // ════════════════════════════════════════════════════════════════════════

        public async Task ProcessAsync(EocRequestModel model)
        {
            var processingDate = DateOnly.TryParse(model?.coreBankingDate, out var parsedDate)
         ? parsedDate
         : DateOnly.FromDateTime(DateTime.Now);

            _logger.LogInformation(
                "OCI Recycling Engine started — RunId: {RunId}, Date: {Date}, RequestPayload: {Payload}",
                model.eocRunId, processingDate, LogObjectFactory.SafeSerialize(model));

            await PublishLog(model, "Initiated",
                $"OCI Recycling Engine started for date {processingDate} (RunId {model.eocRunId}). " +
                "Scope: settled FVOCI sells not yet recycled.",
                hasEnded: false, success: 0, failed: 0, isSuccess: true,
                logObjects: new List<LogObject> { LogObjectFactory.RequestPayload(model) });

            // Hoisted so the fatal-error handler can still report progress and persist the audit trail.
            int successCount = 0;
            int failedCount = 0;
            int pendingCount = 0;
            var ociRecords = new List<OciRecyclingRecord>();
            var failingStep = "initialization";
            var recordsPersisted = false;
            var valuationPartial = false;

            try
            {
                // ── 0. Record stage start and gate on the previous stage (Valuation) ──
                failingStep = "dependency gate (Valuation)";
                await _eodStage.BeginStageAsync(EodStage.OciRecycling, model, processingDate);
                var dependency = await _eodStage.CheckDependenciesAsync(EodStage.OciRecycling, processingDate);
                if (!dependency.CanRun)
                {
                    _logger.LogWarning(
                        "OCI Recycling blocked — {Message}, RunId: {RunId}", dependency.Message, model.eocRunId);
                    await _eodStage.CompleteStageAsync(EodStage.OciRecycling, model, processingDate,
                        EodStageOutcome.Blocked(dependency.Message));
                    await PublishLog(model, "Blocked",
                        $"OCI Recycling cannot run for {processingDate} — {dependency.Message}",
                        hasEnded: true, success: 0, failed: 0, isSuccess: false, errors: dependency.Message);
                    return;
                }
                // If Valuation completed only partially, verify each holding's own valuation before
                // recycling it — skip-and-flag holdings whose OCI reserve was not refreshed.
                valuationPartial = dependency.PartialStages.Any(p => p.Contains("Valuation"));

                // ── 1. Find all settled FVOCI sells not yet recycled ─────────────
                failingStep = "load pending settled FVOCI sells";
                var pendingSells = await _transactionRepo.GetAsync(t =>
                    t.BookingTransactionType == BookingTransactionType.Sell &&
                    t.SettlementStatus == SettlementStatus.Settled &&
                    !t.OciRecycled &&
                    !t.Deleted);

                if (!pendingSells.Any())
                {
                    _logger.LogInformation(
                        "OCI Recycling: no pending settled FVOCI sells found — RunId: {RunId}", model.eocRunId);
                    await _eodStage.CompleteStageAsync(EodStage.OciRecycling, model, processingDate,
                        EodStageOutcome.NoRecord("No pending settled FVOCI sells requiring OCI recycling."));
                    await PublishLog(model, "NoRecord",
                        "No pending settled FVOCI sells requiring OCI recycling.",
                        hasEnded: true, success: 0, failed: 0, isSuccess: true);
                    return;
                }

                _logger.LogInformation(
                    "OCI Recycling: {Count} pending settled FVOCI sell(s) found — RunId: {RunId}",
                    pendingSells.Count, model.eocRunId);

                // ── 2. Fetch the corresponding FVOCI holdings ────────────────────
                failingStep = "load matching FVOCI holdings";
                var bookingIds = pendingSells.Select(t => t.SecurityBookingId).Distinct().ToList();

                var fvociBookings = await _bookingRepo.GetAsync(b =>
                    bookingIds.Contains(b.Id) &&
                    b.Portfolio_Type_Category == Portfolio_Type_Category.FVOCI &&
                    b.FaceValue >= 0 &&   // FVOCI shorts are not allowed (PRD: eligibility)
                    !b.Deleted);

                if (!fvociBookings.Any())
                {
                    _logger.LogInformation(
                        "OCI Recycling: no eligible FVOCI holdings matched pending sells — RunId: {RunId}", model.eocRunId);
                    await _eodStage.CompleteStageAsync(EodStage.OciRecycling, model, processingDate,
                        EodStageOutcome.NoRecord("Pending sells found but no matching FVOCI holdings with FaceValue >= 0."));
                    await PublishLog(model, "NoRecord",
                        "Pending sells found but no matching FVOCI holdings with FaceValue >= 0.",
                        hasEnded: true, success: 0, failed: 0, isSuccess: true);
                    return;
                }

                // ── 3. Pre-load products and GL mappings ─────────────────────────
                failingStep = "pre-load products and acquire system token";
                var productIds = fvociBookings.Select(b => b.ProductId).Distinct().ToList();
                var products = (await _productRepo.GetAsync(p => productIds.Contains(p.Id)))
                    .ToDictionary(p => p.Id, p => p);

                // Build a token once — reused for every journal posting in this run. Bounded so a
                // hung/unreachable auth service fails fast with a terminal "Failed".
                var loginTask = _loginService.SystemUserLogin(model);
                if (await Task.WhenAny(loginTask, Task.Delay(TimeSpan.FromSeconds(AuthTimeoutSeconds))) != loginTask)
                    throw new TimeoutException(
                        $"System-user login did not respond within {AuthTimeoutSeconds}s — the auth service " +
                        "(AUTH_SERVICE_API_URL) is unreachable or slow from this environment.");
                var token = await loginTask;
                var eodUser = Environment.GetEnvironmentVariable(EnvNames.EodUser) ?? "SYSTEM";

                // When the Valuation stage completed with errors, load the set of holdings that WERE
                // valued successfully today, so we can skip recycling any whose reserve is stale.
                HashSet<Guid> valuedOk = null;
                if (valuationPartial)
                {
                    valuedOk = (await _valuationRepo.GetAsync(v =>
                            v.BusinessDate == processingDate && v.IsSuccessful && !v.Deleted))
                        .Select(v => v.SecurityBookingId)
                        .ToHashSet();
                }

                _logger.LogInformation(
                    "OCI Recycling: matched {Bookings} eligible FVOCI holding(s) for {Sells} pending sell(s) — RunId: {RunId}",
                    fvociBookings.Count, pendingSells.Count, model.eocRunId);

                // ── 4. Process each eligible booking ─────────────────────────────
                failingStep = "process FVOCI holdings";
                var bookingsToUpdate = new List<SecurityBooking>();
                var transactionsToUpdate = new List<SecurityTransaction>();

                foreach (var booking in fvociBookings)
                {
                    try
                    {
                        // Sells for this booking, oldest first (PRD Case C)
                        var bookingSells = pendingSells
                            .Where(t => t.SecurityBookingId == booking.Id)
                            .OrderBy(t => t.Created_At)
                            .ToList();

                        if (!bookingSells.Any()) continue;

                        // Resolve GL mapping (Category + Sub_Category — must match both)
                        if (!products.TryGetValue(booking.ProductId, out var product))
                        {
                            _logger.LogWarning(
                                "OCI Recycling: product not found for BookingId: {BookingId} — skipped", booking.Id);
                            foreach (var sell in bookingSells)
                            {
                                ociRecords.Add(BuildRecord(model.eocRunId, processingDate, booking, sell,
                                    product: null, glMapping: null,
                                    openingFaceValue: 0, recyclingRatio: 0,
                                    openingOci: 0, ociRecycledAmount: 0, remainingOci: 0,
                                    recyclingType: OciRecyclingType.ZeroReserve,
                                    status: OciRecyclingStatus.Failed,
                                    error: "Product not found"));
                            }
                            failedCount += bookingSells.Count;
                            continue;
                        }

                        // Skip-and-flag: the Valuation stage completed with errors AND this holding
                        // was not valued today, so booking.OciReserve is stale. Defer its sells
                        // (leave OciRecycled = false so a later run retries once valuation is fixed).
                        if (valuationPartial && valuedOk != null && !valuedOk.Contains(booking.Id))
                        {
                            _logger.LogWarning(
                                "OCI Recycling: booking {BookingId} not valued for {Date} (Valuation partial) — " +
                                "deferring {Count} sell(s) as pending", booking.Id, processingDate, bookingSells.Count);
                            foreach (var sell in bookingSells)
                            {
                                ociRecords.Add(BuildRecord(model.eocRunId, processingDate, booking, sell,
                                    product, glMapping: null,
                                    openingFaceValue: 0, recyclingRatio: 0,
                                    openingOci: booking.OciReserve, ociRecycledAmount: 0, remainingOci: booking.OciReserve,
                                    recyclingType: OciRecyclingType.ZeroReserve,
                                    status: OciRecyclingStatus.Skipped,
                                    error: "Deferred: holding not valued this date (Valuation Engine partial) — OCI reserve stale, will retry"));
                            }
                            pendingCount += bookingSells.Count;
                            continue;
                        }

                        var glMapping = await ResolveGlMapping(booking, product);
                        if (glMapping == null)
                        {
                            _logger.LogWarning(
                                "OCI Recycling: no PortfolioCategory mapping found for BookingId: {BookingId}, " +
                                "Category: {Category}, Instrument: {Instrument} — skipped",
                                booking.Id, booking.Portfolio_Type_Category, product.InstrumentName);
                            foreach (var sell in bookingSells)
                            {
                                ociRecords.Add(BuildRecord(model.eocRunId, processingDate, booking, sell,
                                    product, glMapping: null,
                                    openingFaceValue: 0, recyclingRatio: 0,
                                    openingOci: 0, ociRecycledAmount: 0, remainingOci: 0,
                                    recyclingType: OciRecyclingType.ZeroReserve,
                                    status: OciRecyclingStatus.Failed,
                                    error: "GL mapping (PortfolioCategory) not found"));
                            }
                            failedCount += bookingSells.Count;
                            continue;
                        }

                        // Validate OCI reserve account is configured
                        if (string.IsNullOrWhiteSpace(glMapping.ReserveAccount))
                        {
                            _logger.LogWarning(
                                "OCI Recycling: ReserveAccount not configured on PortfolioCategory " +
                                "for BookingId: {BookingId} — skipped", booking.Id);
                            foreach (var sell in bookingSells)
                            {
                                ociRecords.Add(BuildRecord(model.eocRunId, processingDate, booking, sell,
                                    product, glMapping,
                                    openingFaceValue: 0, recyclingRatio: 0,
                                    openingOci: 0, ociRecycledAmount: 0, remainingOci: 0,
                                    recyclingType: OciRecyclingType.ZeroReserve,
                                    status: OciRecyclingStatus.Failed,
                                    error: "ReserveAccount not configured on PortfolioCategory"));
                            }
                            failedCount += bookingSells.Count;
                            continue;
                        }

                        // PRD Case D — OCI reserve is already zero: mark as done, skip journal
                        if (Math.Abs(booking.OciReserve) < MinRecyclingThreshold)
                        {
                            _logger.LogInformation(
                                "OCI Recycling: OCI reserve is zero for BookingId: {BookingId} — marking sells as recycled",
                                booking.Id);
                            foreach (var sell in bookingSells)
                            {
                                sell.OciRecycled = true;
                                transactionsToUpdate.Add(sell);
                                ociRecords.Add(BuildRecord(model.eocRunId, processingDate, booking, sell,
                                    product, glMapping,
                                    openingFaceValue: booking.FaceValue + bookingSells.Sum(s => s.FaceValue),
                                    recyclingRatio: 0,
                                    openingOci: booking.OciReserve,
                                    ociRecycledAmount: 0,
                                    remainingOci: booking.OciReserve,
                                    recyclingType: OciRecyclingType.ZeroReserve,
                                    status: OciRecyclingStatus.Skipped,
                                    error: null));
                            }
                            successCount += bookingSells.Count;
                            continue;
                        }

                        // ── Sequential recycling (PRD Case B, Case C) ────────────
                        // Opening face value before this batch of sells:
                        //   booking.FaceValue = remaining AFTER all sells already applied
                        //   + sum of all sells being processed now
                        var totalSoldThisBatch = bookingSells.Sum(t => t.FaceValue);
                        var runningFaceValue = booking.FaceValue + totalSoldThisBatch;
                        var runningOci = booking.OciReserve;

                        foreach (var sell in bookingSells)
                        {
                            if (runningFaceValue <= 0)
                            {
                                // Safety guard: opening face value exhausted
                                sell.OciRecycled = true;
                                transactionsToUpdate.Add(sell);
                                ociRecords.Add(BuildRecord(model.eocRunId, processingDate, booking, sell,
                                    product, glMapping,
                                    openingFaceValue: runningFaceValue,
                                    recyclingRatio: 0,
                                    openingOci: runningOci,
                                    ociRecycledAmount: 0,
                                    remainingOci: runningOci,
                                    recyclingType: OciRecyclingType.ExhaustedPosition,
                                    status: OciRecyclingStatus.Skipped,
                                    error: null));
                                continue;
                            }

                            // PRD formula: RecyclingRatio = FaceValueSold / OpeningFaceValue
                            var recyclingRatio = sell.FaceValue / runningFaceValue;

                            // Clamp ratio to [0,1] — cannot recycle more than 100%
                            recyclingRatio = Math.Min(1m, Math.Max(0m, recyclingRatio));

                            var ociRecycled = runningOci * recyclingRatio;

                            // PRD control: recycling amount cannot exceed the OCI reserve balance
                            if (Math.Abs(ociRecycled) > Math.Abs(runningOci))
                                ociRecycled = runningOci;

                            var openingOciForThisSell = runningOci;

                            string journalRef = null;
                            string journalPayload = null;
                            string journalResponse = null;

                            if (Math.Abs(ociRecycled) >= MinRecyclingThreshold)
                            {
                                (journalRef, journalPayload, journalResponse) =
                                    await PostOciRecyclingJournal(
                                        glMapping, booking, product, sell,
                                        ociRecycled, eodUser, model, token.access);
                            }

                            // Advance running totals
                            runningFaceValue -= sell.FaceValue;
                            runningOci -= ociRecycled;

                            sell.OciRecycled = true;
                            transactionsToUpdate.Add(sell);

                            var recyclingType = ociRecycled > 0 ? OciRecyclingType.Gain : OciRecyclingType.Loss;
                            var record = BuildRecord(model.eocRunId, processingDate, booking, sell,
                                product, glMapping,
                                openingFaceValue: runningFaceValue + sell.FaceValue,
                                recyclingRatio: recyclingRatio,
                                openingOci: openingOciForThisSell,
                                ociRecycledAmount: ociRecycled,
                                remainingOci: runningOci,
                                recyclingType: recyclingType,
                                status: OciRecyclingStatus.Processed,
                                error: null);
                            record.JournalReference = journalRef;
                            record.JournalPayload = journalPayload;
                            record.JournalResponse = journalResponse;
                            ociRecords.Add(record);

                            _logger.LogInformation(
                                "OCI Recycling: processed sell TransactionId: {TxId}, " +
                                "FaceValueSold: {FaceValueSold}, RecyclingRatio: {Ratio:P4}, " +
                                "OCIRecycled: {OCI}, RemainingOCI: {Remaining}, RunId: {RunId}",
                                sell.Id, sell.FaceValue, recyclingRatio, ociRecycled, runningOci, model.eocRunId);

                            successCount++;
                        }

                        // ── Update booking OCI reserve ───────────────────────────
                        // PRD "Holding State Update": Remaining OCI Reserve
                        booking.OciReserve = runningOci;
                        bookingsToUpdate.Add(booking);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex,
                            "OCI Recycling: error processing BookingId: {BookingId}, RunId: {RunId}",
                            booking.Id, model.eocRunId);

                        // Write failed records for any unprocessed sells in this booking
                        var unprocessedSells = pendingSells
                            .Where(t => t.SecurityBookingId == booking.Id && !t.OciRecycled)
                            .ToList();
                        foreach (var sell in unprocessedSells)
                        {
                            ociRecords.Add(BuildRecord(model.eocRunId, processingDate, booking, sell,
                                product: null, glMapping: null,
                                openingFaceValue: 0, recyclingRatio: 0,
                                openingOci: 0, ociRecycledAmount: 0, remainingOci: 0,
                                recyclingType: OciRecyclingType.ZeroReserve,
                                status: OciRecyclingStatus.Failed,
                                error: ex.Message));
                            failedCount++;
                        }
                    }
                }

                // ── 5. Persist all changes ────────────────────────────────────────
                failingStep = "persist transactions, bookings and recycling records";
                if (transactionsToUpdate.Any())
                    await _transactionRepo.UpdateRangeAsync(transactionsToUpdate);

                if (bookingsToUpdate.Any())
                    await _bookingRepo.UpdateRangeAsync(bookingsToUpdate);

                if (ociRecords.Any())
                    await _ociRecordRepo.AddManyAsync(ociRecords);
                recordsPersisted = true;

                // ── 6. Build a rich, per-record activity log ─────────────────────
                var processedRecords = ociRecords.Where(r => r.RecyclingStatus == OciRecyclingStatus.Processed).ToList();
                var skippedRecords = ociRecords.Where(r => r.RecyclingStatus == OciRecyclingStatus.Skipped).ToList();
                var failedRecords = ociRecords.Where(r => r.RecyclingStatus == OciRecyclingStatus.Failed).ToList();

                var totalRecycled = processedRecords.Sum(r => r.OciRecycledAmount);
                var gainCount = processedRecords.Count(r => r.RecyclingType == OciRecyclingType.Gain);
                var lossCount = processedRecords.Count(r => r.RecyclingType == OciRecyclingType.Loss);

                var errorSummary = failedRecords.Any()
                    ? string.Join(" | ", failedRecords.Select(r =>
                        $"{r.SecurityCode}/{r.SellTransactionId}: {DeriveStep(r)} — {r.ErrorMessage}"))
                    : null;

                // A "pending" record (holding not valued this date — Valuation Engine partial) did NOT
                // recycle and will retry once Valuation completes. It is NOT a clean outcome: the stage
                // flags it (Pending > 0 → CompletedWithErrors), so the activity log must agree rather than
                // report the run "Successful". Broken out from Skipped so the message is unambiguous.
                var genuinelySkipped = skippedRecords.Count - pendingCount;
                var ociClean = failedCount == 0 && pendingCount == 0;

                var summaryMessage =
                    $"OCI Recycling completed for {processingDate:dd-MMM-yyyy} (RunId {model.eocRunId}). " +
                    $"Sells evaluated: {ociRecords.Count} across {fvociBookings.Count} FVOCI holding(s). " +
                    $"Recycled: {processedRecords.Count} (Gains: {gainCount}, Losses: {lossCount}), " +
                    $"Skipped: {genuinelySkipped}, Deferred (pending re-run): {pendingCount}, Failed: {failedRecords.Count}. " +
                    $"Total OCI recycled to P&L: {totalRecycled:N2}.";

                _logger.LogInformation(
                    "OCI Recycling Engine completed — Date: {Date}, Processed: {Success} (Gains: {Gains}, Losses: {Losses}), " +
                    "Skipped: {Skipped}, Pending: {Pending}, Failed: {Failed}, TotalRecycled: {Total:N2}, RunId: {RunId}",
                    processingDate, successCount, gainCount, lossCount, skippedRecords.Count, pendingCount, failedCount, totalRecycled, model.eocRunId);

                await _eodStage.CompleteStageAsync(EodStage.OciRecycling, model, processingDate, new EodStageOutcome
                {
                    Eligible = ociRecords.Count,
                    Processed = successCount,
                    Skipped = genuinelySkipped,
                    Failed = failedCount,
                    Pending = pendingCount,
                    Details = summaryMessage,
                    FailureReason = errorSummary
                });

                await PublishLog(model,
                    ociClean ? "Successful" : "PartialFailure",
                    summaryMessage,
                    hasEnded: true, success: successCount, failed: failedCount,
                    isSuccess: ociClean,
                    logObjects: MapToLogObjects(ociRecords),
                    errors: errorSummary);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "OCI Recycling Engine failed — RunId: {RunId}, Date: {Date}, Error: {Error}",
                    model.eocRunId, model.coreBankingDate, ex.Message);

                // Persist whatever was collected before the fatal error so the audit trail is not
                // lost — but only if the normal persist step did not already run (avoid duplicates).
                if (ociRecords.Any() && !recordsPersisted)
                {
                    try { await _ociRecordRepo.AddManyAsync(ociRecords); }
                    catch (Exception persistEx)
                    {
                        _logger.LogError(persistEx,
                            "OCI Recycling: failed to persist {Count} record(s) after fatal error — RunId: {RunId}",
                            ociRecords.Count, model.eocRunId);
                    }
                }

                await _eodStage.CompleteStageAsync(EodStage.OciRecycling, model, processingDate,
                    EodStageOutcome.Failure($"{failingStep}: {ex.Message}"));

                await PublishLog(model, "Failed",
                    $"OCI Recycling Engine failed for {model.coreBankingDate} (RunId {model.eocRunId}) " +
                    $"at step '{failingStep}': {ex.Message}",
                    hasEnded: true, success: successCount, failed: failedCount + 1, isSuccess: false,
                    logObjects: MapToLogObjects(ociRecords),
                    errors: $"{failingStep}: {ex}");
            }
        }

        // ════════════════════════════════════════════════════════════════════════
        // JOURNAL POSTING
        // ════════════════════════════════════════════════════════════════════════

        private async Task<(string journalRef, string journalPayload, string journalResponse)> PostOciRecyclingJournal(
            PortfolioCategory glMapping,
            SecurityBooking booking,
            Product product,
            SecurityTransaction sell,
            decimal ociRecycled,
            string eodUser,
            EocRequestModel model,
            string accessToken)
        {
            var absAmount = Math.Abs(ociRecycled);
            var isGain = ociRecycled > 0;   // credit-balance OCI reserve = unrealised gain

            var journal = new JournalPostModel
            {
                requestId = Guid.NewGuid().ToString(),
                currencyCode = booking.Currency ?? "NGN",
                reconciliationRemarks =
                    $"OCI Recycling — {product.InstrumentName} " +
                    $"({(isGain ? "Gain" : "Loss")}) FaceValueSold: {sell.FaceValue:N2}",
                transactionCategory = TransactionCategory.SI,
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                valueDate = sell.SettleDate ?? DateOnly.FromDateTime(DateTime.UtcNow),
                ChannelId = "OCI_RECYCLE_001",
                approvedBy = eodUser,
                postedBy = eodUser,
                InitiatedBy = eodUser,
                InitiatedByBranchCode = model.ResolveJournalBranchCode(),
                PostedByBranchCode = model.ResolveJournalBranchCode(),
                ApprovedByBranchCode = model.ResolveJournalBranchCode(),
            };

            if (isGain)
            {
                // PRD: "If OCI Reserve is Gain (Credit Balance)"
                //   Dr FVOCI Reserve (OCI)
                //   Cr Realised Gain on FVOCI Sale (PorL)
                journal.AddDebitEntry(new Debitentry
                {
                    debitAccountNumber = glMapping.ReserveAccount,
                    debitAmount = absAmount,
                    debitNarration =
                        $"OCI Reserve recycled to P&L — Gain — {product.InstrumentName}"
                });
                journal.AddCreditEntry(new Creditentry
                {
                    creditAccountNumber = glMapping.PorLAccount,
                    creditAmount = absAmount,
                    creditNarration =
                        $"Realised Gain on FVOCI Sale — {product.InstrumentName}"
                });
            }
            else
            {
                // PRD: "If OCI Reserve is Loss (Debit Balance)"
                //   Dr Realised Loss on FVOCI Sale (PorL)
                //   Cr FVOCI Reserve (OCI)
                journal.AddDebitEntry(new Debitentry
                {
                    debitAccountNumber = glMapping.PorLAccount,
                    debitAmount = absAmount,
                    debitNarration =
                        $"Realised Loss on FVOCI Sale — {product.InstrumentName}"
                });
                journal.AddCreditEntry(new Creditentry
                {
                    creditAccountNumber = glMapping.ReserveAccount,
                    creditAmount = absAmount,
                    creditNarration = $"OCI Reserve recycled to P&L — Loss — {product.InstrumentName}"
                });
            }

            // Validate balance
            var totalDebits = journal.debitEntries.Sum(d => d.debitAmount);
            var totalCredits = journal.creditEntries.Sum(c => c.creditAmount);
            if (Math.Abs(totalDebits - totalCredits) > BalanceTolerance)
                throw new ValidationException(
                    $"OCI Recycling journal does not balance. DR: {totalDebits}, CR: {totalCredits}");

            var serializedPayload = JsonSerializer.Serialize(journal);
            var result = await _journalPostService.PostJournal(journal, null, accessToken);
            var serializedResponse = JsonSerializer.Serialize(result);

            _logger.LogInformation(
                "OCI Recycling journal posted — BookingId: {BookingId}, SellTxId: {TxId}, " +
                "Amount: {Amount}, Type: {Type}, JournalRef: {Ref}, RunId: {RunId}",
                booking.Id, sell.Id, absAmount,
                isGain ? "Gain" : "Loss",
                result.value?.transactionId,
                model.eocRunId);

            return (result.value?.transactionId, serializedPayload, serializedResponse);
        }

        // ════════════════════════════════════════════════════════════════════════
        // HELPERS
        // ════════════════════════════════════════════════════════════════════════

        private static OciRecyclingRecord BuildRecord(
            Guid runId,
            DateOnly processingDate,
            SecurityBooking booking,
            SecurityTransaction sell,
            Product product,
            PortfolioCategory glMapping,
            decimal openingFaceValue,
            decimal recyclingRatio,
            decimal openingOci,
            decimal ociRecycledAmount,
            decimal remainingOci,
            OciRecyclingType recyclingType,
            OciRecyclingStatus status,
            string error)
        {
            return new OciRecyclingRecord
            {
                Id = Guid.NewGuid(),
                RunId = runId,
                ProcessingDate = processingDate,
                BookingId = booking.Id,
                SellTransactionId = sell.Id,
                InstrumentName = product?.InstrumentName,
                SecurityCode = booking.SecurityCode,
                Currency = booking.Currency,
                OpeningFaceValue = openingFaceValue,
                FaceValueSold = sell.FaceValue,
                RecyclingRatio = recyclingRatio,
                OpeningOciReserve = openingOci,
                OciRecycledAmount = ociRecycledAmount,
                RemainingOciReserve = remainingOci,
                RecyclingType = recyclingType,
                ReserveGlAccount = glMapping?.ReserveAccount,
                PorLGlAccount = glMapping?.PorLAccount,
                RecyclingStatus = status,
                ErrorMessage = error
            };
        }

        //private async Task<PortfolioCategory?> ResolveGlMapping(SecurityBooking booking, Product product)
        //{
        //    var sanitized = product.InstrumentName?.Replace(" ", "_");
        //    if (string.IsNullOrEmpty(sanitized) ||
        //        !Enum.TryParse<Security_Category>(sanitized, out var subCategory))
        //        return null;

        //    var matches = await _portfolioCategoryRepo.GetAsync(c =>
        //        c.Category == Portfolio_Type_Category.FVOCI &&
        //        c.Sub_Category == subCategory &&
        //        !c.Deleted);

        //    return matches.FirstOrDefault();
        //}

        private Task<PortfolioCategory?> ResolveGlMapping(SecurityBooking booking, Product product) =>
            PortfolioCategoryResolver.ResolveAsync(
                _portfolioCategoryRepo, Portfolio_Type_Category.FVOCI,
                product.InterestBearingInstrumentType, product.InstrumentName);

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
                    { "SecurityTransactions", "SecurityBookings", "OciRecyclingRecords" },
                HasActivityRunEnded = hasEnded,
                TotalSuccessful = success,
                TotalFailed = failed,
                IsSuccess = isSuccess,
                Errors = errors,
                LogObjects = logObjects ?? new List<LogObject>()
            });
        }

        /// <summary>
        /// Projects each OCI recycling record into a structured LogObject so the activity log
        /// carries the most important details of every record treated — the instrument, the
        /// amounts, the GL accounts, the outcome/step, and (for records that posted) the
        /// serialized journal request and response payloads.
        /// </summary>
        private static List<LogObject> MapToLogObjects(IEnumerable<OciRecyclingRecord> records) =>
            records.Select(r => new LogObject
            {
                accountNumber = r.ReserveGlAccount,
                interestAccrualLedgerCode = r.ReserveGlAccount,
                interestExpenseLedgerCode = r.PorLGlAccount,
                amount = r.OciRecycledAmount,
                amountToAccrue = r.OciRecycledAmount,
                securityCode = r.SecurityCode,
                instrumentName = r.InstrumentName,
                bookingId = r.BookingId.ToString(),
                transactionId = r.SellTransactionId.ToString(),
                recordStatus = r.RecyclingStatus.ToString(),
                processingStep = DeriveStep(r),
                journalReference = r.JournalReference,
                journalRequest = r.JournalPayload,
                journalResponse = r.JournalResponse,
                reasonForFailure = r.ErrorMessage
            }).ToList();

        /// <summary>
        /// Names the pipeline step each record reached, so a reader can see exactly where a
        /// record settled or failed without cross-referencing the code.
        /// </summary>
        private static string DeriveStep(OciRecyclingRecord r) => r.RecyclingStatus switch
        {
            OciRecyclingStatus.Processed => $"JournalPosted ({r.RecyclingType})",
            OciRecyclingStatus.Skipped => r.RecyclingType == OciRecyclingType.ExhaustedPosition
                ? "Skipped: opening face value exhausted"
                : "Skipped: OCI reserve is zero",
            OciRecyclingStatus.Failed => r.ErrorMessage switch
            {
                var e when e != null && e.Contains("Product not found") => "Failed at: resolve product",
                var e when e != null && e.Contains("GL mapping") => "Failed at: resolve GL mapping",
                var e when e != null && e.Contains("ReserveAccount") => "Failed at: validate reserve account",
                _ => "Failed at: post recycling journal"
            },
            _ => "Unknown"
        };
    }
}
