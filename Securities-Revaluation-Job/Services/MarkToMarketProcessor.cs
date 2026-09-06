using Microsoft.Extensions.Configuration;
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
using Securities.Functions.Features.Discounts;
using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Runtime.InteropServices.Marshalling;
using System.Text.Json;
using System.Threading;

namespace Securities_Revaluation_Job.Services
{
    public class MarkToMarketProcessor : IMarkToMarketProcessor
    {
        private readonly ILogger<MarkToMarketProcessor> _logger;
        private readonly IGenericRepository<MarkToMarketInstrument> _mtmInstrumentRepo;
        private readonly IGenericRepository<SecurityBooking> _bookingRepo;
        private readonly IGenericRepository<Product> _productRepo;
        private readonly IGenericRepository<PortfolioCategory> _portfolioCategoryRepo;
        private readonly IGenericRepository<SubPortfolio> _subPortfolioRepo;
        private readonly IGenericRepository<SecurityValuationEodEntry> _valuationEntryRepo;
        private readonly IGenericRepository<CouponAccrualAndAmortizationEod> _interestEngineEodRepo;
        private readonly IJournalPostService _journalPostService;
        private readonly IEocLogService _eocLogService;
        private readonly ILoginService _loginService;
        private readonly IConfiguration _configuration;
        private readonly IEodStageService _eodStage;
        // Max seconds to wait for the system-user auth token before failing the run fast.
        private const int AuthTimeoutSeconds = 45;
        // Concurrent CAMS journal posts during valuation. The dominant cost is the per-holding journal
        // HTTP call; posting them in bounded parallel (instead of serially) is what keeps 500+ holdings
        // under the target. Bounded so CAMS/auth aren't flooded — tune per CAMS throughput.
        // Kept LOW: every valuation journal in a portfolio category writes the SAME shared GL rows
        // (FairValue-Adjustment + OCI-Reserve / P&L), so the central journal service serializes on those
        // row locks anyway — a high degree adds no throughput but piles up deadlock (40P01) victims.
        // Transient deadlocks are also retried in JournalPostingService.PostJournal.
        private const int MtmMaxParallelism = 4;

        public MarkToMarketProcessor(
            ILogger<MarkToMarketProcessor> logger,
            IGenericRepository<MarkToMarketInstrument> mtmInstrumentRepo,
            IGenericRepository<SecurityBooking> bookingRepo,
            IGenericRepository<Product> productRepo,
            IGenericRepository<PortfolioCategory> portfolioCategoryRepo,
            IGenericRepository<SubPortfolio> subPortfolioRepo,
            IGenericRepository<SecurityValuationEodEntry> valuationEntryRepo,
            IGenericRepository<CouponAccrualAndAmortizationEod> interestEngineEodRepo,
            IJournalPostService journalPostService,
            IEocLogService eocLogService,
            ILoginService loginService,
            IConfiguration configuration,
            IEodStageService eodStage)
        {
            _logger = logger;
            _mtmInstrumentRepo = mtmInstrumentRepo;
            _bookingRepo = bookingRepo;
            _productRepo = productRepo;
            _portfolioCategoryRepo = portfolioCategoryRepo;
            _subPortfolioRepo = subPortfolioRepo;
            _valuationEntryRepo = valuationEntryRepo;
            _interestEngineEodRepo = interestEngineEodRepo;
            _journalPostService = journalPostService;
            _eocLogService = eocLogService;
            _loginService = loginService;
            _configuration = configuration;
            _eodStage = eodStage;
        }

        public async Task ProcessAsync(EocRequestModel model)
        {
            var businessDate = DateOnly.TryParse(model.coreBankingDate, out var parsedDate)
               ? parsedDate
               : DateOnly.FromDateTime(DateTime.Now);

            _logger.LogInformation(
                "Mark-to-Market Processing started - RunId: {RunId}, Date: {Date}, ForceRerun: {ForceRerun}, RequestPayload: {Payload}",
                model.eocRunId, businessDate, model.ForceRerun, LogObjectFactory.SafeSerialize(model));

            await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
            {
                RequestModel = model,
                ActivityStatus = "Initiated",
                LogMessage = $"Mark-to-Market EOC process has started for date {businessDate}",
                LogLevel = LogLevel.Information.ToString(),
                AuditLogToken = "Null",
                ImpactedDatabaseTables = new List<string> { "SecurityBookings", "MarkToMarketInstruments", "SubPortfolios" },
                HasActivityRunEnded = false,
                TotalSuccessful = 0,
                TotalFailed = 0,
                IsSuccess = true,
                LogObjects = new List<LogObject> { LogObjectFactory.RequestPayload(model) }
            });

            // ── Record stage start and gate on the previous stage (Interest Engine) ──
            await _eodStage.BeginStageAsync(EodStage.Valuation, model, businessDate);
            var dependency = await _eodStage.CheckDependenciesAsync(EodStage.Valuation, businessDate);
            if (!dependency.CanRun)
            {
                _logger.LogWarning(
                    "Valuation blocked — {Message}, RunId: {RunId}", dependency.Message, model.eocRunId);
                await _eodStage.CompleteStageAsync(EodStage.Valuation, model, businessDate,
                    EodStageOutcome.Blocked(dependency.Message));
                await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                {
                    RequestModel = model,
                    ActivityStatus = "Blocked",
                    LogMessage = $"Valuation cannot run for {businessDate} — {dependency.Message}",
                    LogLevel = LogLevel.Warning.ToString(),
                    AuditLogToken = "Null",
                    ImpactedDatabaseTables = new List<string> { "SecurityBookings" },
                    HasActivityRunEnded = true,
                    TotalSuccessful = 0,
                    TotalFailed = 0,
                    IsSuccess = false,
                    Errors = dependency.Message,
                    LogObjects = new List<LogObject>()
                });
                return;
            }

