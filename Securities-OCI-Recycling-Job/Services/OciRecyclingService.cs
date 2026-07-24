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
        private readonly IJournalPostService _journalPostService;
        private readonly IEocLogService _eocLogService;
        private readonly ILoginService _loginService;

        private const decimal BalanceTolerance = 0.000001m;
        private const decimal MinRecyclingThreshold = 0.01m;

        public OciRecyclingService(
            ILogger<OciRecyclingService> logger,
            IGenericRepository<SecurityBooking> bookingRepo,
            IGenericRepository<SecurityTransaction> transactionRepo,
            IGenericRepository<Product> productRepo,
            IGenericRepository<PortfolioCategory> portfolioCategoryRepo,
            IGenericRepository<OciRecyclingRecord> ociRecordRepo,
            IJournalPostService journalPostService,
            IEocLogService eocLogService,
            ILoginService loginService)
        {
            _logger = logger;
            _bookingRepo = bookingRepo;
            _transactionRepo = transactionRepo;
            _productRepo = productRepo;
            _portfolioCategoryRepo = portfolioCategoryRepo;
            _ociRecordRepo = ociRecordRepo;
            _journalPostService = journalPostService;
            _eocLogService = eocLogService;
            _loginService = loginService;
        }

        // ════════════════════════════════════════════════════════════════════════
        // ENTRY POINT
        // ════════════════════════════════════════════════════════════════════════

        public async Task ProcessAsync(EocRequestModel model)
        {
            _logger.LogInformation(
                "OCI Recycling Engine started — RunId: {RunId}, Date: {Date}",
                model.eocRunId, model.coreBankingDate);

            await PublishLog(model, "Initiated",
                $"OCI Recycling Engine started for date {model.coreBankingDate}",
                hasEnded: false, success: 0, failed: 0, isSuccess: true);

            try
            {
                // ── 1. Find all settled FVOCI sells not yet recycled ─────────────
                var pendingSells = await _transactionRepo.GetAsync(t =>
                    t.BookingTransactionType == BookingTransactionType.Sell &&
                    t.SettlementStatus == SettlementStatus.Settled &&
                    !t.OciRecycled &&
                    !t.Deleted);

                if (!pendingSells.Any())
                {
                    _logger.LogInformation(
                        "OCI Recycling: no pending settled FVOCI sells found — RunId: {RunId}", model.eocRunId);
                    await PublishLog(model, "NoRecord",
                        "No pending settled FVOCI sells requiring OCI recycling.",
                        hasEnded: true, success: 0, failed: 0, isSuccess: true);
                    return;
                }

                // ── 2. Fetch the corresponding FVOCI holdings ────────────────────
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
                    await PublishLog(model, "NoRecord",
                        "Pending sells found but no matching FVOCI holdings with FaceValue >= 0.",
                        hasEnded: true, success: 0, failed: 0, isSuccess: true);
                    return;
                }

                // ── 3. Pre-load products and GL mappings ─────────────────────────
                var productIds = fvociBookings.Select(b => b.ProductId).Distinct().ToList();
                var products = (await _productRepo.GetAsync(p => productIds.Contains(p.Id)))
                    .ToDictionary(p => p.Id, p => p);

                // Build a token once — reused for every journal posting in this run.
                var token = await _loginService.SystemUserLogin(model);
                var eodUser = Environment.GetEnvironmentVariable(EnvNames.EodUser) ?? "SYSTEM";
                var processingDate = DateOnly.FromDateTime(DateTime.Parse(model.coreBankingDate, CultureInfo.InvariantCulture));

                // ── 4. Process each eligible booking ─────────────────────────────
                int successCount = 0;
                int failedCount = 0;

                var bookingsToUpdate = new List<SecurityBooking>();
                var transactionsToUpdate = new List<SecurityTransaction>();
                var ociRecords = new List<OciRecyclingRecord>();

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
                        if (Math.Abs(booking.Mtm_Adjustment_Amount) < MinRecyclingThreshold)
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
                                    openingOci: booking.Mtm_Adjustment_Amount,
                                    ociRecycledAmount: 0,
                                    remainingOci: booking.Mtm_Adjustment_Amount,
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
                        var runningOci = booking.Mtm_Adjustment_Amount;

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
                        booking.Mtm_Adjustment_Amount = runningOci;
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
                if (transactionsToUpdate.Any())
                    await _transactionRepo.UpdateRangeAsync(transactionsToUpdate);

                if (bookingsToUpdate.Any())
                    await _bookingRepo.UpdateRangeAsync(bookingsToUpdate);

                if (ociRecords.Any())
                    await _ociRecordRepo.AddManyAsync(ociRecords);

                _logger.LogInformation(
                    "OCI Recycling Engine completed — Successful: {Success}, Failed: {Failed}, RunId: {RunId}",
                    successCount, failedCount, model.eocRunId);

                await PublishLog(model,
                    failedCount == 0 ? "Successful" : "PartialFailure",
                    $"OCI Recycling completed. Successful: {successCount}, Failed: {failedCount}",
                    hasEnded: true, success: successCount, failed: failedCount,
                    isSuccess: failedCount == 0);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "OCI Recycling Engine failed — RunId: {RunId}, Date: {Date}",
                    model.eocRunId, model.coreBankingDate);

                await PublishLog(model, "Failed",
                    $"OCI Recycling Engine failed: {ex.Message}",
                    hasEnded: true, success: 0, failed: 1, isSuccess: false);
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
                InitiatedByBranchCode = model.branchName ?? Guid.Empty.ToString(),
                PostedByBranchCode = model.branchName ?? Guid.Empty.ToString(),
                ApprovedByBranchCode = model.branchName ?? Guid.Empty.ToString(),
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
            PortfolioCategoryResolver.ResolveAsync(_portfolioCategoryRepo, Portfolio_Type_Category.FVOCI, product.InstrumentName);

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
                    { "SecurityTransactions", "SecurityBookings", "OciRecyclingRecords" },
                HasActivityRunEnded = hasEnded,
                TotalSuccessful = success,
                TotalFailed = failed,
                IsSuccess = isSuccess,
                LogObjects = new List<LogObject>()
            });
        }
    }
}
