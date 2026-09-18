using Newtonsoft.Json;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.EocLogFeature;
using RetailCore_Securities_Management.Service.Features.EodStageFeature;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using RetailCore_Securities_Management.Service.Features.LoginFeature;
using RetailCore_Securities_Management.Service.Util;
using LogLevel = Microsoft.Extensions.Logging.LogLevel;

namespace Securities_Maturity_Processing.Services
{
    /// <summary>
    /// EOD Maturity Processing Engine — a settlement and closure engine only.
    ///
    /// Runs after EIR Recompute, Interest Engine, Valuation Engine, OCI Recycling Engine,
    /// and Impairment Engine; before Snapshot &amp; Freeze.
    ///
    /// For each position maturing today (or left partially settled by a prior attempt):
    ///   1. Verify upstream engines have completed (Valuation, Interest; OCI Recycling per-booking).
    ///   2. Lock the position (MaturityProcessingStatus = Processing).
    ///   3. Settle principal and final coupon independently — either may fully, partially,
    ///      or not settle, and the resulting status reflects whichever combination occurred
    ///      (Matured / PartiallySettled / MaturedAwaitingRedemption / CouponSettlementPending /
    ///      MaturityDefaulted).
    ///   4. Only fully-settled positions close (zeroed, removed from the EIR pool, future coupon
    ///      schedules cancelled). Partially-settled positions stay active with a reduced balance
    ///      and are picked up again on a later run.
    ///   5. Recompute sub-portfolio balances and weighted-average EIR for anything touched.
    /// </summary>
    public class MaturityProcessingService : IMaturityProcessorService
    {
        private readonly IGenericRepository<Product> _productRepo;
        private readonly IGenericRepository<SecurityBooking> _bookingRepo;
        private readonly IGenericRepository<PortfolioCategory> _portfolioRepo;
        private readonly IGenericRepository<SecurityMaturityEodJob> _maturityJobRepo;
        private readonly IGenericRepository<CouponSchedule> _couponScheduleRepo;
        private readonly IGenericRepository<SecurityValuationEodEntry> _valuationEntryRepo;
        private readonly IGenericRepository<CouponAccrualAndAmortizationEod> _accrualRepo;
        private readonly IGenericRepository<SecurityTransaction> _transactionRepo;
        private readonly IGenericRepository<SubPortfolio> _subPortfolioRepo;
        private readonly IGenericRepository<CouponPayment> _couponPaymentRepo;
        private readonly ILogger<MaturityProcessingService> _logger;
        private readonly IEocLogService _eocLogService;
        private readonly ILoginService _loginService;
        private readonly IHttpHelper _client;
        private readonly IEodStageService _eodStage;

        public MaturityProcessingService(
            IGenericRepository<Product> productRepo,
            IGenericRepository<SecurityBooking> bookingRepo,
            IGenericRepository<PortfolioCategory> portfolioRepo,
            IGenericRepository<SecurityMaturityEodJob> maturityJobRepo,
            IGenericRepository<CouponSchedule> couponScheduleRepo,
            IGenericRepository<SecurityValuationEodEntry> valuationEntryRepo,
            IGenericRepository<CouponAccrualAndAmortizationEod> accrualRepo,
            IGenericRepository<SecurityTransaction> transactionRepo,
            IGenericRepository<SubPortfolio> subPortfolioRepo,
            IGenericRepository<CouponPayment> couponPaymentRepo,
            ILogger<MaturityProcessingService> logger,
            ILoginService loginService,
            IHttpHelper client,
            IEocLogService eocLogService,
            IEodStageService eodStage)
        {
            _productRepo = productRepo;
            _bookingRepo = bookingRepo;
            _portfolioRepo = portfolioRepo;
            _maturityJobRepo = maturityJobRepo;
            _couponScheduleRepo = couponScheduleRepo;
            _valuationEntryRepo = valuationEntryRepo;
            _accrualRepo = accrualRepo;
            _transactionRepo = transactionRepo;
            _subPortfolioRepo = subPortfolioRepo;
            _couponPaymentRepo = couponPaymentRepo;
            _logger = logger;
            _loginService = loginService;
            _client = client;
            _eocLogService = eocLogService;
            _eodStage = eodStage;
        }

        public async Task<string> ProcessMaturingSecuritiesAsync(EocRequestModel model)
        {
            var coreBankingDate = DateOnly.TryParse(model?.coreBankingDate, out var parsedDate)
           ? parsedDate
           : DateOnly.FromDateTime(DateTime.Now);

            _logger.LogInformation(
                "Maturity Processing started — RunId: {RunId}, Date: {Date}, RequestPayload: {Payload}",
                model.eocRunId, model.coreBankingDate, LogObjectFactory.SafeSerialize(model));

            await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
            {
                RequestModel = model,
                ActivityStatus = ActivityStatus.Initiated.ToString(),
                LogMessage = $"Maturity EOC process has started for date {model.coreBankingDate}",
                LogLevel = LogLevel.Information.ToString(),
                AuditLogToken = "Null",
                ImpactedDatabaseTables = new List<string> { "SecurityMaturityEodJob" },
                HasActivityRunEnded = false,
                TotalSuccessful = 0,
                TotalFailed = 0,
                IsSuccess = true,
                LogObjects = new List<LogObject> { LogObjectFactory.RequestPayload(model) }
            });