            try
            {
                await ProcessMtmAdjustments(model);

                // ALL tallies are PER-BOOKING (from ValuationStatus) — retry-stable. Counting valued/
                // failed from valuation ENTRIES was wrong: a re-run re-processes every non-Valued booking
                // and APPENDS new entries, so entry-based counts inflate on each retry (why a retry read
                // "12 failed" when only 6 bookings actually failed). statusBookings = every booking MTM
                // touched this date; each carries a terminal ValuationStatus, so this is the truth.
                var statusBookings = await _bookingRepo.GetAsync(b => !b.Deleted && b.ValuationDate == businessDate);
                var valued = statusBookings.Count(b => b.ValuationStatus == ValuationStatus.Valued);
                var failedValuations = statusBookings.Count(b => b.ValuationStatus == ValuationStatus.Failed);
                var missingPrice = statusBookings.Count(b => b.ValuationStatus == ValuationStatus.Failed_Missing_Price);
                var failedValidation = statusBookings.Count(b => b.ValuationStatus == ValuationStatus.Failed_Validation);
                var skipped = statusBookings.Count(b => b.ValuationStatus == ValuationStatus.Skipped);
                var touched = valued + failedValuations + missingPrice + failedValidation + skipped;
                var missingInstruments = statusBookings
                    .Where(b => b.ValuationStatus == ValuationStatus.Failed_Missing_Price)
                    .Select(b => b.SecurityName).Distinct().Count();

                var details =
                    $"Valuation touched {touched} holding(s): {valued} valued, {failedValuations} failed."
                    + (missingPrice > 0 ? $" {missingPrice} missing market price ({missingInstruments} instrument(s))." : "")
                    + (failedValidation > 0 ? $" {failedValidation} failed validation." : "")
                    + (skipped > 0 ? $" {skipped} skipped." : "");

                // Per-booking failure detail so the activity log spells out WHY holdings failed (was an
                // empty Log Object). Hard failures listed individually; missing-price is rolled up per
                // INSTRUMENT — the actionable unit, since one uploaded price clears all its holdings.
                var failureLogObjects = statusBookings
                    .Where(b => b.ValuationStatus is ValuationStatus.Failed or ValuationStatus.Failed_Validation)
                    .Select(b => new LogObject
                    {
                        bookingId = b.Id.ToString(),
                        securityCode = b.SecurityCode,
                        instrumentName = b.SecurityName,
                        recordStatus = b.ValuationStatus.ToString(),
                        processingStep = "Mark-to-Market Valuation",
                        reasonForFailure = b.ValuationStatus == ValuationStatus.Failed_Validation
                            ? "Validation failed — GL mapping / sub-category unresolved, or invalid FVOCI short."
                            : "Valuation or journal-posting error (see the app log for the exception)."
                    })
                    .ToList();
                failureLogObjects.AddRange(statusBookings
                    .Where(b => b.ValuationStatus == ValuationStatus.Failed_Missing_Price)
                    .GroupBy(b => b.SecurityName ?? "(no SecurityName)")
                    .Select(g => new LogObject
                    {
                        instrumentName = g.Key,
                        securityCode = g.First().SecurityCode,
                        recordStatus = "Failed_Missing_Price",
                        processingStep = "Mark-to-Market Valuation",
                        reasonForFailure =
                            $"No active market price for '{g.Key}' — {g.Count()} holding(s) affected. Check " +
                            "MarkToMarketInstruments: exact InstrumentName match to the booking SecurityName, " +
                            "IsActive=true, NewPrice>0, RevaluationDate<=business date."
                    }));
                var boundedFailureLogs = failureLogObjects.Take(500).ToList();

                await _eodStage.CompleteStageAsync(EodStage.Valuation, model, businessDate, new EodStageOutcome
                {
                    Eligible = touched,
                    Processed = valued,
                    Failed = failedValuations + missingPrice + failedValidation,
                    Skipped = skipped,
                    Details = details
                });

                _logger.LogInformation(
                    "Mark-to-Market Processing completed - RunId: {RunId}, Date: {Date}. {Details}",
                    model.eocRunId, model.coreBankingDate, details);

                var hasIssues = failedValuations + missingPrice + failedValidation > 0;
                await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                {
                    RequestModel = model,
                    ActivityStatus = hasIssues ? "CompletedWithErrors" : "Successful",
                    LogMessage = $"Mark-to-Market Processing completed for {model.coreBankingDate}. {details}"
                        + (missingPrice > 0 ? " Upload market prices for the affected instruments and re-run Valuation before Snapshot & Freeze." : ""),
                    LogLevel = (hasIssues ? LogLevel.Warning : LogLevel.Information).ToString(),
                    AuditLogToken = "Null",
                    ImpactedDatabaseTables = new List<string> { "SecurityBookings", "MarkToMarketInstruments", "SubPortfolios" },
                    HasActivityRunEnded = true,
                    TotalSuccessful = valued,
                    TotalFailed = failedValuations + missingPrice + failedValidation,
                    IsSuccess = !hasIssues,
                    Errors = missingPrice > 0
                        ? $"{missingPrice} FVPL/FVOCI position(s) across {missingInstruments} instrument(s) missing a market price for {businessDate}."
                        : (failedValuations + failedValidation > 0 ? $"{failedValuations + failedValidation} holding(s) failed valuation for {businessDate}." : null),
                    LogObjects = boundedFailureLogs
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Mark-to-Market Processing failed - RunId: {RunId}, Date: {Date}",
                    model.eocRunId, model.coreBankingDate);

                await _eodStage.CompleteStageAsync(EodStage.Valuation, model, businessDate,
                    EodStageOutcome.Failure(ex.Message));

                await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                {
                    RequestModel = model,
                    ActivityStatus = "Failed",
                    LogMessage = $"Mark-to-Market Processing failed: {ex.Message}",
                    LogLevel = LogLevel.Error.ToString(),
                    AuditLogToken = "Null",
                    ImpactedDatabaseTables = new List<string> { "SecurityBookings", "MarkToMarketInstruments" },
                    HasActivityRunEnded = true,
                    TotalSuccessful = 0,
                    TotalFailed = 1,
                    IsSuccess = false,
                    LogObjects = new List<LogObject>()
                });
            }
        }

        private async Task ProcessMtmAdjustments(EocRequestModel model)
        {
            var businessDate = DateOnly.Parse(model.coreBankingDate);
            // Price-staleness WINDOW disabled by request: if no new price exists for the business date,
            // the current (most recent) price on record for the instrument is reused, with NO age limit.
            // A holding is only "missing price" if the instrument has NEVER been priced.
            // var toleranceDays = _configuration.GetValue<int>("Valuation:PriceStalenessToleranceDays");
            // var oldestAllowedPriceDate = businessDate.AddDays(-toleranceDays);

            _logger.LogInformation(
                "Starting MTM adjustments - RunId: {RunId}, BusinessDate: {Date}, PricePolicy: reuse most recent price (no staleness window)",
                model.eocRunId, businessDate);

            // ── 0. Verify the Interest Engine has run for this business date ────
            // Valuation must use BookValue after the Interest Engine's daily accrual/amortization
            // (PRD: "Runs after: EIR Recompute, Interest Engine"). At least one accrual record for
            // today is used as the completion signal, consistent with the same-style check the
            // Maturity Engine already uses for its own Valuation/OCI upstream dependencies.
            var interestEngineRanToday = await _interestEngineEodRepo.GetBy(x => x.AccrualDate == businessDate);
            if (interestEngineRanToday == null)
            {
                _logger.LogWarning(
                    "Interest Engine has not completed for {Date} — Valuation aborted. RunId: {RunId}",
                    businessDate, model.eocRunId);
                await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                {
                    RequestModel = model,
                    ActivityStatus = "Failed",
                    LogMessage = $"Aborted: Interest Engine has not completed for {businessDate}",
                    LogLevel = LogLevel.Warning.ToString(),
                    AuditLogToken = "Null",
                    ImpactedDatabaseTables = new List<string> { "SecurityBookings" },
                    HasActivityRunEnded = true,
                    TotalSuccessful = 0,
                    TotalFailed = 0,
                    IsSuccess = false,
                    LogObjects = new List<LogObject>()
                });
                return;
            }

            // ── 1. Load MTM prices uploaded FOR THIS EXACT business date ───────
            // Policy: valuation runs only for instruments whose price was uploaded for the day being run.
            // No carry-forward (a stale prior-day price is NOT reused) and no configurable tolerance window —
            // a fresh price must exist for today, else the holding is skipped (not valued).
            var allInstruments = await _mtmInstrumentRepo.GetAsync(i =>
                i.IsActive &&
                i.RevaluationDate == businessDate &&
                i.NewPrice.HasValue &&
                i.NewPrice.Value > 0);

            var instrumentsByName = allInstruments
                .GroupBy(i => i.InstrumentName)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(i => i.RevaluationDate).First());

            // ── 2. Load eligible bookings (FVPL + FVOCI, FaceValue != 0) ─────────
            var valuableBookings = await _bookingRepo.GetAsync(b =>
                (b.Portfolio_Type_Category == Portfolio_Type_Category.FVPL ||
                 b.Portfolio_Type_Category == Portfolio_Type_Category.FVOCI) &&
                !b.Deleted &&
                b.FaceValue != 0);

            if (!valuableBookings.Any())
            {
                _logger.LogInformation("No eligible FVPL/FVOCI bookings found - RunId: {RunId}", model.eocRunId);
                return;
            }

            // ── 3. Load products once ─────────────────────────────────────────────
            var productIds = valuableBookings.Select(b => b.ProductId).Distinct().ToList();
            var products = (await _productRepo.GetAsync(p => productIds.Contains(p.Id)))
                .ToDictionary(p => p.Id, p => p);

            // ── 3a. Acquire the system-user auth token ONCE for the whole run ─────
            // Previously PostValuationJournal logged in per holding — one auth round-trip for
            // every valued booking (500+ on a full run). That hammered the auth service and
            // produced sporadic timeouts that failed otherwise-valid holdings (the transient
            // "Valuation or journal-posting error" holdings that cleared on retry). Fetch once
            // here — matching the Interest Engine / OCI pattern — with a bounded wait so an
            // unreachable auth service fails the whole run fast and cleanly (caught by the outer
            // handler and recorded as a single stage Failure) rather than per holding.
            var loginTask = _loginService.SystemUserLogin(model);
            if (await Task.WhenAny(loginTask, Task.Delay(TimeSpan.FromSeconds(AuthTimeoutSeconds))) != loginTask)
                throw new TimeoutException(
                    $"System-user login did not respond within {AuthTimeoutSeconds}s — the auth service " +
                    "(AUTH_SERVICE_API_URL) is unreachable or slow from this environment.");
            var runToken = await loginTask;

            // Pre-load all GL mappings ONCE — was a PortfolioCategoryResolver DB round-trip PER holding
            // (500+ queries). Resolved in-memory below by (portfolio category, sub-category).
            var glByKey = (await _portfolioCategoryRepo.GetAsync(c => !c.Deleted))
                .GroupBy(c => (c.Category, c.Sub_Category))
                .ToDictionary(g => g.Key, g => g.First());

            int successCount = 0;
            int failedCount = 0;
            var bookingsToUpdate = new ConcurrentBag<SecurityBooking>();
            var valuationEntries = new ConcurrentBag<SecurityValuationEodEntry>();

            // Value holdings in BOUNDED PARALLEL. The per-holding CAMS journal post is the dominant cost,
            // so posting them concurrently (rather than one-at-a-time) is what brings 500+ holdings under
            // the target. Safe because: bookings are AsNoTracking/detached (no shared EF change tracker —
            // each iteration mutates its OWN booking), GL mappings are pre-loaded (no DbContext touched
            // per holding), journal posting is stateless HTTP (IHttpClientFactory), the auth token is
            // shared read-only, and the output collections/counters are thread-safe.
            await Parallel.ForEachAsync(
                valuableBookings,
                new ParallelOptions { MaxDegreeOfParallelism = MtmMaxParallelism },
                async (booking, ct) =>
                {
                    try
                    {
                        // ── HTM defensive guard ───────────────────────────────────────
                        if (booking.Portfolio_Type_Category == Portfolio_Type_Category.Amortized_Cost)
                        {
                            _logger.LogWarning("HTM booking {Id} reached valuation loop — skipped by design. — RunId: {RunId}", booking.Id, model.eocRunId);
                            return;
                        }

                        // ── Idempotency ───────────────────────────────────────────────
                        if (!model.ForceRerun &&
                            booking.ValuationDate == businessDate &&
                            booking.ValuationStatus == ValuationStatus.Valued)
                        {
                            _logger.LogInformation(
                                "Booking {Id} already valued for {Date} — skipping.", booking.Id, businessDate);
                            return;
                        }

                        // ── Product lookup ────────────────────────────────────────────
                        if (!products.TryGetValue(booking.ProductId, out var product))
                        {
                            _logger.LogWarning("Product not found for booking {Id} — RunId: {RunId}", booking.Id, model.eocRunId);
                            booking.ValuationStatus = ValuationStatus.Failed_Validation;
                            booking.ValuationDate = businessDate;
                            bookingsToUpdate.Add(booking);
                            Interlocked.Increment(ref failedCount);
                            return;
                        }

                        // ── Instrument active ─────────────────────────────────────────
                        if (product.State != ProductState.Active)
                        {
                            _logger.LogWarning("Booking {Id} skipped — instrument {Name} is inactive.", booking.Id, product.SecurityName);
                            booking.ValuationStatus = ValuationStatus.Skipped;
                            booking.ValuationDate = businessDate;
                            bookingsToUpdate.Add(booking);
                            return;
                        }

                        // ── Maturity exclusion ────────────────────────────────────────
                        if (product.MaturityDate <= businessDate)
                        {
                            _logger.LogWarning(
                                "Booking {Id} skipped — instrument {Name} matured on {Date}.",
                                booking.Id, product.SecurityName, product.MaturityDate);
                            booking.ValuationStatus = ValuationStatus.Skipped;
                            booking.ValuationDate = businessDate;
                            bookingsToUpdate.Add(booking);
                            return;
                        }

                        // ── FVOCI short defensive guard ───────────────────────────────
                        if (booking.Portfolio_Type_Category == Portfolio_Type_Category.FVOCI && booking.FaceValue < 0)
                        {
                            _logger.LogCritical(
                                "FVOCI short position detected on booking {Id} — skipped. Investigate data integrity. — RunId: {RunId}, Portfolio: {Portfolio}",
                                booking.Id, model.eocRunId, booking.Portfolio_Type_Category);
                            return;
                        }

                        // ── Market price lookup ───────────────────────────────────────
                        if (!instrumentsByName.TryGetValue(product.SecurityName, out var mtmInstrument))
                        {
                            // No price uploaded for this instrument for the business date → do NOT value it.
                            // This is a SKIP, not a failure: "no price today" is an expected, non-blocking
                            // state — only instruments with a fresh price for the day are valued.
                            _logger.LogInformation(
                                "No market price uploaded for {Name} on {Date} — booking {Id} skipped (not valued). RunId: {RunId}",
                                product.SecurityName, businessDate, booking.Id, model.eocRunId);
                            booking.ValuationStatus = ValuationStatus.Skipped;
                            booking.ValuationDate = businessDate;
                            bookingsToUpdate.Add(booking);
                            return;
                        }

                        var marketPrice = mtmInstrument.NewPrice!.Value;

                        // ── GL mapping lookup (in-memory, from the pre-loaded dictionary) ─
                        var subCategory = product.InterestBearingInstrumentType
                                          ?? PortfolioCategoryResolver.ParseSubCategory(product.InstrumentName);
                        PortfolioCategory portfolioCategory = null;
                        if (subCategory.HasValue)
                            glByKey.TryGetValue((booking.Portfolio_Type_Category, subCategory.Value), out portfolioCategory);

                        if (portfolioCategory == null)
                        {
                            _logger.LogWarning(
                                "GL mapping not found — BookingId: {Id}, Portfolio: {Portfolio}, SubCategory: {Sub}, RunId: {RunId}",
                                booking.Id, booking.Portfolio_Type_Category,
                                product.InterestBearingInstrumentType ?? PortfolioCategoryResolver.ParseSubCategory(product.InstrumentName), model.eocRunId);
                            booking.ValuationStatus = ValuationStatus.Failed_Validation;
                            booking.ValuationDate = businessDate;
                            bookingsToUpdate.Add(booking);
                            Interlocked.Increment(ref failedCount);
                            return;
                        }

                        // ── Fair value and movement calculation ───────────────────────
                        var previousFairValue = booking.FairValue;
                        var currentFairValue = booking.FaceValue * (marketPrice / 100m);
                        var isShortPosition = booking.FaceValue < 0;
                        var isFvoci = booking.Portfolio_Type_Category == Portfolio_Type_Category.FVOCI;

                        // movementToPost is the amount posted to the GL — always a DAILY DELTA.
                        decimal movementToPost;
                        if (isShortPosition)
                        {
                            // Short (FVPL): movement is the change in fair value (both negative values).
                            movementToPost = currentFairValue - previousFairValue;
                        }
                        else if (isFvoci)
                        {
                            // FVOCI: the OCI reserve must always equal the CUMULATIVE fair-value adjustment
                            // (FairValue − amortized carrying amount). FVOCI keeps BookValue at amortized cost
                            // (it is never reset to fair value, unlike FVPL), so currentFairValue − BookValue is
                            // the CUMULATIVE adjustment. Post only the DELTA vs what is already reserved — else
                            // the reserve (and the GL) re-post the full adjustment every single day.
                            var cumulativeAdjustment = currentFairValue - booking.BookValue;
                            movementToPost = cumulativeAdjustment - booking.OciReserve;
                        }
                        else
                        {
                            // FVPL long: BookValue IS reset to fair value below, so FairValue − BookValue is
                            // already the daily delta. For non-interest-bearing use the discount calculator delta.
                            movementToPost = booking.ProductType == ProductType.InterestBearing
                                ? currentFairValue - booking.BookValue
                                : DiscountsCalculator.CalculateMtmAdjustmentAmt_EOD(marketPrice, booking.Price, booking.Position);
                        }

                        // Skip negligible movements to avoid rounding noise
                        if (Math.Abs(movementToPost) < 0.01m)
                        {
                            _logger.LogInformation(
                                "Negligible movement ({Movement}) for booking {Id} — skipped. — RunId: {RunId}", movementToPost, booking.Id, model.eocRunId);
                            return;
                        }

                        // ── Post GL journal and update holding state ──────────────────
                        // Both operations sit inside the same try block so that if journal
                        // posting succeeds but the state update below throws, ValuationStatus.Failed
                        // is written and the holding is never left as Pending with a posted GL entry.
                        var journalResult = await PostValuationJournal(
                            portfolioCategory, product, booking,
                            movementToPost, isShortPosition, model, runToken.access);

                        booking.FairValue = currentFairValue;
                        booking.ValuationDate = businessDate;
                        booking.ValuationStatus = ValuationStatus.Valued;
                        booking.Price = marketPrice;
                        // WeightedAverage is the cost-basis weighted average price (BookValue/FaceValue
                        // × 100, set by Trade Settlement) — it is not the market price. Valuation must
                        // not overwrite it; doing so was clobbering the cost basis other flows rely on.

                        if (isFvoci)
                        {
                            // OCI reserve carries the CUMULATIVE fair-value adjustment; only the DELTA was
                            // posted to the GL. BookValue stays at amortized cost — FVOCI tracks fair value
                            // separately via OCI (spec §9). += delta lands OciReserve on currentFairValue − BookValue.
                            booking.OciReserve += movementToPost;
                            booking.Mtm_Adjustment_Amount = booking.OciReserve;   // cumulative → market value = BookValue + this
                            booking.UnrealisedGainLoss = booking.OciReserve;      // §7.1 unrealised G/L balance
                        }
                        else
                        {
                            booking.Mtm_Adjustment_Amount = movementToPost;
                            booking.UnrealisedGainLoss = movementToPost;
                            if (booking.Portfolio_Type_Category == Portfolio_Type_Category.FVPL)
                                booking.BookValue = currentFairValue;             // FVPL: fair value becomes carrying value
                        }

                        bookingsToUpdate.Add(booking);

                        valuationEntries.Add(new SecurityValuationEodEntry
                        {
                            SecurityBookingId = booking.Id,
                            ProductId = booking.ProductId,
                            RunId = model.eocRunId,
                            BusinessDate = businessDate,
                            InstrumentName = product.InstrumentName,
                            SecurityName = product.SecurityName,
                            PortfolioCategory = booking.Portfolio_Type_Category,
                            FaceValue = booking.FaceValue,
                            MarketPrice = marketPrice,
                            PreviousFairValue = previousFairValue,
                            CurrentFairValue = currentFairValue,
                            MovementAmount = movementToPost,
                            BookValue = booking.BookValue,
                            IsShortPosition = isShortPosition,
                            JournalPayload = journalResult.Payload,
                            JournalResponse = journalResult.Response,
                            JournalTransactionId = journalResult.TransactionId,
                            IsJournalPosted = journalResult.IsSuccess,
                            JournalPostingError = journalResult.Error,
                            ValuationStatus = ValuationStatus.Valued,
                            IsSuccessful = true,
                            Status = Status.Completed,
                            EocRequestModel = JsonSerializer.Serialize(model)
                        });

                        Interlocked.Increment(ref successCount);

                        _logger.LogInformation(
                            "Valued — BookingId: {Id}, Instrument: {Name}, Portfolio: {Portfolio}, " +
                            "FaceValue: {FV}, FairValue: {FairValue}, Movement: {Movement}, RunId: {RunId}",
                            booking.Id, product.SecurityName, booking.Portfolio_Type_Category,
                            booking.FaceValue, currentFairValue, movementToPost, model.eocRunId);
                    }
                    catch (Exception ex)
                    {
                        // Execution failure: the holding passed all checks but something went wrong
                        // during journal posting or state update. ValuationStatus.Failed is the correct
                        // status here — distinct from Failed_Missing_Price (no approved price) and
                        // Failed_Validation (eligibility check). Enables retry logic and audit queries
                        // to filter by the actual failure category.
                        var failedInstrument = products.TryGetValue(booking.ProductId, out var failedProduct)
                            ? failedProduct.SecurityName
                            : "unknown";

                        _logger.LogError(ex,
                            "Execution failure valuing booking {Id}, Instrument: {Instrument}, Portfolio: {Portfolio} — RunId: {RunId}",
                            booking.Id, failedInstrument, booking.Portfolio_Type_Category, model.eocRunId);

                        booking.ValuationStatus = ValuationStatus.Failed;
                        booking.ValuationDate = businessDate;

                        if (!bookingsToUpdate.Contains(booking))
                            bookingsToUpdate.Add(booking);

                        valuationEntries.Add(new SecurityValuationEodEntry
                        {
                            SecurityBookingId = booking.Id,
                            ProductId = booking.ProductId,
                            RunId = model.eocRunId,
                            BusinessDate = businessDate,
                            InstrumentName = failedInstrument,
                            SecurityName = failedInstrument,
                            PortfolioCategory = booking.Portfolio_Type_Category,
                            FaceValue = booking.FaceValue,
                            PreviousFairValue = booking.FairValue,
                            CurrentFairValue = booking.FairValue,
                            IsJournalPosted = false,
                            JournalPostingError = ex.Message,
                            ValuationStatus = ValuationStatus.Failed,
                            IsSuccessful = false,
                            FailureReason = ex.Message,
                            Status = Status.Failed,
                            EocRequestModel = JsonSerializer.Serialize(model)
                        });

                        Interlocked.Increment(ref failedCount);
                    }
                });

            // ── Persist booking updates ───────────────────────────────────────────
            if (!bookingsToUpdate.IsEmpty)
            {
                await _bookingRepo.UpdateRangeAsync(bookingsToUpdate.ToList());
                _logger.LogInformation(
                    "Persisted {Count} booking updates — RunId: {RunId}", bookingsToUpdate.Count, model.eocRunId);
            }

            // Prices are NOT retired after use — a price CARRIES FORWARD and is reused on every
            // subsequent run/day until a newer price (later RevaluationDate) is uploaded for the same
            // instrument. Retiring them (IsActive=false after one use) defeated the "reuse most recent
            // price" policy: an instrument with no fresh price for the day would have no active price and
            // fail Failed_Missing_Price, forcing a re-upload every day and blocking Snapshot & Freeze.
            // Newest-wins is handled at read time (instrumentsByName picks the latest RevaluationDate);
            // a genuinely superseded price is simply never selected, so no explicit retirement is needed.

            // ── Persist valuation audit entries ────────────────────────────────────
            if (!valuationEntries.IsEmpty)
            {
                await _valuationEntryRepo.AddManyAsync(valuationEntries.ToList());
                _logger.LogInformation(
                    "Persisted {Count} valuation audit entries — RunId: {RunId}", valuationEntries.Count, model.eocRunId);
            }

            // ── Sub-portfolio roll-up ─────────────────────────────────────────────
            var valuedBookings = bookingsToUpdate
                .Where(b => b.ValuationStatus == ValuationStatus.Valued)
                .ToList();

            if (valuedBookings.Any())
                await RollUpSubPortfolioValuation(valuedBookings, model.eocRunId);

            _logger.LogInformation(
                "MTM adjustments completed — Success: {Success}, Failed: {Failed}, RunId: {RunId}",
                successCount, failedCount, model.eocRunId);
        }

        private async Task<ValuationJournalResult> PostValuationJournal(
            PortfolioCategory portfolioCategory,
            Product product,
            SecurityBooking booking,
            decimal movementToPost,
            bool isShortPosition,
            EocRequestModel model,
            string accessToken)
        {
            var absAmount = Math.Abs(movementToPost);

            var journal = new JournalPostModel
            {
                requestId = Guid.NewGuid().ToString(),
                currencyCode = booking.Currency ?? "NGN",
                reconciliationRemarks =
                    $"EOD Valuation — {product.InstrumentName} — {booking.Portfolio_Type_Category}",
                transactionCategory = TransactionCategory.SI,
                // Old values retained for reference:
                // transactionSubSource = TransactionSubSource.WithinBankTransfer,
                // valueDate = DateOnly.FromDateTime(DateTime.Now),
                // ChannelId = "EOC_001"
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                valueDate = DateOnly.Parse(model.coreBankingDate),
                ChannelId = "MTM_001"
            };

            if (isShortPosition)
            {
                // FVPL short — spec §8.2
                // Loss (liability grew more negative): Dr P&L, Cr Trading Securities Liability
                // Gain (liability shrank):             Dr Trading Securities Liability, Cr P&L
                if (movementToPost < 0)
                {
                    journal.AddDebitEntry(new Debitentry
                    {
                        debitAccountNumber = portfolioCategory.PorLAccount,
                        debitAmount = absAmount,
                        debitNarration = $"Unrealised Loss — Short {product.InstrumentName}"
                    });
                    journal.AddCreditEntry(new Creditentry
                    {
                        creditAccountNumber = portfolioCategory.TradingSecuritiesLiabilityAccount,
                        creditAmount = absAmount,
                        creditNarration = $"Trading Securities Liability — Short {product.InstrumentName}"
                    });
                }
                else
                {
                    journal.AddDebitEntry(new Debitentry
                    {
                        debitAccountNumber = portfolioCategory.TradingSecuritiesLiabilityAccount,
                        debitAmount = absAmount,
                        debitNarration = $"Trading Securities Liability — Short {product.InstrumentName}"
                    });
                    journal.AddCreditEntry(new Creditentry
                    {
                        creditAccountNumber = portfolioCategory.PorLAccount,
                        creditAmount = absAmount,
                        creditNarration = $"Unrealised Gain — Short {product.InstrumentName}"
                    });
                }
            }
            else if (booking.Portfolio_Type_Category == Portfolio_Type_Category.FVOCI)
            {
                // FVOCI long — spec §8.3
                // Gain: Dr Mtm_Adjustment_Account, Cr ReserveAccount (OCI)
                // Loss: Dr ReserveAccount (OCI),   Cr Mtm_Adjustment_Account
                if (movementToPost > 0)
                {
                    journal.AddDebitEntry(new Debitentry
                    {
                        debitAccountNumber = portfolioCategory.Mtm_Adjustment_Account,
                        debitAmount = absAmount,
                        debitNarration = $"Fair Value Adjustment — Gain {product.InstrumentName}"
                    });
                    journal.AddCreditEntry(new Creditentry
                    {
                        creditAccountNumber = portfolioCategory.ReserveAccount,
                        creditAmount = absAmount,
                        creditNarration = $"OCI Reserve — Gain {product.InstrumentName}"
                    });
                }
                else
                {
                    journal.AddDebitEntry(new Debitentry
                    {
                        debitAccountNumber = portfolioCategory.ReserveAccount,
                        debitAmount = absAmount,
                        debitNarration = $"OCI Reserve — Loss {product.InstrumentName}"
                    });
                    journal.AddCreditEntry(new Creditentry
                    {
                        creditAccountNumber = portfolioCategory.Mtm_Adjustment_Account,
                        creditAmount = absAmount,
                        creditNarration = $"Fair Value Adjustment — Loss {product.InstrumentName}"
                    });
                }
            }
            else
            {
                // FVPL long — spec §8.1
                // Gain: Dr Mtm_Adjustment_Account, Cr PorLAccount
                // Loss: Dr PorLAccount,            Cr Mtm_Adjustment_Account
                if (movementToPost > 0)
                {
                    journal.AddDebitEntry(new Debitentry
                    {
                        debitAccountNumber = portfolioCategory.Mtm_Adjustment_Account,
                        debitAmount = absAmount,
                        debitNarration = $"Fair Value Adjustment — Gain {product.InstrumentName}"
                    });
                    journal.AddCreditEntry(new Creditentry
                    {
                        creditAccountNumber = portfolioCategory.PorLAccount,
                        creditAmount = absAmount,
                        creditNarration = $"Fair Value Gain (P&L) — {product.InstrumentName}"
                    });
                }
                else
                {
                    journal.AddDebitEntry(new Debitentry
                    {
                        debitAccountNumber = portfolioCategory.PorLAccount,
                        debitAmount = absAmount,
                        debitNarration = $"Fair Value Loss (P&L) — {product.InstrumentName}"
                    });
                    journal.AddCreditEntry(new Creditentry
                    {
                        creditAccountNumber = portfolioCategory.Mtm_Adjustment_Account,
                        creditAmount = absAmount,
                        creditNarration = $"Fair Value Adjustment — Loss {product.InstrumentName}"
                    });
                }
            }

            // DR = CR balance check
            var totalDebits = journal.debitEntries.Sum(d => d.debitAmount);
            var totalCredits = journal.creditEntries.Sum(c => c.creditAmount);
            if (Math.Abs(totalDebits - totalCredits) > 0.000001m)
                throw new ValidationException(
                    $"Journal imbalance for booking {booking.Id}. DR={totalDebits}, CR={totalCredits}");

            var eodUser = Environment.GetEnvironmentVariable(EnvNames.EodUser);
            journal.approvedBy = eodUser;
            journal.postedBy = eodUser;
            journal.InitiatedBy = eodUser;
            journal.InitiatedByBranchCode = model.ResolveJournalBranchCode();
            journal.PostedByBranchCode = journal.InitiatedByBranchCode;
            journal.ApprovedByBranchCode = model.ResolveJournalBranchCode();

            // Auth token is acquired once per run by the caller (ProcessMtmAdjustments) and passed in,
            // instead of logging in per holding — see the "3a" note there.
            var postResult = await _journalPostService.PostJournal(journal, null, accessToken);

            _logger.LogInformation(
                "Journal posted — Instrument: {Name}, Portfolio: {Portfolio}, Movement: {Movement}, " +
                "JournalId: {JournalId}, RunId: {RunId}",
                product.InstrumentName, booking.Portfolio_Type_Category,
                movementToPost, postResult.value?.transactionId, model.eocRunId);

            return new ValuationJournalResult
            {
                TransactionId = postResult.value?.transactionId,
                Payload = JsonSerializer.Serialize(journal),
                Response = JsonSerializer.Serialize(postResult),
                IsSuccess = postResult.IsSuccess,
                Error = postResult.IsSuccess ? null : postResult.ErrorMessage
            };
        }

        private async Task RollUpSubPortfolioValuation(List<SecurityBooking> valuedBookings, Guid runId)
        {
            var subPortfolioIds = valuedBookings
                .Where(b => b.SubPortfolioId.HasValue)
                .Select(b => b.SubPortfolioId!.Value)
                .Distinct();

            foreach (var subPortfolioId in subPortfolioIds)
            {
                try
                {
                    var subPortfolio = await _subPortfolioRepo.GetByIdAsync(subPortfolioId);
                    if (subPortfolio == null) continue;

                    var allBookings = (await _bookingRepo.GetAsync(b =>
                        b.SubPortfolioId == subPortfolioId && !b.Deleted)).ToList();

                    subPortfolio.TotalFaceValue = allBookings.Sum(b => b.FaceValue);
                    subPortfolio.TotalBookValue = allBookings.Sum(b => b.BookValue);
                    subPortfolio.TotalFairValue = allBookings.Sum(b => b.FairValue);
                    subPortfolio.TotalUnrealisedGainLoss = allBookings.Sum(b => b.UnrealisedGainLoss);
                    subPortfolio.LastAggregatedAt = DateTime.UtcNow;

                    await _subPortfolioRepo.UpdateAsync(subPortfolio);

                    _logger.LogInformation(
                        "SubPortfolio {Id} rolled up — FairValue: {FV}, UnrealisedGainLoss: {GL}, RunId: {RunId}",
                        subPortfolioId, subPortfolio.TotalFairValue, subPortfolio.TotalUnrealisedGainLoss, runId);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Roll-up failed for SubPortfolio {Id} — RunId: {RunId}", subPortfolioId, runId);
                }
            }
        }
    }
}


/*using Microsoft.Extensions.Configuration;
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
using Securities.Functions.Features.Discounts;
using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Runtime.InteropServices.Marshalling;
using System.Text.Json;
using System.Threading;

namespace Securities_Revaluation_Job.Services
{
    public class MarkToMarketProcessor : IMarkToMarketProcessor
    {
        private readonly ILogger<MarkToMarketProcessor> _logger;
        private readonly IGenericRepository<MarkToMarketInstrument> _mtmInstrumentRepo;
        private readonly IGenericRepository<SecurityBooking> _bookingRepo;
        private readonly IGenericRepository<Product> _productRepo;
        private readonly IGenericRepository<PortfolioCategory> _portfolioCategoryRepo;
        private readonly IGenericRepository<SubPortfolio> _subPortfolioRepo;
        private readonly IGenericRepository<SecurityValuationEodEntry> _valuationEntryRepo;
        private readonly IGenericRepository<CouponAccrualAndAmortizationEod> _interestEngineEodRepo;
        private readonly IJournalPostService _journalPostService;
        private readonly IEocLogService _eocLogService;
        private readonly ILoginService _loginService;
        private readonly IConfiguration _configuration;
        private readonly IEodStageService _eodStage;
        // Max seconds to wait for the system-user auth token before failing the run fast.
        private const int AuthTimeoutSeconds = 45;
        // Concurrent CAMS journal posts during valuation. The dominant cost is the per-holding journal
        // HTTP call; posting them in bounded parallel (instead of serially) is what keeps 500+ holdings
        // under the target. Bounded so CAMS/auth aren't flooded — tune per CAMS throughput.
        private const int MtmMaxParallelism = 4;

        public MarkToMarketProcessor(
            ILogger<MarkToMarketProcessor> logger,
            IGenericRepository<MarkToMarketInstrument> mtmInstrumentRepo,
            IGenericRepository<SecurityBooking> bookingRepo,
            IGenericRepository<Product> productRepo,
            IGenericRepository<PortfolioCategory> portfolioCategoryRepo,
            IGenericRepository<SubPortfolio> subPortfolioRepo,
            IGenericRepository<SecurityValuationEodEntry> valuationEntryRepo,
            IGenericRepository<CouponAccrualAndAmortizationEod> interestEngineEodRepo,
            IJournalPostService journalPostService,
            IEocLogService eocLogService,
            ILoginService loginService,
            IConfiguration configuration,
            IEodStageService eodStage)
        {
            _logger = logger;
            _mtmInstrumentRepo = mtmInstrumentRepo;
            _bookingRepo = bookingRepo;
            _productRepo = productRepo;
            _portfolioCategoryRepo = portfolioCategoryRepo;
            _subPortfolioRepo = subPortfolioRepo;
            _valuationEntryRepo = valuationEntryRepo;
            _interestEngineEodRepo = interestEngineEodRepo;
            _journalPostService = journalPostService;
            _eocLogService = eocLogService;
            _loginService = loginService;
            _configuration = configuration;
            _eodStage = eodStage;
        }

        public async Task ProcessAsync(EocRequestModel model)
        {
            var businessDate = DateOnly.TryParse(model.coreBankingDate, out var parsedDate)
               ? parsedDate
               : DateOnly.FromDateTime(DateTime.Now);

            _logger.LogInformation(
                "Mark-to-Market Processing started - RunId: {RunId}, Date: {Date}, ForceRerun: {ForceRerun}, RequestPayload: {Payload}",
                model.eocRunId, businessDate, model.ForceRerun, LogObjectFactory.SafeSerialize(model));

            await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
            {
                RequestModel = model,
                ActivityStatus = "Initiated",
                LogMessage = $"Mark-to-Market EOC process has started for date {businessDate}",
                LogLevel = LogLevel.Information.ToString(),
                AuditLogToken = "Null",
                ImpactedDatabaseTables = new List<string> { "SecurityBookings", "MarkToMarketInstruments", "SubPortfolios" },
                HasActivityRunEnded = false,
                TotalSuccessful = 0,
                TotalFailed = 0,
                IsSuccess = true,
                LogObjects = new List<LogObject> { LogObjectFactory.RequestPayload(model) }
            });

            // ── Record stage start and gate on the previous stage (Interest Engine) ──
            await _eodStage.BeginStageAsync(EodStage.Valuation, model, businessDate);
            var dependency = await _eodStage.CheckDependenciesAsync(EodStage.Valuation, businessDate);
            if (!dependency.CanRun)
            {
                _logger.LogWarning(
                    "Valuation blocked — {Message}, RunId: {RunId}", dependency.Message, model.eocRunId);
                await _eodStage.CompleteStageAsync(EodStage.Valuation, model, businessDate,
                    EodStageOutcome.Blocked(dependency.Message));
                await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                {
                    RequestModel = model,
                    ActivityStatus = "Blocked",
                    LogMessage = $"Valuation cannot run for {businessDate} — {dependency.Message}",
                    LogLevel = LogLevel.Warning.ToString(),
                    AuditLogToken = "Null",
                    ImpactedDatabaseTables = new List<string> { "SecurityBookings" },
                    HasActivityRunEnded = true,
                    TotalSuccessful = 0,
                    TotalFailed = 0,
                    IsSuccess = false,
                    Errors = dependency.Message,
                    LogObjects = new List<LogObject>()
                });
                return;
            }

            try
            {
                await ProcessMtmAdjustments(model);

                // ALL tallies are PER-BOOKING (from ValuationStatus) — retry-stable. Counting valued/
                // failed from valuation ENTRIES was wrong: a re-run re-processes every non-Valued booking
                // and APPENDS new entries, so entry-based counts inflate on each retry (why a retry read
                // "12 failed" when only 6 bookings actually failed). statusBookings = every booking MTM
                // touched this date; each carries a terminal ValuationStatus, so this is the truth.
                var statusBookings = await _bookingRepo.GetAsync(b => !b.Deleted && b.ValuationDate == businessDate);
                var valued = statusBookings.Count(b => b.ValuationStatus == ValuationStatus.Valued);
                var failedValuations = statusBookings.Count(b => b.ValuationStatus == ValuationStatus.Failed);
                var missingPrice = statusBookings.Count(b => b.ValuationStatus == ValuationStatus.Failed_Missing_Price);
                var failedValidation = statusBookings.Count(b => b.ValuationStatus == ValuationStatus.Failed_Validation);
                var skipped = statusBookings.Count(b => b.ValuationStatus == ValuationStatus.Skipped);
                var touched = valued + failedValuations + missingPrice + failedValidation + skipped;
                var missingInstruments = statusBookings
                    .Where(b => b.ValuationStatus == ValuationStatus.Failed_Missing_Price)
                    .Select(b => b.SecurityName).Distinct().Count();

                var details =
                    $"Valuation touched {touched} holding(s): {valued} valued, {failedValuations} failed."
                    + (missingPrice > 0 ? $" {missingPrice} missing market price ({missingInstruments} instrument(s))." : "")
                    + (failedValidation > 0 ? $" {failedValidation} failed validation." : "")
                    + (skipped > 0 ? $" {skipped} skipped." : "");

                // Per-booking failure detail so the activity log spells out WHY holdings failed (was an
                // empty Log Object). Hard failures listed individually; missing-price is rolled up per
                // INSTRUMENT — the actionable unit, since one uploaded price clears all its holdings.
                var failureLogObjects = statusBookings
                    .Where(b => b.ValuationStatus is ValuationStatus.Failed or ValuationStatus.Failed_Validation)
                    .Select(b => new LogObject
                    {
                        bookingId = b.Id.ToString(),
                        securityCode = b.SecurityCode,
                        instrumentName = b.SecurityName,
                        recordStatus = b.ValuationStatus.ToString(),
                        processingStep = "Mark-to-Market Valuation",
                        reasonForFailure = b.ValuationStatus == ValuationStatus.Failed_Validation
                            ? "Validation failed — GL mapping / sub-category unresolved, or invalid FVOCI short."
                            : "Valuation or journal-posting error (see the app log for the exception)."
                    })
                    .ToList();
                failureLogObjects.AddRange(statusBookings
                    .Where(b => b.ValuationStatus == ValuationStatus.Failed_Missing_Price)
                    .GroupBy(b => b.SecurityName ?? "(no SecurityName)")
                    .Select(g => new LogObject
                    {
                        instrumentName = g.Key,
                        securityCode = g.First().SecurityCode,
                        recordStatus = "Failed_Missing_Price",
                        processingStep = "Mark-to-Market Valuation",
                        reasonForFailure =
                            $"No active market price for '{g.Key}' — {g.Count()} holding(s) affected. Check " +
                            "MarkToMarketInstruments: exact InstrumentName match to the booking SecurityName, " +
                            "IsActive=true, NewPrice>0, RevaluationDate<=business date."
                    }));
                var boundedFailureLogs = failureLogObjects.Take(500).ToList();

                await _eodStage.CompleteStageAsync(EodStage.Valuation, model, businessDate, new EodStageOutcome
                {
                    Eligible = touched,
                    Processed = valued,
                    Failed = failedValuations + missingPrice + failedValidation,
                    Skipped = skipped,
                    Details = details
                });

                _logger.LogInformation(
                    "Mark-to-Market Processing completed - RunId: {RunId}, Date: {Date}. {Details}",
                    model.eocRunId, model.coreBankingDate, details);

                var hasIssues = failedValuations + missingPrice + failedValidation > 0;
                await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                {
                    RequestModel = model,
                    ActivityStatus = hasIssues ? "CompletedWithErrors" : "Successful",
                    LogMessage = $"Mark-to-Market Processing completed for {model.coreBankingDate}. {details}"
                        + (missingPrice > 0 ? " Upload market prices for the affected instruments and re-run Valuation before Snapshot & Freeze." : ""),
                    LogLevel = (hasIssues ? LogLevel.Warning : LogLevel.Information).ToString(),
                    AuditLogToken = "Null",
                    ImpactedDatabaseTables = new List<string> { "SecurityBookings", "MarkToMarketInstruments", "SubPortfolios" },
                    HasActivityRunEnded = true,
                    TotalSuccessful = valued,
                    TotalFailed = failedValuations + missingPrice + failedValidation,
                    IsSuccess = !hasIssues,
                    Errors = missingPrice > 0
                        ? $"{missingPrice} FVPL/FVOCI position(s) across {missingInstruments} instrument(s) missing a market price for {businessDate}."
                        : (failedValuations + failedValidation > 0 ? $"{failedValuations + failedValidation} holding(s) failed valuation for {businessDate}." : null),
                    LogObjects = boundedFailureLogs
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Mark-to-Market Processing failed - RunId: {RunId}, Date: {Date}",
                    model.eocRunId, model.coreBankingDate);

                await _eodStage.CompleteStageAsync(EodStage.Valuation, model, businessDate,
                    EodStageOutcome.Failure(ex.Message));

                await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                {
                    RequestModel = model,
                    ActivityStatus = "Failed",
                    LogMessage = $"Mark-to-Market Processing failed: {ex.Message}",
                    LogLevel = LogLevel.Error.ToString(),
                    AuditLogToken = "Null",
                    ImpactedDatabaseTables = new List<string> { "SecurityBookings", "MarkToMarketInstruments" },
                    HasActivityRunEnded = true,
                    TotalSuccessful = 0,
                    TotalFailed = 1,
                    IsSuccess = false,
                    LogObjects = new List<LogObject>()
                });
            }
        }

        private async Task ProcessMtmAdjustments(EocRequestModel model)
        {
            var businessDate = DateOnly.Parse(model.coreBankingDate);
            // Price-staleness WINDOW disabled by request: if no new price exists for the business date,
            // the current (most recent) price on record for the instrument is reused, with NO age limit.
            // A holding is only "missing price" if the instrument has NEVER been priced.
            // var toleranceDays = _configuration.GetValue<int>("Valuation:PriceStalenessToleranceDays");
            // var oldestAllowedPriceDate = businessDate.AddDays(-toleranceDays);

            _logger.LogInformation(
                "Starting MTM adjustments - RunId: {RunId}, BusinessDate: {Date}, PricePolicy: reuse most recent price (no staleness window)",
                model.eocRunId, businessDate);

            // ── 0. Verify the Interest Engine has run for this business date ────
            // Valuation must use BookValue after the Interest Engine's daily accrual/amortization
            // (PRD: "Runs after: EIR Recompute, Interest Engine"). At least one accrual record for
            // today is used as the completion signal, consistent with the same-style check the
            // Maturity Engine already uses for its own Valuation/OCI upstream dependencies.
            var interestEngineRanToday = await _interestEngineEodRepo.GetBy(x => x.AccrualDate == businessDate);
            if (interestEngineRanToday == null)
            {
                _logger.LogWarning(
                    "Interest Engine has not completed for {Date} — Valuation aborted. RunId: {RunId}",
                    businessDate, model.eocRunId);
                await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                {
                    RequestModel = model,
                    ActivityStatus = "Failed",
                    LogMessage = $"Aborted: Interest Engine has not completed for {businessDate}",
                    LogLevel = LogLevel.Warning.ToString(),
                    AuditLogToken = "Null",
                    ImpactedDatabaseTables = new List<string> { "SecurityBookings" },
                    HasActivityRunEnded = true,
                    TotalSuccessful = 0,
                    TotalFailed = 0,
                    IsSuccess = false,
                    LogObjects = new List<LogObject>()
                });
                return;
            }

            // ── 1. Load approved MTM instruments for the business date ─────────
            var allInstruments = await _mtmInstrumentRepo.GetAsync(i =>
                i.IsActive &&
                // i.RevaluationDate >= oldestAllowedPriceDate &&   // staleness window removed — reuse the current price
                i.RevaluationDate <= businessDate &&
                i.NewPrice.HasValue &&
                i.NewPrice.Value > 0);

            var instrumentsByName = allInstruments
                .GroupBy(i => i.InstrumentName)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(i => i.RevaluationDate).First());

            // ── 2. Load eligible bookings (FVPL + FVOCI, FaceValue != 0) ─────────
            var valuableBookings = await _bookingRepo.GetAsync(b =>
                (b.Portfolio_Type_Category == Portfolio_Type_Category.FVPL ||
                 b.Portfolio_Type_Category == Portfolio_Type_Category.FVOCI) &&
                !b.Deleted &&
                b.FaceValue != 0);

            if (!valuableBookings.Any())
            {
                _logger.LogInformation("No eligible FVPL/FVOCI bookings found - RunId: {RunId}", model.eocRunId);
                return;
            }

            // ── 3. Load products once ─────────────────────────────────────────────
            var productIds = valuableBookings.Select(b => b.ProductId).Distinct().ToList();
            var products = (await _productRepo.GetAsync(p => productIds.Contains(p.Id)))
                .ToDictionary(p => p.Id, p => p);

            // ── 3a. Acquire the system-user auth token ONCE for the whole run ─────
            // Previously PostValuationJournal logged in per holding — one auth round-trip for
            // every valued booking (500+ on a full run). That hammered the auth service and
            // produced sporadic timeouts that failed otherwise-valid holdings (the transient
            // "Valuation or journal-posting error" holdings that cleared on retry). Fetch once
            // here — matching the Interest Engine / OCI pattern — with a bounded wait so an
            // unreachable auth service fails the whole run fast and cleanly (caught by the outer
            // handler and recorded as a single stage Failure) rather than per holding.
            var loginTask = _loginService.SystemUserLogin(model);
            if (await Task.WhenAny(loginTask, Task.Delay(TimeSpan.FromSeconds(AuthTimeoutSeconds))) != loginTask)
                throw new TimeoutException(
                    $"System-user login did not respond within {AuthTimeoutSeconds}s — the auth service " +
                    "(AUTH_SERVICE_API_URL) is unreachable or slow from this environment.");
            var runToken = await loginTask;

            // Pre-load all GL mappings ONCE — was a PortfolioCategoryResolver DB round-trip PER holding
            // (500+ queries). Resolved in-memory below by (portfolio category, sub-category).
            var glByKey = (await _portfolioCategoryRepo.GetAsync(c => !c.Deleted))
                .GroupBy(c => (c.Category, c.Sub_Category))
                .ToDictionary(g => g.Key, g => g.First());

            int successCount = 0;
            int failedCount = 0;
            var bookingsToUpdate = new ConcurrentBag<SecurityBooking>();
            var valuationEntries = new ConcurrentBag<SecurityValuationEodEntry>();

            // Value holdings in BOUNDED PARALLEL. The per-holding CAMS journal post is the dominant cost,
            // so posting them concurrently (rather than one-at-a-time) is what brings 500+ holdings under
            // the target. Safe because: bookings are AsNoTracking/detached (no shared EF change tracker —
            // each iteration mutates its OWN booking), GL mappings are pre-loaded (no DbContext touched
            // per holding), journal posting is stateless HTTP (IHttpClientFactory), the auth token is
            // shared read-only, and the output collections/counters are thread-safe.
            await Parallel.ForEachAsync(
                valuableBookings,
                new ParallelOptions { MaxDegreeOfParallelism = MtmMaxParallelism },
                async (booking, ct) =>
                {
                    try
                    {
                        // ── HTM defensive guard ───────────────────────────────────────
                        if (booking.Portfolio_Type_Category == Portfolio_Type_Category.Amortized_Cost)
                        {
                            _logger.LogWarning("HTM booking {Id} reached valuation loop — skipped by design. — RunId: {RunId}", booking.Id, model.eocRunId);
                            return;
                        }

                        // ── Idempotency ───────────────────────────────────────────────
                        if (!model.ForceRerun &&
                            booking.ValuationDate == businessDate &&
                            booking.ValuationStatus == ValuationStatus.Valued)
                        {
                            _logger.LogInformation(
                                "Booking {Id} already valued for {Date} — skipping.", booking.Id, businessDate);
                            return;
                        }

                        // ── Product lookup ────────────────────────────────────────────
                        if (!products.TryGetValue(booking.ProductId, out var product))
                        {
                            _logger.LogWarning("Product not found for booking {Id} — RunId: {RunId}", booking.Id, model.eocRunId);
                            booking.ValuationStatus = ValuationStatus.Failed_Validation;
                            booking.ValuationDate = businessDate;
                            bookingsToUpdate.Add(booking);
                            Interlocked.Increment(ref failedCount);
                            return;
                        }

                        // ── Instrument active ─────────────────────────────────────────
                        if (product.State != ProductState.Active)
                        {
                            _logger.LogWarning("Booking {Id} skipped — instrument {Name} is inactive.", booking.Id, product.SecurityName);
                            booking.ValuationStatus = ValuationStatus.Skipped;
                            booking.ValuationDate = businessDate;
                            bookingsToUpdate.Add(booking);
                            return;
                        }

                        // ── Maturity exclusion ────────────────────────────────────────
                        if (product.MaturityDate <= businessDate)
                        {
                            _logger.LogWarning(
                                "Booking {Id} skipped — instrument {Name} matured on {Date}.",
                                booking.Id, product.SecurityName, product.MaturityDate);
                            booking.ValuationStatus = ValuationStatus.Skipped;
                            booking.ValuationDate = businessDate;
                            bookingsToUpdate.Add(booking);
                            return;
                        }

                        // ── FVOCI short defensive guard ───────────────────────────────
                        if (booking.Portfolio_Type_Category == Portfolio_Type_Category.FVOCI && booking.FaceValue < 0)
                        {
                            _logger.LogCritical(
                                "FVOCI short position detected on booking {Id} — skipped. Investigate data integrity. — RunId: {RunId}, Portfolio: {Portfolio}",
                                booking.Id, model.eocRunId, booking.Portfolio_Type_Category);
                            return;
                        }

                        // ── Market price lookup ───────────────────────────────────────
                        if (!instrumentsByName.TryGetValue(product.SecurityName, out var mtmInstrument))
                        {
                            _logger.LogWarning(
                                "No approved price for {Name} on {Date} — BookingId: {Id}, RunId: {RunId}",
                                product.SecurityName, businessDate, booking.Id, model.eocRunId);
                            booking.ValuationStatus = ValuationStatus.Failed_Missing_Price;
                            booking.ValuationDate = businessDate;
                            bookingsToUpdate.Add(booking);
                            Interlocked.Increment(ref failedCount);
                            return;
                        }

                        var marketPrice = mtmInstrument.NewPrice!.Value;

                        // ── GL mapping lookup (in-memory, from the pre-loaded dictionary) ─
                        var subCategory = product.InterestBearingInstrumentType
                                          ?? PortfolioCategoryResolver.ParseSubCategory(product.InstrumentName);
                        PortfolioCategory portfolioCategory = null;
                        if (subCategory.HasValue)
                            glByKey.TryGetValue((booking.Portfolio_Type_Category, subCategory.Value), out portfolioCategory);

                        if (portfolioCategory == null)
                        {
                            _logger.LogWarning(
                                "GL mapping not found — BookingId: {Id}, Portfolio: {Portfolio}, SubCategory: {Sub}, RunId: {RunId}",
                                booking.Id, booking.Portfolio_Type_Category,
                                product.InterestBearingInstrumentType ?? PortfolioCategoryResolver.ParseSubCategory(product.InstrumentName), model.eocRunId);
                            booking.ValuationStatus = ValuationStatus.Failed_Validation;
                            booking.ValuationDate = businessDate;
                            bookingsToUpdate.Add(booking);
                            Interlocked.Increment(ref failedCount);
                            return;
                        }

                        // ── Fair value and movement calculation ───────────────────────
                        var previousFairValue = booking.FairValue;
                        var currentFairValue = booking.FaceValue * (marketPrice / 100m);
                        var isShortPosition = booking.FaceValue < 0;

                        decimal movementToPost;
                        if (isShortPosition)
                            // Short: movement is change in fair value (both negative values)
                            movementToPost = currentFairValue - previousFairValue;
                        else
                        {
                            // Long: unrealised G/L = FairValue − CarryingAmount (BookValue after Interest Engine).
                            // Read booking.BookValue directly — it's what the Interest Engine maintains daily
                            // (ClosingBookValue = OpeningBookValue + DailyAmortization). Recomputing from
                            // FaceValue + Premium - Discount here would use stale Premium/Discount fields,
                            // since the Interest Engine only ever updates BookValue and Discount_Premium,
                            // never the separate Premium/Discount fields.
                            // For non-interest-bearing instruments use the discount calculator delta
                            movementToPost = booking.ProductType == ProductType.InterestBearing
                                ? currentFairValue - booking.BookValue
                                : DiscountsCalculator.CalculateMtmAdjustmentAmt_EOD(marketPrice, booking.Price, booking.Position);
                        }

                        // Skip negligible movements to avoid rounding noise
                        if (Math.Abs(movementToPost) < 0.01m)
                        {
                            _logger.LogInformation(
                                "Negligible movement ({Movement}) for booking {Id} — skipped. — RunId: {RunId}", movementToPost, booking.Id, model.eocRunId);
                            return;
                        }

                        // ── Post GL journal and update holding state ──────────────────
                        // Both operations sit inside the same try block so that if journal
                        // posting succeeds but the state update below throws, ValuationStatus.Failed
                        // is written and the holding is never left as Pending with a posted GL entry.
                        var journalResult = await PostValuationJournal(
                            portfolioCategory, product, booking,
                            movementToPost, isShortPosition, model, runToken.access);

                        booking.FairValue = currentFairValue;
                        booking.UnrealisedGainLoss = movementToPost;
                        booking.ValuationDate = businessDate;
                        booking.ValuationStatus = ValuationStatus.Valued;
                        booking.Mtm_Adjustment_Amount = movementToPost;
                        booking.Price = marketPrice;
                        // WeightedAverage is the cost-basis weighted average price (BookValue/FaceValue
                        // × 100, set by Trade Settlement) — it is not the market price. Valuation must
                        // not overwrite it; doing so was clobbering the cost basis other flows rely on.

                        if (booking.Portfolio_Type_Category == Portfolio_Type_Category.FVPL)
                            booking.BookValue = currentFairValue;

                        if (booking.Portfolio_Type_Category == Portfolio_Type_Category.FVOCI)
                            booking.OciReserve += movementToPost;

                        bookingsToUpdate.Add(booking);

                        valuationEntries.Add(new SecurityValuationEodEntry
                        {
                            SecurityBookingId = booking.Id,
                            ProductId = booking.ProductId,
                            RunId = model.eocRunId,
                            BusinessDate = businessDate,
                            InstrumentName = product.InstrumentName,
                            SecurityName = product.SecurityName,
                            PortfolioCategory = booking.Portfolio_Type_Category,
                            FaceValue = booking.FaceValue,
                            MarketPrice = marketPrice,
                            PreviousFairValue = previousFairValue,
                            CurrentFairValue = currentFairValue,
                            MovementAmount = movementToPost,
                            BookValue = booking.BookValue,
                            IsShortPosition = isShortPosition,
                            JournalPayload = journalResult.Payload,
                            JournalResponse = journalResult.Response,
                            JournalTransactionId = journalResult.TransactionId,
                            IsJournalPosted = journalResult.IsSuccess,
                            JournalPostingError = journalResult.Error,
                            ValuationStatus = ValuationStatus.Valued,
                            IsSuccessful = true,
                            Status = Status.Completed,
                            EocRequestModel = JsonSerializer.Serialize(model)
                        });

                        Interlocked.Increment(ref successCount);

                        _logger.LogInformation(
                            "Valued — BookingId: {Id}, Instrument: {Name}, Portfolio: {Portfolio}, " +
                            "FaceValue: {FV}, FairValue: {FairValue}, Movement: {Movement}, RunId: {RunId}",
                            booking.Id, product.SecurityName, booking.Portfolio_Type_Category,
                            booking.FaceValue, currentFairValue, movementToPost, model.eocRunId);
                    }
                    catch (Exception ex)
                    {
                        // Execution failure: the holding passed all checks but something went wrong
                        // during journal posting or state update. ValuationStatus.Failed is the correct
                        // status here — distinct from Failed_Missing_Price (no approved price) and
                        // Failed_Validation (eligibility check). Enables retry logic and audit queries
                        // to filter by the actual failure category.
                        var failedInstrument = products.TryGetValue(booking.ProductId, out var failedProduct)
                            ? failedProduct.SecurityName
                            : "unknown";

                        _logger.LogError(ex,
                            "Execution failure valuing booking {Id}, Instrument: {Instrument}, Portfolio: {Portfolio} — RunId: {RunId}",
                            booking.Id, failedInstrument, booking.Portfolio_Type_Category, model.eocRunId);

                        booking.ValuationStatus = ValuationStatus.Failed;
                        booking.ValuationDate = businessDate;

                        if (!bookingsToUpdate.Contains(booking))
                            bookingsToUpdate.Add(booking);

                        valuationEntries.Add(new SecurityValuationEodEntry
                        {
                            SecurityBookingId = booking.Id,
                            ProductId = booking.ProductId,
                            RunId = model.eocRunId,
                            BusinessDate = businessDate,
                            InstrumentName = failedInstrument,
                            SecurityName = failedInstrument,
                            PortfolioCategory = booking.Portfolio_Type_Category,
                            FaceValue = booking.FaceValue,
                            PreviousFairValue = booking.FairValue,
                            CurrentFairValue = booking.FairValue,
                            IsJournalPosted = false,
                            JournalPostingError = ex.Message,
                            ValuationStatus = ValuationStatus.Failed,
                            IsSuccessful = false,
                            FailureReason = ex.Message,
                            Status = Status.Failed,
                            EocRequestModel = JsonSerializer.Serialize(model)
                        });

                        Interlocked.Increment(ref failedCount);
                    }
                });

            // ── Persist booking updates ───────────────────────────────────────────
            if (!bookingsToUpdate.IsEmpty)
            {
                await _bookingRepo.UpdateRangeAsync(bookingsToUpdate.ToList());
                _logger.LogInformation(
                    "Persisted {Count} booking updates — RunId: {RunId}", bookingsToUpdate.Count, model.eocRunId);
            }

            // Prices are NOT retired after use — a price CARRIES FORWARD and is reused on every
            // subsequent run/day until a newer price (later RevaluationDate) is uploaded for the same
            // instrument. Retiring them (IsActive=false after one use) defeated the "reuse most recent
            // price" policy: an instrument with no fresh price for the day would have no active price and
            // fail Failed_Missing_Price, forcing a re-upload every day and blocking Snapshot & Freeze.
            // Newest-wins is handled at read time (instrumentsByName picks the latest RevaluationDate);
            // a genuinely superseded price is simply never selected, so no explicit retirement is needed.

            // ── Persist valuation audit entries ────────────────────────────────────
            if (!valuationEntries.IsEmpty)
            {
                await _valuationEntryRepo.AddManyAsync(valuationEntries.ToList());
                _logger.LogInformation(
                    "Persisted {Count} valuation audit entries — RunId: {RunId}", valuationEntries.Count, model.eocRunId);
            }

            // ── Sub-portfolio roll-up ─────────────────────────────────────────────
            var valuedBookings = bookingsToUpdate
                .Where(b => b.ValuationStatus == ValuationStatus.Valued)
                .ToList();

            if (valuedBookings.Any())
                await RollUpSubPortfolioValuation(valuedBookings, model.eocRunId);

            _logger.LogInformation(
                "MTM adjustments completed — Success: {Success}, Failed: {Failed}, RunId: {RunId}",
                successCount, failedCount, model.eocRunId);
        }

        private async Task<ValuationJournalResult> PostValuationJournal(
            PortfolioCategory portfolioCategory,
            Product product,
            SecurityBooking booking,
            decimal movementToPost,
            bool isShortPosition,
            EocRequestModel model,
            string accessToken)
        {
            var absAmount = Math.Abs(movementToPost);

            var journal = new JournalPostModel
            {
                requestId = Guid.NewGuid().ToString(),
                currencyCode = booking.Currency ?? "NGN",
                reconciliationRemarks =
                    $"EOD Valuation — {product.InstrumentName} — {booking.Portfolio_Type_Category}",
                transactionCategory = TransactionCategory.SI,
                // Old values retained for reference:
                // transactionSubSource = TransactionSubSource.WithinBankTransfer,
                // valueDate = DateOnly.FromDateTime(DateTime.Now),
                // ChannelId = "EOC_001"
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                valueDate = DateOnly.Parse(model.coreBankingDate),
                ChannelId = "MTM_001"
            };

            if (isShortPosition)
            {
                // FVPL short — spec §8.2
                // Loss (liability grew more negative): Dr P&L, Cr Trading Securities Liability
                // Gain (liability shrank):             Dr Trading Securities Liability, Cr P&L
                if (movementToPost < 0)
                {
                    journal.AddDebitEntry(new Debitentry
                    {
                        debitAccountNumber = portfolioCategory.PorLAccount,
                        debitAmount = absAmount,
                        debitNarration = $"Unrealised Loss — Short {product.InstrumentName}"
                    });
                    journal.AddCreditEntry(new Creditentry
                    {
                        creditAccountNumber = portfolioCategory.TradingSecuritiesLiabilityAccount,
                        creditAmount = absAmount,
                        creditNarration = $"Trading Securities Liability — Short {product.InstrumentName}"
                    });
                }
                else
                {
                    journal.AddDebitEntry(new Debitentry
                    {
                        debitAccountNumber = portfolioCategory.TradingSecuritiesLiabilityAccount,
                        debitAmount = absAmount,
                        debitNarration = $"Trading Securities Liability — Short {product.InstrumentName}"
                    });
                    journal.AddCreditEntry(new Creditentry
                    {
                        creditAccountNumber = portfolioCategory.PorLAccount,
                        creditAmount = absAmount,
                        creditNarration = $"Unrealised Gain — Short {product.InstrumentName}"
                    });
                }
            }
            else if (booking.Portfolio_Type_Category == Portfolio_Type_Category.FVOCI)
            {
                // FVOCI long — spec §8.3
                // Gain: Dr Mtm_Adjustment_Account, Cr ReserveAccount (OCI)
                // Loss: Dr ReserveAccount (OCI),   Cr Mtm_Adjustment_Account
                if (movementToPost > 0)
                {
                    journal.AddDebitEntry(new Debitentry
                    {
                        debitAccountNumber = portfolioCategory.Mtm_Adjustment_Account,
                        debitAmount = absAmount,
                        debitNarration = $"Fair Value Adjustment — Gain {product.InstrumentName}"
                    });
                    journal.AddCreditEntry(new Creditentry
                    {
                        creditAccountNumber = portfolioCategory.ReserveAccount,
                        creditAmount = absAmount,
                        creditNarration = $"OCI Reserve — Gain {product.InstrumentName}"
                    });
                }
                else
                {
                    journal.AddDebitEntry(new Debitentry
                    {
                        debitAccountNumber = portfolioCategory.ReserveAccount,
                        debitAmount = absAmount,
                        debitNarration = $"OCI Reserve — Loss {product.InstrumentName}"
                    });
                    journal.AddCreditEntry(new Creditentry
                    {
                        creditAccountNumber = portfolioCategory.Mtm_Adjustment_Account,
                        creditAmount = absAmount,
                        creditNarration = $"Fair Value Adjustment — Loss {product.InstrumentName}"
                    });
                }
            }
            else
            {
                // FVPL long — spec §8.1
                // Gain: Dr Mtm_Adjustment_Account, Cr PorLAccount
                // Loss: Dr PorLAccount,            Cr Mtm_Adjustment_Account
                if (movementToPost > 0)
                {
                    journal.AddDebitEntry(new Debitentry
                    {
                        debitAccountNumber = portfolioCategory.Mtm_Adjustment_Account,
                        debitAmount = absAmount,
                        debitNarration = $"Fair Value Adjustment — Gain {product.InstrumentName}"
                    });
                    journal.AddCreditEntry(new Creditentry
                    {
                        creditAccountNumber = portfolioCategory.PorLAccount,
                        creditAmount = absAmount,
                        creditNarration = $"Fair Value Gain (P&L) — {product.InstrumentName}"
                    });
                }
                else
                {
                    journal.AddDebitEntry(new Debitentry
                    {
                        debitAccountNumber = portfolioCategory.PorLAccount,
                        debitAmount = absAmount,
                        debitNarration = $"Fair Value Loss (P&L) — {product.InstrumentName}"
                    });
                    journal.AddCreditEntry(new Creditentry
                    {
                        creditAccountNumber = portfolioCategory.Mtm_Adjustment_Account,
                        creditAmount = absAmount,
                        creditNarration = $"Fair Value Adjustment — Loss {product.InstrumentName}"
                    });
                }
            }

            // DR = CR balance check
            var totalDebits = journal.debitEntries.Sum(d => d.debitAmount);
            var totalCredits = journal.creditEntries.Sum(c => c.creditAmount);
            if (Math.Abs(totalDebits - totalCredits) > 0.000001m)
                throw new ValidationException(
                    $"Journal imbalance for booking {booking.Id}. DR={totalDebits}, CR={totalCredits}");

            var eodUser = Environment.GetEnvironmentVariable(EnvNames.EodUser);
            journal.approvedBy = eodUser;
            journal.postedBy = eodUser;
            journal.InitiatedBy = eodUser;
            journal.InitiatedByBranchCode = model.ResolveJournalBranchCode();
            journal.PostedByBranchCode = journal.InitiatedByBranchCode;
            journal.ApprovedByBranchCode = model.ResolveJournalBranchCode();

            // Auth token is acquired once per run by the caller (ProcessMtmAdjustments) and passed in,
            // instead of logging in per holding — see the "3a" note there.
            var postResult = await _journalPostService.PostJournal(journal, null, accessToken);

            _logger.LogInformation(
                "Journal posted — Instrument: {Name}, Portfolio: {Portfolio}, Movement: {Movement}, " +
                "JournalId: {JournalId}, RunId: {RunId}",
                product.InstrumentName, booking.Portfolio_Type_Category,
                movementToPost, postResult.value?.transactionId, model.eocRunId);

            return new ValuationJournalResult
            {
                TransactionId = postResult.value?.transactionId,
                Payload = JsonSerializer.Serialize(journal),
                Response = JsonSerializer.Serialize(postResult),
                IsSuccess = postResult.IsSuccess,
                Error = postResult.IsSuccess ? null : postResult.ErrorMessage
            };
        }

        private async Task RollUpSubPortfolioValuation(List<SecurityBooking> valuedBookings, Guid runId)
        {
            var subPortfolioIds = valuedBookings
                .Where(b => b.SubPortfolioId.HasValue)
                .Select(b => b.SubPortfolioId!.Value)
                .Distinct();

            foreach (var subPortfolioId in subPortfolioIds)
            {
                try
                {
                    var subPortfolio = await _subPortfolioRepo.GetByIdAsync(subPortfolioId);
                    if (subPortfolio == null) continue;

                    var allBookings = (await _bookingRepo.GetAsync(b =>
                        b.SubPortfolioId == subPortfolioId && !b.Deleted)).ToList();

                    subPortfolio.TotalFaceValue = allBookings.Sum(b => b.FaceValue);
                    subPortfolio.TotalBookValue = allBookings.Sum(b => b.BookValue);
                    subPortfolio.TotalFairValue = allBookings.Sum(b => b.FairValue);
                    subPortfolio.TotalUnrealisedGainLoss = allBookings.Sum(b => b.UnrealisedGainLoss);
                    subPortfolio.LastAggregatedAt = DateTime.UtcNow;

                    await _subPortfolioRepo.UpdateAsync(subPortfolio);

                    _logger.LogInformation(
                        "SubPortfolio {Id} rolled up — FairValue: {FV}, UnrealisedGainLoss: {GL}, RunId: {RunId}",
                        subPortfolioId, subPortfolio.TotalFairValue, subPortfolio.TotalUnrealisedGainLoss, runId);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Roll-up failed for SubPortfolio {Id} — RunId: {RunId}", subPortfolioId, runId);
                }
            }
        }
    }
}
*/