            // ── Record stage start and gate on the previous stages (Valuation, Interest) ──
            await _eodStage.BeginStageAsync(EodStage.Maturity, model, coreBankingDate);
            var dependency = await _eodStage.CheckDependenciesAsync(EodStage.Maturity, coreBankingDate);
            if (!dependency.CanRun)
            {
                _logger.LogWarning(
                    "Maturity blocked — {Message}, RunId: {RunId}", dependency.Message, model.eocRunId);
                await _eodStage.CompleteStageAsync(EodStage.Maturity, model, coreBankingDate,
                    EodStageOutcome.Blocked(dependency.Message));
                await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                {
                    RequestModel = model,
                    ActivityStatus = "Blocked",
                    LogMessage = $"Maturity cannot run for {coreBankingDate} — {dependency.Message}",
                    LogLevel = LogLevel.Warning.ToString(),
                    AuditLogToken = "Null",
                    ImpactedDatabaseTables = new List<string> { "SecurityMaturityEodJob" },
                    HasActivityRunEnded = true,
                    TotalSuccessful = 0,
                    TotalFailed = 0,
                    IsSuccess = false,
                    Errors = dependency.Message,
                    LogObjects = new List<LogObject>()
                });
                return "BLOCKED_DEPENDENCY_NOT_MET";
            }

            // The Valuation + Interest Engine dependencies are already enforced by the cross-engine
            // stage gate above (CheckDependenciesAsync), which correctly treats a legitimately quiet
            // upstream stage (Status = NoRecord — nothing to value / nothing to accrue) as satisfied.
            //
            // Previously this method ALSO did entry-presence checks here — GetBy on
            // SecurityValuationEodEntries / CouponAccrualAndAmortizationEods — and aborted if none were
            // found. Those duplicated the gate but did NOT understand NoRecord, so on a day where
            // Valuation ran with nothing to value (0 entries), Maturity falsely blocked with
            // "Valuation Engine has not completed". Removed — the stage gate is the single source of
            // truth for upstream completion.

            // ── Step 1: gather bookings to attempt today ──────────────────────────────
            // (a) Newly maturing today.
            var maturingProducts = await _productRepo.GetAsync(
                x => x.MaturityDate == coreBankingDate && x.State == ProductState.Active);

            var candidateBookings = new List<SecurityBooking>();

            foreach (var product in maturingProducts)
            {
                // SEC-291: match the product's bookings by ProductId, not by SecurityName string, so every
                // booking of a maturing product is picked up (a name/date mismatch used to silently drop one).
                var bookings = await _bookingRepo.GetAsync(
                    b => b.ProductId == product.Id &&
                         b.Deleted == false);

                if (!bookings.Any())
                {
                    _logger.LogWarning("No bookings found for {InstrumentName}", product.InstrumentName);
                    await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                    {
                        RequestModel = model,
                        ActivityStatus = "NoRecord",
                        LogMessage = $"No bookings found for product {product.InstrumentName} on date {model.coreBankingDate}",
                        LogLevel = LogLevel.Information.ToString(),
                        AuditLogToken = "Null",
                        ImpactedDatabaseTables = new List<string> { "SecurityBooking" },
                        HasActivityRunEnded = false,
                        TotalSuccessful = 0,
                        TotalFailed = 0,
                        IsSuccess = true,
                        LogObjects = new List<LogObject>()
                    });
                    continue;
                }

                candidateBookings.AddRange(bookings);
            }

            // (b) Retry-eligible: bookings a prior attempt left in a non-final state. Without
            // this, a partial/awaiting-redemption position (Scenario 4/6) is never reconsidered
            // once its exact MaturityDate has passed.
            var retryBookings = await _bookingRepo.GetAsync(b =>
                !b.Deleted &&
                b.FaceValue > 0 &&
                b.MaturityDate < coreBankingDate &&
                (b.MaturityProcessingStatus == MaturityProcessingStatus.PartiallySettled ||
                 b.MaturityProcessingStatus == MaturityProcessingStatus.MaturedAwaitingRedemption ||
                 b.MaturityProcessingStatus == MaturityProcessingStatus.CouponSettlementPending));

            candidateBookings.AddRange(retryBookings);

            if (!candidateBookings.Any())
            {
                await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                {
                    RequestModel = model,
                    ActivityStatus = "NoRecord",
                    LogMessage = $"No maturing or retry-eligible bookings found for {coreBankingDate}",
                    LogLevel = LogLevel.Information.ToString(),
                    AuditLogToken = "Null",
                    ImpactedDatabaseTables = new List<string> { "SecurityBooking" },
                    HasActivityRunEnded = true,
                    TotalSuccessful = 0,
                    TotalFailed = 0,
                    IsSuccess = true,
                    LogObjects = new List<LogObject>()
                });
                await _eodStage.CompleteStageAsync(EodStage.Maturity, model, coreBankingDate,
                    EodStageOutcome.NoRecord($"No maturing or retry-eligible bookings found for {coreBankingDate}"));
                return "DONE";
            }

            var productIds = candidateBookings.Select(b => b.ProductId).Distinct().ToList();
            var productsById = (await _productRepo.GetAsync(p => productIds.Contains(p.Id)))
                .ToDictionary(p => p.Id, p => p);

            var maturityJobEntries = new List<SecurityMaturityEodJob>();

            foreach (var booking in candidateBookings)
            {
                // Step 3 — pre-maturity validations. Each booking is checked before a job is
                // created for it, preventing duplicate processing and protecting data integrity.

                if (booking.MaturityProcessingStatus == MaturityProcessingStatus.Completed)
                {
                    _logger.LogInformation("Skipping already-matured booking {BookingId}", booking.Id);
                    continue;
                }

                if (booking.Deleted)
                {
                    _logger.LogWarning("Skipping deleted booking {BookingId}", booking.Id);
                    continue;
                }

                if (booking.FaceValue <= 0)
                {
                    _logger.LogWarning("Skipping booking {BookingId} — FaceValue is zero or negative", booking.Id);
                    continue;
                }

                if (!productsById.TryGetValue(booking.ProductId, out var product))
                {
                    _logger.LogError("Skipping booking {BookingId} — Product {ProductId} not found", booking.Id, booking.ProductId);
                    continue;
                }

                // Step 4 (scoped to FVOCI) — OCI Recycling must have cleared any settled-but-
                // unrecycled sell on this booking before it can be derecognised, so the OCI
                // reserve figure is final. HTM/FVPL bookings skip this check entirely.
                if (booking.Portfolio_Type_Category == Portfolio_Type_Category.FVOCI)
                {
                    var pendingOciSell = await _transactionRepo.GetBy(t =>
                        t.SecurityBookingId == booking.Id &&
                        t.BookingTransactionType == BookingTransactionType.Sell &&
                        t.SettlementStatus == SettlementStatus.Settled &&
                        !t.OciRecycled &&
                        !t.Deleted);

                    if (pendingOciSell != null)
                    {
                        _logger.LogWarning(
                            "Skipping FVOCI booking {BookingId} — OCI Recycling has not cleared a settled sell yet", booking.Id);
                        continue;
                    }
                }

                // Same-attempt idempotency, keyed on SettlementDate rather than MaturityDate —
                // MaturityDate is fixed at the instrument's true maturity date across retries,
                // so it can't be used to detect "already attempted today".
                var existingJob = await _maturityJobRepo.GetBy(x =>
                    x.ProductId == product.Id &&
                    x.SecurityBookingId == booking.Id &&
                    x.SettlementDate == coreBankingDate);

                if (existingJob != null)
                {
                    _logger.LogInformation(
                        "Skipping existing maturity job for BookingId: {BookingId}, ProductId: {ProductId}, SettlementDate: {Date}",
                        booking.Id, product.Id, coreBankingDate);
                    continue;
                }

                //var subCategory = TryParseCategory(product.InstrumentName);
                var portfolio = await PortfolioCategoryResolver.ResolveAsync(
                   _portfolioRepo, booking.Portfolio_Type_Category,
                   product.InterestBearingInstrumentType, product.InstrumentName, requireActive: true);

                //var portfolio = await _portfolioRepo.GetBy(x =>
                //    x.Category == booking.Portfolio_Type_Category &&
                //    x.Deleted == false &&
                //    x.Sub_Category == subCategory &&
                //    x.State == ProductState.Active);

                if (portfolio == null)
                {
                    // SEC-291: don't silently skip — record a VISIBLE failed job (and EOC error) so the
                    // un-maturable booking surfaces instead of lingering at par with the product wrongly
                    // flipped to Matured. Ops configures the GL mapping, then a retry can complete it.
                    var reason = $"No active PortfolioCategory GL mapping for {booking.Portfolio_Type_Category} / {product.InstrumentName} — booking cannot be matured until the mapping is configured.";
                    _logger.LogError("Booking {BookingId} — {Reason}", booking.Id, reason);
                    maturityJobEntries.Add(BuildUnmaturableJob(booking, product, coreBankingDate, model, reason));
                    await PublishUnmaturableEocLog(model, reason);
                    continue;
                }

                // Validation 6 — settlement instructions must exist before a job is created;
                // otherwise the failure only surfaces later as an opaque journal-posting error.
                if (string.IsNullOrWhiteSpace(portfolio.CBN_NostroAccount) || string.IsNullOrWhiteSpace(portfolio.FaceValueAccount))
                {
                    var reason = $"Settlement instructions (CBN_NostroAccount/FaceValueAccount) missing on the PortfolioCategory GL mapping for {booking.Portfolio_Type_Category} / {product.InstrumentName}.";
                    _logger.LogError("Booking {BookingId} — {Reason}", booking.Id, reason);
                    maturityJobEntries.Add(BuildUnmaturableJob(booking, product, coreBankingDate, model, reason));
                    await PublishUnmaturableEocLog(model, reason);
                    continue;
                }

                maturityJobEntries.Add(new SecurityMaturityEodJob
                {
                    Id = Guid.NewGuid(),
                    ProductId = product.Id,
                    SecurityBookingId = booking.Id,
                    InstrumentName = product.InstrumentName,
                    SecurityName = booking.SecurityName,
                    // The instrument's true maturity date — fixed across retries.
                    MaturityDate = booking.MaturityDate,
                    FaceValue = booking.FaceValue,
                    CBN_NostroAccount = portfolio.CBN_NostroAccount,
                    FaceValueAccount = portfolio.FaceValueAccount,
                    NewInvestmentAccount = portfolio.NewInvestmentAccount,
                    CouponRecievableAccount = portfolio.CouponRecievableAccount,
                    Category = portfolio.Category,
                    Currency = product.Currency,
                    ISIN = product.ISIN,
                    SubPortfolioId = booking.SubPortfolioId,
                    BookValue = booking.BookValue,
                    // The date THIS attempt is processed on — equals MaturityDate on the first
                    // try, later on a retry of a partially/un-settled position.
                    SettlementDate = coreBankingDate,
                    MaturityProcessingStatus = MaturityProcessingStatus.Pending,
                    IsSuccessful = false,
                    RetryCount = 0,
                    IsFinalFailure = false,
                    Status = Status.Pending,
                    Created_At = DateTime.UtcNow,
                    Created_By = model.eocRunName,
                    Created_By_Branch = model.branchCode,
                    Created_By_BranchName = model.branchName,
                    Created_By_Id = model.id,
                    EocRequestModel = JsonConvert.SerializeObject(model)
                });
            }

            if (maturityJobEntries.Any())
                await _maturityJobRepo.AddManyAsync(maturityJobEntries);

            // Progress log (created N jobs) BEFORE processing — non-terminal, so it must precede
            // ExecuteTransaction's terminal "Completed maturity processing" log, not follow it.
            var logObjects = maturityJobEntries
                .Select(job => new LogObject
                {
                    accountNumber = job.CBN_NostroAccount,
                    amountToAccrue = job.FaceValue
                }).ToList();

            await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
            {
                RequestModel = model,
                ActivityStatus = ActivityStatus.Successful.ToString(),
                LogMessage = $"Maturity Processing initiated for {maturityJobEntries.Count} securities with total face value {maturityJobEntries.Sum(x => x.FaceValue)}",
                LogLevel = LogLevel.Information.ToString(),
                AuditLogToken = "Null",
                ImpactedDatabaseTables = new List<string> { "SecurityMaturityEodJob" },
                HasActivityRunEnded = false,
                TotalSuccessful = 0,
                TotalFailed = 0,
                IsSuccess = true,
                LogObjects = logObjects
            });

            // Process, then complete the stage from the ACTUAL settlement outcome. (Deriving the
            // failure count from maturityJobEntries here is wrong — those in-memory jobs stay Pending
            // because ExecuteTransaction reloads and mutates fresh DB rows; jobsFailed was always 0.)
            var exec = await ExecuteTransaction(model, coreBankingDate);

            await _eodStage.CompleteStageAsync(EodStage.Maturity, model, coreBankingDate, new EodStageOutcome
            {
                Eligible = exec.eligible,
                Processed = exec.success,
                Failed = exec.fail,
                Skipped = exec.orphaned,
                Details = $"Maturity processed {exec.eligible} job(s): {exec.success} settled, {exec.fail} failed"
                    + (exec.orphaned > 0 ? $", {exec.orphaned} skipped (booking deleted)" : "") + "."
            });

            return "DONE";
        }

        private async Task<string> AbortForDependency(EocRequestModel model, DateOnly coreBankingDate, string dependencyName)
        {
            _logger.LogWarning(
                "{Dependency} has not completed for {Date}. Maturity processing aborted.", dependencyName, coreBankingDate);

            await _eodStage.CompleteStageAsync(EodStage.Maturity, model, coreBankingDate,
                EodStageOutcome.Blocked($"{dependencyName} has not completed for {coreBankingDate}"));

            await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
            {
                RequestModel = model,
                ActivityStatus = ActivityStatus.Failed.ToString(),
                LogMessage = $"Aborted: {dependencyName} has not completed for {coreBankingDate}",
                LogLevel = LogLevel.Warning.ToString(),
                AuditLogToken = "Null",
                ImpactedDatabaseTables = new List<string> { "SecurityMaturityEodJob" },
                HasActivityRunEnded = true,
                TotalSuccessful = 0,
                TotalFailed = 0,
                IsSuccess = false,
                LogObjects = new List<LogObject>()
            });

            return "ABORTED_DEPENDENCY_NOT_MET";
        }

        // Returns the ACTUAL processing outcome (eligible jobs, settled, failed) so the caller can
        // complete the Maturity stage from real results. The caller must NOT re-derive the failure
        // count from the in-memory job list it created — those instances stay Status.Pending because
        // this method reloads and mutates fresh DB rows, so the in-memory copies never see the update.
        public async Task<(int eligible, int success, int fail, int orphaned)> ExecuteTransaction(EocRequestModel model, DateOnly coreBankingDate)
        {
            var unprocessedJobs = await _maturityJobRepo.GetAsync(
                x => !x.IsSuccessful && !x.IsFinalFailure && x.Status == Status.Pending);

            int successCount = 0, failCount = 0, orphanedCount = 0;
            var affectedSubPortfolioIds = new HashSet<Guid>();

            foreach (var job in unprocessedJobs)
            {
                try
                {
                    var booking = await _bookingRepo.GetByIdAsync(job.SecurityBookingId);
                    if (booking == null)
                    {
                        // The position no longer exists (e.g. the booking was soft-deleted). This is a
                        // data-cleanup situation, NOT a maturity processing failure — finalise the
                        // orphaned job so it never re-runs, but count it as SKIPPED so it does not fail
                        // the whole EOD maturity stage (which was turning red just because deleted test
                        // bookings left pending jobs behind).
                        job.FailureReason = "SecurityBooking not found (orphaned job)";
                        job.Remarks = "Skipped: SecurityBooking not found — orphaned job finalized";
                        job.IsFinalFailure = true;
                        job.Status = Status.Failed;
                        job.MaturityProcessingStatus = MaturityProcessingStatus.Failed;
                        orphanedCount++;
                        _logger.LogWarning(
                            "Maturity: orphaned job {JobId} — SecurityBooking {BookingId} not found; finalised and skipped. RunId: {RunId}",
                            job.Id, job.SecurityBookingId, model.eocRunId);
                        await _maturityJobRepo.UpdateAsync(job);
                        continue;
                    }

                    // Step 2 — lock the booking as Processing before any GL call. Prevents a
                    // concurrent engine run or manual retry from picking up the same booking
                    // while settlement is in flight.
                    booking.MaturityProcessingStatus = MaturityProcessingStatus.Processing;
                    await _bookingRepo.UpdateAsync(booking);

                    job.Status = Status.Processing;
                    job.MaturityProcessingStatus = MaturityProcessingStatus.Processing;
                    await _maturityJobRepo.UpdateAsync(job);

                    // ── Step 7 — principal redemption ────────────────────────────────
                    // Independent of the coupon leg below: Scenario 4 requires the coupon to be
                    // settled even when principal is not, and vice versa for Scenario 5.
                    var expectedPrincipal = job.FaceValue;
                    var actualPrincipalReceived = booking.ActualPrincipalReceived ?? expectedPrincipal;
                    actualPrincipalReceived = Math.Max(0m, Math.Min(actualPrincipalReceived, expectedPrincipal));
                    var principalOutstanding = Math.Max(0m, expectedPrincipal - actualPrincipalReceived);
                    var principalFullySettled = actualPrincipalReceived > 0m && principalOutstanding <= 0m;

                    JournalPostResponse principalJournalRsp = null;
                    string principalPostingError = null;

                    if (actualPrincipalReceived > 0m)
                    {
                        principalJournalRsp = await PostJournal(job, actualPrincipalReceived);
                        if (!principalJournalRsp.IsSuccess)
                            principalPostingError = principalJournalRsp.ErrorMessage ?? "Unable to process journal posting";
                    }

                    if (principalPostingError != null)
                        throw new Exception($"Principal journal posting failed: {principalPostingError}");

                    // ── Step 6 — final coupon settlement ─────────────────────────────
                    var (couponWasDue, expectedCoupon, receivedCoupon, couponFullySettled) =
                        await SettleFinalCoupon(booking, job, coreBankingDate);

                    job.ExpectedCoupon = expectedCoupon;
                    job.CouponPaid = receivedCoupon;
                    job.OutstandingCoupon = Math.Max(0m, expectedCoupon - receivedCoupon);
                    job.PrincipalRedeemed = actualPrincipalReceived;
                    job.OutstandingPrincipal = principalOutstanding;

                    // ── Step 8/9 — derive the settlement outcome from both legs ──────
                    MaturityProcessingStatus outcome;
                    if (principalFullySettled && couponFullySettled)
                        outcome = MaturityProcessingStatus.Completed;
                    else if (actualPrincipalReceived <= 0m && receivedCoupon <= 0m)
                        outcome = MaturityProcessingStatus.MaturityDefaulted;
                    else if (actualPrincipalReceived <= 0m && receivedCoupon > 0m)
                        outcome = MaturityProcessingStatus.MaturedAwaitingRedemption;
                    else if (principalFullySettled && !couponFullySettled)
                        outcome = MaturityProcessingStatus.CouponSettlementPending;
                    else
                        outcome = MaturityProcessingStatus.PartiallySettled;

                    job.MaturityProcessingStatus = outcome;
                    job.IsSuccessful = outcome == MaturityProcessingStatus.Completed;
                    job.Status = Status.Completed;
                    job.TransactionReference = principalJournalRsp?.value?.transactionId ?? job.TransactionReference;
                    job.Remarks = outcome.ToString();
                    job.JournalResponse = JsonConvert.SerializeObject(principalJournalRsp);
                    job.Updated_At = DateTime.UtcNow;

                    // ── Step 10/11 — only fully-settled positions close ──────────────
                    if (outcome == MaturityProcessingStatus.Completed)
                    {
                        booking.Position = 0;
                        booking.FaceValue = 0;

                        // SEC-291: a matured position is fully closed, so zero the cost-basis and
                        // valuation fields as well. Previously only Position/FaceValue were cleared,
                        // leaving Book Value and Market Value (BookValue + MTM/OCI) stranded on a flat
                        // position. Mirrors the full-close in PortFolioBalancing.porfolioUpdateForSell.
                        booking.BookValue = 0;
                        booking.Premium = 0;
                        booking.Discount = 0;
                        booking.WeightedAverage = 0;
                        booking.Mtm_Adjustment_Amount = 0;
                        booking.OciReserve = 0;
                        booking.UnrealisedGainLoss = 0;
                        booking.Consideration = 0;

                        // Step 13 — flag booking for EIR recompute so Interest Engine
                        // excludes this holding from the next weighted-average EIR pass.
                        booking.EIR_Recompute_Flag = true;
                        booking.EIR_Last_Recompute_Date = coreBankingDate;

                        // The Coupon Engine filters by ProcessingStatus, so any schedule left as
                        // Pending would be picked up and incorrectly paid after principal has
                        // already been redeemed.
                        var futureSchedules = await _couponScheduleRepo.GetAsync(s =>
                            s.SecurityBookingId == job.SecurityBookingId &&
                            s.CouponDate >= coreBankingDate &&
                            s.ProcessingStatus != CouponProcessingStatus.Completed);

                        foreach (var schedule in futureSchedules)
                        {
                            schedule.ProcessingStatus = CouponProcessingStatus.Cancelled;
                            await _couponScheduleRepo.UpdateAsync(schedule);
                        }

                        if (futureSchedules.Any())
                            _logger.LogInformation(
                                "Cancelled {Count} future coupon schedules for BookingId {BookingId}",
                                futureSchedules.Count(), job.SecurityBookingId);
                    }
                    else if (actualPrincipalReceived > 0m)
                    {
                        // Partial principal received — reduce the outstanding balance but leave
                        // the position active (Scenario 6: "Position remains active. Treasury
                        // follows up."). A future run will pick it back up via the retry query.
                        booking.FaceValue -= actualPrincipalReceived;
                        booking.Position -= actualPrincipalReceived;
                    }

                    booking.MaturityProcessingStatus = outcome;
                    await _bookingRepo.UpdateAsync(booking);

                    if (booking.SubPortfolioId.HasValue &&
                        (outcome == MaturityProcessingStatus.Completed || actualPrincipalReceived > 0m))
                        affectedSubPortfolioIds.Add(booking.SubPortfolioId.Value);

                    successCount++;
                    _logger.LogInformation(
                        "Maturity processed for {InstrumentName} — Outcome: {Outcome}, PrincipalReceived: {Principal}, CouponReceived: {Coupon}",
                        job.InstrumentName, outcome, actualPrincipalReceived, receivedCoupon);
                }
                catch (Exception ex)
                {
                    // Phase 1.4 — increment the retry counter and mark the job as final failure
                    // once it has been attempted 3 times. Final failures are excluded from all
                    // future retry sweeps and surfaced as permanent errors in the EOC log. This
                    // is a technical/GL failure path, distinct from the business outcomes above.
                    job.RetryCount += 1;
                    job.FailureReason = ex.Message;
                    job.Remarks = $"Failed: {ex.Message}";
                    job.IsFinalFailure = job.RetryCount >= 3;
                    job.Status = Status.Failed;
                    job.MaturityProcessingStatus = job.IsFinalFailure
                        ? MaturityProcessingStatus.Failed
                        : MaturityProcessingStatus.Pending;
                    failCount++;

                    _logger.LogError(ex, "Exception processing maturity for job {JobId} | {InstrumentName}",
                        job.Id, job.InstrumentName);

                    await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                    {
                        RequestModel = model,
                        ActivityStatus = ActivityStatus.Failed.ToString(),
                        LogMessage = ex.Message,
                        LogLevel = LogLevel.Error.ToString(),
                        AuditLogToken = "Null",
                        ImpactedDatabaseTables = new List<string> { "SecurityMaturityEodJob" },
                        HasActivityRunEnded = false,
                        TotalSuccessful = 0,
                        TotalFailed = 1,
                        IsSuccess = false,
                        LogObjects = new List<LogObject>()
                    });
                }

                await _maturityJobRepo.UpdateAsync(job);

                await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                {
                    RequestModel = model,
                    ActivityStatus = job.IsSuccessful
                        ? ActivityStatus.Successful.ToString()
                        : ActivityStatus.Failed.ToString(),
                    LogMessage = job.Remarks,
                    LogLevel = job.IsFinalFailure
                        ? LogLevel.Error.ToString()
                        : LogLevel.Information.ToString(),
                    AuditLogToken = "Null",
                    ImpactedDatabaseTables = new List<string> { "SecurityMaturityEodJob" },
                    HasActivityRunEnded = job.IsSuccessful || job.IsFinalFailure,
                    TotalSuccessful = job.IsSuccessful ? 1 : 0,
                    TotalFailed = job.IsSuccessful ? 0 : 1,
                    IsSuccess = job.IsSuccessful,
                    LogObjects = new List<LogObject>()
                });
            }

            // Phase 2.1 — mark a product Inactive only when EVERY one of its bookings has fully matured.
            // SEC-291: check the product's BOOKINGS (not just the jobs processed this run) — a booking that
            // couldn't be processed (e.g. a missing GL mapping, now surfaced as a failed job above) must NOT
            // let the product flip to Inactive and drop out of future maturity runs while it sits at par.
            // Inactive (not the separate Matured state) so the product and its trade history stay visible
            // in the product catalog and holdings dashboards, which only exclude Matured records.
            var candidateProductIds = unprocessedJobs.Select(j => j.ProductId).Distinct().ToList();

            foreach (var productId in candidateProductIds)
            {
                var liveBookings = await _bookingRepo.GetAsync(b =>
                    b.ProductId == productId && !b.Deleted && b.FaceValue > 0m &&
                    b.MaturityProcessingStatus != MaturityProcessingStatus.Completed);
                if (liveBookings.Any())
                    continue; // a booking of this product hasn't matured yet — keep the product Active

                var product = await _productRepo.GetByIdAsync(productId);
                if (product != null)
                {
                    product.State = ProductState.Inactive;
                    await _productRepo.UpdateAsync(product);
                    _logger.LogInformation("Product {ProductId} state set to Inactive after full maturity", productId);
                }
            }

            // Steps 12 & 13 — recompute sub-portfolio metrics from remaining active bookings.
            // Weighted average EIR = sum(BookValue × EIR) / sum(BookValue) across non-matured
            // holdings. Triggered for any sub-portfolio that received any principal this run,
            // not just ones that fully closed — a partial redemption still changes the balance.
            foreach (var subPortfolioId in affectedSubPortfolioIds)
            {
                var subPortfolio = await _subPortfolioRepo.GetByIdAsync(subPortfolioId);
                if (subPortfolio == null) continue;

                var remainingBookings = await _bookingRepo.GetAsync(b =>
                    b.SubPortfolioId == subPortfolioId &&
                    b.Deleted == false &&
                    b.MaturityProcessingStatus != MaturityProcessingStatus.Completed);

                subPortfolio.TotalFaceValue = remainingBookings.Sum(b => b.FaceValue);
                subPortfolio.TotalBookValue = remainingBookings.Sum(b => b.BookValue);
                subPortfolio.TotalPremium = remainingBookings.Sum(b => b.Premium);
                subPortfolio.TotalDiscount = remainingBookings.Sum(b => b.Discount);

                subPortfolio.SubPortfolioEIR = subPortfolio.TotalBookValue > 0
                    ? remainingBookings.Sum(b => b.BookValue * b.PortfolioEIR) / subPortfolio.TotalBookValue
                    : 0;

                subPortfolio.LastAggregatedAt = DateTime.UtcNow;
                await _subPortfolioRepo.UpdateAsync(subPortfolio);

                _logger.LogInformation(
                    "SubPortfolio {SubPortfolioId} metrics recomputed after maturity. " +
                    "TotalFaceValue={TotalFaceValue}, TotalBookValue={TotalBookValue}, SubPortfolioEIR={EIR}",
                    subPortfolioId, subPortfolio.TotalFaceValue, subPortfolio.TotalBookValue, subPortfolio.SubPortfolioEIR);
            }

            // Phase 7.1 — publish the final EOC activity log for this maturity run.
            await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
            {
                RequestModel = model,
                ActivityStatus = failCount == 0
                    ? ActivityStatus.Successful.ToString()
                    : ActivityStatus.Failed.ToString(),
                LogMessage = $"Completed maturity processing. Success: {successCount}, Failed: {failCount}"
                    + (orphanedCount > 0 ? $", Skipped (orphaned/booking deleted): {orphanedCount}" : ""),
                LogLevel = failCount == 0
                    ? LogLevel.Information.ToString()
                    : LogLevel.Error.ToString(),
                AuditLogToken = "Null",
                ImpactedDatabaseTables = new List<string> { "SecurityMaturityEodJob" },
                HasActivityRunEnded = true,
                TotalSuccessful = successCount,
                TotalFailed = failCount,
                IsSuccess = failCount == 0,
                LogObjects = new List<LogObject>()
            });

            return (unprocessedJobs.Count, successCount, failCount, orphanedCount);
        }

        // ── Step 6 — final coupon settlement ────────────────────────────────────
        // Owned entirely by the Maturity Engine: settles the coupon due on a maturing booking's
        // own maturity date. Independent of PostJournal's principal leg — either can fully,
        // partially, or not settle regardless of the other's outcome (Scenarios 4, 5).
        //
        // Returns (CouponWasDue, ExpectedAmount, ReceivedAmount, IsFullySettled) — the last flag
        // is true both when the full amount was received AND when no coupon was due at all, so
        // callers can treat "nothing owed" and "fully paid" the same way when deriving status.
        // SEC-291: a maturing booking that can't be processed (no active GL mapping, or missing settlement
        // instructions) is recorded as a VISIBLE failed job instead of being silently skipped — so it shows
        // up for ops and keeps its product out of the "Matured" flip (which now requires every booking to
        // have matured). Non-final, so a retry can complete it once the mapping is configured.
        private SecurityMaturityEodJob BuildUnmaturableJob(
            SecurityBooking booking, Product product, DateOnly coreBankingDate, EocRequestModel model, string reason)
            => new SecurityMaturityEodJob
            {
                Id = Guid.NewGuid(),
                ProductId = product.Id,
                SecurityBookingId = booking.Id,
                InstrumentName = product.InstrumentName,
                SecurityName = booking.SecurityName,
                MaturityDate = booking.MaturityDate,
                FaceValue = booking.FaceValue,
                SubPortfolioId = booking.SubPortfolioId,
                BookValue = booking.BookValue,
                Category = booking.Portfolio_Type_Category,
                Currency = product.Currency,
                ISIN = product.ISIN,
                SettlementDate = coreBankingDate,
                Status = Status.Failed,
                MaturityProcessingStatus = MaturityProcessingStatus.Pending,
                IsSuccessful = false,
                IsFinalFailure = false,
                RetryCount = 0,
                FailureReason = reason,
                Remarks = $"Failed: {reason}",
                Created_At = DateTime.UtcNow,
                Created_By = model.eocRunName,
                Created_By_Branch = model.branchCode,
                Created_By_BranchName = model.branchName,
                Created_By_Id = model.id,
                EocRequestModel = JsonConvert.SerializeObject(model)
            };

        private Task PublishUnmaturableEocLog(EocRequestModel model, string reason) =>
            _eocLogService.PublishEocActivityLog(new EocActivityLogModel
            {
                RequestModel = model,
                ActivityStatus = ActivityStatus.Failed.ToString(),
                LogMessage = reason,
                LogLevel = LogLevel.Error.ToString(),
                AuditLogToken = "Null",
                ImpactedDatabaseTables = new List<string> { "SecurityMaturityEodJob", "SecurityBooking" },
                HasActivityRunEnded = false,
                TotalSuccessful = 0,
                TotalFailed = 1,
                IsSuccess = false,
                LogObjects = new List<LogObject>()
            });

        private async Task<(bool CouponWasDue, decimal ExpectedAmount, decimal ReceivedAmount, bool IsFullySettled)>
            SettleFinalCoupon(SecurityBooking booking, SecurityMaturityEodJob job, DateOnly settlementDate)
        {
            // Nothing left to collect — either no coupon was ever due, or a prior attempt
            // (today or an earlier retry) already collected it in full.
            if (booking.AccruedInterest <= 0)
                return (false, 0m, 0m, true);

            // Same-attempt idempotency guard: has a coupon payment already been recorded for
            // this booking on this exact settlement date?
            var alreadyPaid = await _couponPaymentRepo.GetBy(p =>
                p.SecurityCode == booking.SecurityCode &&
                p.PaymentDate == settlementDate &&
                p.IsProcessed);

            if (alreadyPaid != null)
                return (true, booking.AccruedInterest, booking.AccruedInterest, true);

            var schedule = await _couponScheduleRepo.GetBy(s =>
                s.SecurityBookingId == booking.Id &&
                s.CouponDate == job.MaturityDate &&
                s.ProcessingStatus != CouponProcessingStatus.Completed &&
                s.ProcessingStatus != CouponProcessingStatus.Cancelled);

            if (schedule == null)
                return (false, 0m, 0m, true);

            var expectedAmount = booking.AccruedInterest;

            // Treasury/Ops-confirmed receipt. Null = assume the issuer paid in full (normal case).
            var receivedAmount = schedule.IssuerAmountReceived ?? expectedAmount;
            receivedAmount = Math.Max(0m, Math.Min(receivedAmount, expectedAmount));

            if (receivedAmount <= 0)
            {
                // Nothing received this attempt (Scenario 4/7's coupon leg). No journal, no
                // schedule change — leave it open so a future retry finds it again.
                return (true, expectedAmount, 0m, false);
            }

            var transactionRef = $"CPN_{booking.SecurityCode}_{settlementDate:yyyyMMdd}_{Guid.NewGuid().ToString("N")[..8]}";

            var payment = new CouponPayment
            {
                Id = Guid.NewGuid(),
                SecurityCode = booking.SecurityCode,
                PaymentDate = settlementDate,
                FaceValueHeld = booking.FaceValue,
                CouponRate = schedule.CouponRate,
                CouponAmount = receivedAmount,
                TransactionReference = transactionRef,
                ProcessingDateTime = DateTime.UtcNow,
                Currency = booking.Currency,
                IsProcessed = true,
                ProcessingStatus = "Processed",
                PortfolioType = booking.Portfolio_Type_Category,
            };

            var journal = new JournalPostModel
            {
                requestId = $"{job.Id}_CPN",
                currencyCode = booking.Currency,
                reconciliationRemarks = $"Final coupon at maturity for {booking.SecurityCode}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                valueDate = settlementDate,
                ChannelId = "EOC_001"
            };

            // Coupon settlement entry:
            //   Dr Settlement Account (CBN_NostroAccount) — cash received from issuer
            //   Cr Coupon Receivable  (CouponRecievableAccount) — clear the receivable built up
            //                                                      by the Interest Engine
            journal.AddDebitEntry(new()
            {
                debitAmount = receivedAmount,
                debitAccountNumber = job.CBN_NostroAccount,
                debitNarration = $"Coupon received for {booking.SecurityCode} - {transactionRef}"
            });
            journal.AddCreditEntry(new()
            {
                creditAmount = receivedAmount,
                creditAccountNumber = job.CouponRecievableAccount,
                creditNarration = $"Clear coupon receivable for {booking.SecurityCode} - {transactionRef}"
            });

            journal.approvedBy = Environment.GetEnvironmentVariable(EnvNames.EodUser);
            journal.postedBy = journal.approvedBy;
            journal.InitiatedBy = journal.approvedBy;
            // CAMS rejects a blank branch code, and Created_By_Branch may be "" (not null) so `??` won't
            // catch it. Use the booking's originating branch CODE for all three (Approved_By_BranchName is
            // a display NAME, not a code), falling back to a non-blank placeholder.
            var maturityBranchCode = string.IsNullOrWhiteSpace(booking.Created_By_Branch)
                ? Guid.Empty.ToString()
                : booking.Created_By_Branch;
            journal.InitiatedByBranchCode = maturityBranchCode;
            journal.PostedByBranchCode = maturityBranchCode;
            journal.ApprovedByBranchCode = maturityBranchCode;

            var journalRsp = await PostJournalInternal(journal);

            if (!journalRsp.IsSuccess)
                throw new Exception($"Final coupon journal failed for booking {booking.Id}: {journalRsp.ErrorMessage}");

            await _couponPaymentRepo.AddAsync(payment);

            // Reduce the receivable by exactly what came in — a partial receipt leaves the
            // remainder on the booking so a future retry's "expected" amount is correct.
            booking.AccruedInterest = Math.Max(0m, expectedAmount - receivedAmount);

            var fullySettled = booking.AccruedInterest <= 0;

            // Only close the schedule out once the full amount has been collected — a partial
            // receipt must stay eligible for this method's own retry lookup to find again.
            schedule.ProcessingStatus = fullySettled
                ? CouponProcessingStatus.Completed
                : CouponProcessingStatus.PartiallyProcessed;
            schedule.IsProcessed = fullySettled;
            schedule.ProcessedDate = settlementDate;
            schedule.ProcessedAmount = (schedule.ProcessedAmount ?? 0m) + receivedAmount;
            await _couponScheduleRepo.UpdateAsync(schedule);

            return (true, expectedAmount, receivedAmount, fullySettled);
        }

        public async Task<JournalPostResponse> PostJournal(SecurityMaturityEodJob job, decimal amount)
        {
            // Principal redemption entry (all portfolio types — Scenarios 1, 2, 3, 6, 9):
            //   Dr Settlement Account (CBN_NostroAccount) — cash received from issuer
            //   Cr Investment Asset   (FaceValueAccount)  — derecognise the holding by the
            //                                               amount actually received
            // Premium/discount is already fully amortised by the Interest Engine before maturity
            // (Scenario 3), so BookValue == FaceValue at this point — no gain/loss entry needed.
            // amount may be less than job.FaceValue on a partial redemption (Scenario 6).
            var journal = new JournalPostModel
            {
                currencyCode = job.Currency,
                reconciliationRemarks = $"Maturity Payment Of {amount} For {job.SecurityName}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                // job.Id is unique per settlement attempt — a retry creates a fresh job row, so
                // this can't collide with an earlier partial attempt's requestId.
                requestId = job.Id.ToString()
            };

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = job.CBN_NostroAccount,
                debitAmount = amount,
                debitNarration = $"Maturity Payment For {job.SecurityName}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = job.FaceValueAccount,
                creditAmount = amount,
                creditNarration = $"Maturity Payment For {job.SecurityName}"
            });

            journal.ValidateJournalEod(job.Created_By_Branch);

            job.JournalPayload = JsonConvert.SerializeObject(journal); // capture exact payload sent to GL before posting
            return await PostJournalInternal(journal);
        }

        private async Task<JournalPostResponse> PostJournalInternal(JournalPostModel model)
        {
            var baseUrl = Environment.GetEnvironmentVariable(EnvNames.journalPostingUrl);
            var url = $"{baseUrl}/postjournal";

            _logger.LogInformation("JournalPost Request: {Request}", JsonConvert.SerializeObject(model));

            var result = await _client.PostDatawithkey<JournalPostResponse>(model, url, null, "", true);

            _logger.LogInformation("JournalPost Response: {Response}", JsonConvert.SerializeObject(result));

            if (!result.status)
                return new JournalPostResponse { ErrorMessage = result.message };

            if (!result.data.IsSuccess)
                return new JournalPostResponse
                {
                    ErrorMessage = string.Join(",",
                        result.data?.errors?.Values.SelectMany(e => e).Select(er => er).ToArray()
                        ?? Array.Empty<string>())
                };

            return result.data;
        }

        //private static readonly Dictionary<string, Security_Category> _map =
        //    new(StringComparer.OrdinalIgnoreCase)
        //    {
        //        { "NIGTB", Security_Category.NIGTB },
        //        { "FGN Bonds", Security_Category.FGN_Bonds },
        //        { "Euro Bonds", Security_Category.Euro_Bonds },
        //        { "FGN Euro Bonds", Security_Category.FGN_Euro_Bonds },
        //        { "Corporate Euro Bond", Security_Category.Corporate_Euro_Bond },
        //        { "Corporate Bond", Security_Category.Corporate_Bond },
        //        { "State Bond", Security_Category.State_Bond },
        //        { "Other Bond", Security_Category.Other_Bond },
        //        { "Prommisory Bond", Security_Category.Prommisory_Bond },
        //        { "NGOMOB", Security_Category.NGOMOB },
        //        { "NIGPN", Security_Category.NIGPN },
        //        { "CP", Security_Category.CP },
        //        { "NGSPEB", Security_Category.NGSPEB },
        //    };

        //public static Security_Category? TryParseCategory(string input)
        //{
        //    if (string.IsNullOrWhiteSpace(input)) return null;

        //    return _map.TryGetValue(input.Trim(), out var category)
        //        ? category
        //        : null;
        //}
    }
}
