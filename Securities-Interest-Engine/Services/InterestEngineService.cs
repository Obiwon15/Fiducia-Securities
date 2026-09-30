using Newtonsoft.Json;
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
using RetailCore_Securities_Management.Service.Util;
using Securities.Functions.Features.Bonds;
using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Threading;

namespace Securities_Interest_Engine.Services
{
    /// <summary>
    /// Interest Engine EOD — EIR Interest, Coupon Accrual, and Amortization.
    ///
    /// For each settled long interest-bearing holding not yet processed today:
    ///   1. DailyCouponAccrual  = FaceValue × (CouponRate / 100) × DayFraction
    ///   2. DailyEirInterest    = OpeningBookValue × PortfolioEIR × DayFraction
    ///   3. DailyAmortization   = DailyEirInterest − DailyCouponAccrual
    ///      • Negative → Premium amortization (book value falls toward face value)
    ///      • Positive → Discount accretion  (book value rises toward face value)
    ///
    /// Journal 1 — Coupon Accrual:
    ///   DR CouponReceivableAccount, CR InterestIncomeAccount
    ///
    /// Journal 2 — Amortization (only if |DailyAmortization| ≥ 0.01):
    ///   Premium: DR InterestIncomeAccount, CR PremiumAccount (fallback: Discount_PremiumAccount)
    ///   Discount: DR Discount_PremiumAccount, CR InterestIncomeAccount
    ///
    /// Booking updates (persisted in bulk at the end):
    ///   AccruedInterest  += DailyCouponAccrual
    ///   BookValue         = OpeningBV + DailyAmortization
    ///   Discount_Premium  = BookValue − FaceValue   (premium/discount still outstanding; POSITIVE for a
    ///                       premium, NEGATIVE for a discount — derived from BookValue, the single source
    ///                       of truth, so it unwinds toward zero and hits zero at maturity)
    ///
    /// Weekend / holiday catch-up (SEC-290):
    ///   The orchestrator runs EOD on business days only, but interest accrues for every calendar
    ///   day a holding is held. Each run therefore accrues one day at a time for every date after
    ///   the holding's last accrual up to and including the business date (a Monday run accrues
    ///   Sat, Sun and Mon), compounding EIR day by day. Gaps wider than MaxCatchUpDays are NOT
    ///   accrued — they are skipped and flagged for review (a stale holding, not a weekend).
    ///
    /// EOD record inserted per booking per calendar day into CouponAccrualAndAmortizationEods:
    ///   One row per accrued date with that day's amounts; the netted voucher payloads are stored
    ///   on the business-date row only. Idempotency: skip booking if a record already exists for
    ///   SecurityBookingId + business date; the latest earlier row is the "last accrual" marker.
    /// </summary>
    public class InterestEngineService : IInterestEngineService
    {
        private readonly ILogger<InterestEngineService> _logger;
        private readonly IGenericRepository<SecurityBooking> _bookingRepo;
        private readonly IGenericRepository<Product> _productRepo;
        private readonly IGenericRepository<PortfolioCategory> _portfolioCategoryRepo;
        private readonly IGenericRepository<CouponAccrualAndAmortizationEod> _eodRepo;
        private readonly IJournalPostService _journalPostService;
        private readonly IEocLogService _eocLogService;
        private readonly ILoginService _loginService;
        private readonly IEodStageService _eodStage;

        private const decimal BalanceTolerance = 0.000001m;
        private const decimal MinAmortizationThreshold = 0.01m;
        // A holding whose opening book value exceeds this is treated as corrupt data: it is NOT
        // amortised and NO journal is posted, so garbage (e.g. a booking seeded to ~₦1e17) cannot
        // contaminate the GL with a trillion-naira accrual. Mirrors the snapshot's plausibility guard.
        private const decimal MaxPlausibleBookValue = 100_000_000_000_000m; // ₦100 trillion
        // SEC-290 catch-up ceiling. A holding that has not accrued for longer than this is a data problem
        // (long outage, migrated position), not a skipped weekend: its back-interest must be reviewed before
        // it reaches the GL, so the engine skips-and-flags it instead of silently posting weeks of interest.
        // Override per environment with INTEREST_ENGINE_MAX_CATCHUP_DAYS (e.g. to backfill after an outage).
        private const int DefaultMaxCatchUpDays = 10;
        private static int MaxCatchUpDays =>
            int.TryParse(Environment.GetEnvironmentVariable(EnvNames.InterestEngineMaxCatchUpDays), out var days) && days > 0
                ? days
                : DefaultMaxCatchUpDays;
        // Max seconds to wait for the system-user auth token before failing the run fast.
        private const int AuthTimeoutSeconds = 45;
        // ISO date format for the date labels on ledger lines and on the serialized audit JSON.
        private const string IsoDateFormat = "yyyy-MM-dd";

        public InterestEngineService(
            ILogger<InterestEngineService> logger,
            IGenericRepository<SecurityBooking> bookingRepo,
            IGenericRepository<Product> productRepo,
            IGenericRepository<PortfolioCategory> portfolioCategoryRepo,
            IGenericRepository<CouponAccrualAndAmortizationEod> eodRepo,
            IJournalPostService journalPostService,
            IEocLogService eocLogService,
            ILoginService loginService,
            IEodStageService eodStage)
        {
            _logger = logger;
            _bookingRepo = bookingRepo;
            _productRepo = productRepo;
            _portfolioCategoryRepo = portfolioCategoryRepo;
            _eodRepo = eodRepo;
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
            // Stage tracking keys on the orchestrator's business date so the whole chain lines up,
            // even though accruals below are stamped with today's date.
            var businessDate = DateOnly.TryParse(model?.coreBankingDate, out var parsedDate)
                ? parsedDate
                : DateOnly.FromDateTime(DateTime.Now);

            var startedAt = DateTime.UtcNow;

            _logger.LogInformation(
                "Interest Engine started — RunId: {RunId}, Date: {Date}, RequestPayload: {Payload}",
                model.eocRunId, businessDate, LogObjectFactory.SafeSerialize(model));

            await PublishLog(model, "Initiated",
                $"Interest Engine started for date {businessDate} (RunId {model.eocRunId}).",
                hasEnded: false, success: 0, failed: 0, isSuccess: true,
                logObjects: new List<LogObject> { LogObjectFactory.RequestPayload(model) });

            try
            {
                // ── 0. Record stage start and gate on the previous stage (Settlement + EIR) ──
                await _eodStage.BeginStageAsync(EodStage.InterestEngine, model, businessDate);
                var dependency = await _eodStage.CheckDependenciesAsync(EodStage.InterestEngine, businessDate);
                if (!dependency.CanRun)
                {
                    _logger.LogWarning(
                        "Interest Engine blocked — {Message}, RunId: {RunId}", dependency.Message, model.eocRunId);
                    await _eodStage.CompleteStageAsync(EodStage.InterestEngine, model, businessDate,
                        EodStageOutcome.Blocked(dependency.Message));
                    await PublishLog(model, "Blocked",
                        $"Interest Engine cannot run for {businessDate} — {dependency.Message}",
                        hasEnded: true, success: 0, failed: 0, isSuccess: false);
                    return;
                }

                //var today = DateOnly.FromDateTime(DateTime.UtcNow);

                // ── 1. Load all eligible long interest-bearing settled holdings ─
                var allBookings = await _bookingRepo.GetAsync(b =>
                    b.FaceValue > 0 &&
                    b.ProductType == ProductType.InterestBearing &&
                    b.SettlementStatus == SettlementStatus.Settled &&
                    b.BookingTransactionType != BookingTransactionType.Sell &&
                    !b.Deleted);

                if (!allBookings.Any())
                {
                    await _eodStage.CompleteStageAsync(EodStage.InterestEngine, model, businessDate,
                        EodStageOutcome.NoRecord("No eligible interest-bearing holdings found."));
                    await PublishLog(model, "NoRecord",
                        "No eligible interest-bearing holdings found.",
                        hasEnded: true, success: 0, failed: 0, isSuccess: true);
                    return;
                }

                // ── 2. Idempotency: skip bookings already processed today ────────
                var allBookingIds = allBookings.Select(b => b.Id).ToList();
                var processedToday = await _eodRepo.GetAsync(r =>
                    r.AccrualDate == businessDate &&
                    allBookingIds.Contains(r.SecurityBookingId));
                var processedIds = processedToday.Select(r => r.SecurityBookingId).ToHashSet();

                var pending = allBookings.Where(b => !processedIds.Contains(b.Id)).ToList();

                if (!pending.Any())
                {
                    _logger.LogInformation(
                        "Interest Engine: all eligible holdings already processed for {Date} — RunId: {RunId}",
                        businessDate, model.eocRunId);
                    await _eodStage.CompleteStageAsync(EodStage.InterestEngine, model, businessDate,
                        EodStageOutcome.NoRecord($"All eligible holdings already processed for {businessDate}."));
                    await PublishLog(model, "NoRecord",
                        $"All eligible holdings already processed for {businessDate}.",
                        hasEnded: true, success: 0, failed: 0, isSuccess: true);
                    return;
                }

                // ── 3. Pre-load products ─────────────────────────────────────────
                var productIds = pending.Select(b => b.ProductId).Distinct().ToList();
                var products = (await _productRepo.GetAsync(p => productIds.Contains(p.Id)))
                    .ToDictionary(p => p.Id, p => p);

                // Preload GL mappings ONCE so the parallel loop below does no per-booking DB query — the
                // shared EF DbContext is not thread-safe. Keyed on (Category, Sub_Category), exactly as
                // PortfolioCategoryResolver.ResolveAsync matches.
                var glByKey = ((await _portfolioCategoryRepo.GetAsync(c => !c.Deleted)) ?? new List<PortfolioCategory>())
                    .GroupBy(c => (c.Category, c.Sub_Category))
                    .ToDictionary(g => g.Key, g => g.First());

                // ── 4. Get auth token once ───────────────────────────────────────
                // Breadcrumbs bracket the external auth call: if the log shows "requesting system-user
                // token" but never "token obtained", the engine is blocked on the auth service
                // (AUTH_SERVICE_API_URL). If it shows "token obtained" but no per-holding "processed"
                // lines follow, it is blocked on the first journal post (CAMS_POST_JOURNAL_API_URL).
                // Either external call uses the default 100s HttpClient timeout before it throws.
                _logger.LogInformation(
                    "Interest Engine: {Count} holding(s) to process for {Date}; requesting system-user token " +
                    "from the auth service — RunId: {RunId}", pending.Count, businessDate, model.eocRunId);

                // Bounded so a hung/unreachable auth service fails fast with a terminal "Failed"
                // instead of sitting in "Processing" on the 100s HttpClient default.
                var loginTask = _loginService.SystemUserLogin(model);
                if (await Task.WhenAny(loginTask, Task.Delay(TimeSpan.FromSeconds(AuthTimeoutSeconds))) != loginTask)
                    throw new TimeoutException(
                        $"System-user login did not respond within {AuthTimeoutSeconds}s — the auth service " +
                        "(AUTH_SERVICE_API_URL) is unreachable or slow from this environment.");
                var token = await loginTask;

                _logger.LogInformation(
                    "Interest Engine: system-user token obtained; beginning journal posting for {Count} holding(s) " +
                    "— RunId: {RunId}", pending.Count, model.eocRunId);
                var eodUser = Environment.GetEnvironmentVariable(EnvNames.EodUser) ?? "SYSTEM";

                // ── 5. PHASE 1 — compute every holding's accrual (pure arithmetic, no I/O) ────────
                // The slow part is journal posting, which Phase 2 CONSOLIDATES into a few vouchers instead
                // of ~2 HTTP posts per holding. Computing here is microseconds, so it runs inline — no
                // parallelism or shared-DbContext concerns. Skips, GL/config failures and below-threshold
                // zero-records are settled here exactly as before; postable holdings become AccrualPlans.
                int successCount = 0, failedCount = 0;
                var bookingsToUpdate = new List<SecurityBooking>();
                var eodRecordsToInsert = new List<CouponAccrualAndAmortizationEod>();
                var logObjects = new List<LogObject>();
                var plans = new List<AccrualPlan>();

                // SEC-290: interest accrues for every calendar day a holding is held, but the engine runs
                // per business date. When EOD is skipped over a weekend/holiday, the next run must catch up
                // the missed days. Pull each pending holding's most recent PRIOR accrual date so the
                // day-count below can span (businessDate − lastAccrualDate) instead of a flat single day.
                var pendingIds = pending.Select(b => b.Id).ToList();
                var lastAccrualByBooking = (await _eodRepo.GetAsync(r =>
                        pendingIds.Contains(r.SecurityBookingId) && r.AccrualDate < businessDate))
                    .GroupBy(r => r.SecurityBookingId)
                    .ToDictionary(g => g.Key, g => g.Max(r => r.AccrualDate));

                foreach (var booking in pending)
                {
                    try
                    {
                        if (!products.TryGetValue(booking.ProductId, out var product))
                        {
                            _logger.LogWarning(
                                "Interest Engine: product not found for BookingId: {BookingId} — skipped",
                                booking.Id);
                            logObjects.Add(BuildFailureLog(booking, null, "Product Lookup",
                                $"Product {booking.ProductId} not found for the booking."));
                            failedCount++;
                            continue;
                        }
                        booking.Currency = product.Currency;

                        // In-memory GL resolve (no DB) — mirrors PortfolioCategoryResolver.ResolveAsync.
                        var subCategory = product.InterestBearingInstrumentType
                            ?? PortfolioCategoryResolver.ParseSubCategory(product.InstrumentName);
                        PortfolioCategory? glMapping = null;
                        if (subCategory.HasValue)
                            glByKey.TryGetValue((booking.Portfolio_Type_Category, subCategory.Value), out glMapping);
                        if (glMapping == null)
                        {
                            var reason =
                                $"No PortfolioCategory GL mapping for Category '{booking.Portfolio_Type_Category}' " +
                                $"/ Instrument '{product.InstrumentName}'.";
                            _logger.LogWarning(
                                "Interest Engine: {Reason} BookingId: {BookingId} — skipped",
                                reason, booking.Id);
                            logObjects.Add(BuildFailureLog(booking, product, "GL Mapping Resolution", reason));
                            failedCount++;
                            continue;
                        }

                        // Coupon Receivable is the asset account being recognised — no fallback.
                        // Interest Income falls back to the P&L account when not explicitly configured,
                        // mirroring AccountEntry.Amortised.Accrual.cs, so the engine is not blocked by GL
                        // mappings that pre-date the InterestIncomeAccount column.
                        var interestIncomeAccount = ResolveInterestIncomeAccount(glMapping);
                        if (string.IsNullOrWhiteSpace(glMapping.CouponRecievableAccount) ||
                            string.IsNullOrWhiteSpace(interestIncomeAccount))
                        {
                            var reason = string.IsNullOrWhiteSpace(glMapping.CouponRecievableAccount)
                                ? "CouponReceivableAccount not configured on the GL mapping."
                                : "Neither InterestIncomeAccount nor PorLAccount is configured on the GL mapping.";
                            _logger.LogWarning(
                                "Interest Engine: {Reason} BookingId: {BookingId} — skipped",
                                reason, booking.Id);
                            logObjects.Add(BuildFailureLog(booking, product, "GL Account Configuration", reason));
                            failedCount++;
                            continue;
                        }

                        // ── Compute daily amounts ────────────────────────────────
                        // SEC-290: interest accrues for every calendar day a holding is held, but EOD runs
                        // once per business date and the orchestrator skips weekends/holidays. So accrue one
                        // day at a time for every date after the holding's last accrual up to and including
                        // the business date: a Monday run after a skipped weekend accrues Sat, Sun and Mon;
                        // a plain weekday accrues one day; a holding's first-ever accrual (no prior record)
                        // is a single day — the original behaviour. Each day's opening book value is the
                        // previous day's closing value, so EIR interest compounds exactly as it would have
                        // had EOD run every day, and the day fraction is taken per date (leap-year safe).
                        DateOnly? priorAccrualDate = lastAccrualByBooking.TryGetValue(booking.Id, out var prior)
                            ? prior
                            : (DateOnly?)null;
                        var daysOutstanding = OutstandingAccrualDays(priorAccrualDate, businessDate);

                        // Gap guard — see MaxCatchUpDays. Skip-and-flag rather than post an unreviewed backlog.
                        if (daysOutstanding > MaxCatchUpDays)
                        {
                            var reason =
                                $"Holding last accrued on {priorAccrualDate:yyyy-MM-dd}; {daysOutstanding} calendar " +
                                $"day(s) are outstanding, above the catch-up ceiling of {MaxCatchUpDays}. Skipped: not " +
                                "accrued and no journal posted — review the gap (missed EOD runs / migrated holding) " +
                                $"and backfill, or raise {EnvNames.InterestEngineMaxCatchUpDays}.";
                            _logger.LogError(
                                "Interest Engine: {Reason} BookingId: {BookingId}, RunId: {RunId}",
                                reason, booking.Id, model.eocRunId);
                            logObjects.Add(BuildFailureLog(booking, product, "Accrual Gap Guard", reason));
                            failedCount++;
                            continue;
                        }

                        var accrualDates = AccrualDatesEndingOn(businessDate, daysOutstanding);
                        var openingBV = booking.BookValue != 0 ? booking.BookValue : booking.Consideration;

                        // Sanity guard — refuse to amortise an implausible book value. A booking seeded
                        // with garbage (~₦1e17) would otherwise post a trillion-naira EIR/amortisation
                        // journal into the GL (garbage in → garbage out) and poison the EOD snapshot.
                        // Skip-and-flag instead so the bad holding is surfaced, not silently accrued.
                        if (Math.Abs(openingBV) > MaxPlausibleBookValue)
                        {
                            var reason =
                                $"Opening book value {openingBV:N2} exceeds the plausibility ceiling " +
                                $"({MaxPlausibleBookValue:N0}) — corrupt book-value data. Skipped: not " +
                                "amortised and no journal posted, to avoid contaminating the GL.";
                            _logger.LogError(
                                "Interest Engine: {Reason} BookingId: {BookingId}, RunId: {RunId}",
                                reason, booking.Id, model.eocRunId);
                            logObjects.Add(BuildFailureLog(booking, product, "Book Value Sanity Check", reason));
                            failedCount++;
                            continue;
                        }

                        // CouponRate is stored as a percentage (e.g. 10 for 10%) — divide by 100.
                        // PortfolioEIR is stored as a decimal fraction (e.g. 0.08 for 8%); if not yet
                        // computed, each day is treated as at-par: EIR interest = coupon, amortization = 0.
                        var couponRate = (product.CouponRate ?? (decimal?)booking.CouponRate) ?? 0m;
                        var days = ComputeDailyAccruals(booking, product, accrualDates, openingBV, couponRate);

                        // Run totals — what the netted vouchers post and what the booking moves by. The
                        // per-day breakdown is kept as one EOD row per calendar day (see PostAccrualGroup).
                        var totalCouponAccrual = days.Sum(d => d.CouponAccrual);
                        var totalEirInterest = days.Sum(d => d.EirInterest);
                        var totalAmortization = days.Sum(d => d.Amortization);
                        var closingBV = days[^1].ClosingBV;

                        if (totalCouponAccrual < MinAmortizationThreshold)
                        {
                            _logger.LogInformation(
                                "Interest Engine: CouponAccrual {Amount} below threshold for " +
                                "BookingId: {BookingId} — inserting zero record(s), no journal posted",
                                totalCouponAccrual, booking.Id);

                            foreach (var day in days)
                                eodRecordsToInsert.Add(BuildEodRecord(
                                    booking, day.Date, day.OpeningBV, day.CouponAccrual,
                                    day.EirInterest, day.Amortization, day.ClosingBV,
                                    couponAccrualJournalRequest: null,
                                    couponAccrualJournalResponse: null,
                                    amortizationJournalPosted: false,
                                    amortizationJournalRequest: null,
                                    amortizationJournalResponse: null,
                                    eodUser, model));

                            logObjects.Add(BuildProcessedLog(booking, product, "Coupon Accrual (below threshold)",
                                "Skipped", totalCouponAccrual, null, null));
                            successCount++;
                            continue;
                        }

                        // Postable holding — its lines are batched into a consolidated voucher in Phase 2.
                        var absAmort = Math.Abs(totalAmortization);
                        plans.Add(new AccrualPlan(
                            booking, product, openingBV, totalCouponAccrual, totalEirInterest,
                            totalAmortization, closingBV,
                            glMapping.CouponRecievableAccount!, interestIncomeAccount!,
                            HasAmort: absAmort >= MinAmortizationThreshold,
                            IsPremium: totalAmortization < 0,
                            AbsAmort: absAmort,
                            PremiumAccount: !string.IsNullOrWhiteSpace(glMapping.PremiumAccount)
                                ? glMapping.PremiumAccount : glMapping.Discount_PremiumAccount,
                            DiscountAccount: glMapping.Discount_PremiumAccount,
                            Days: days));
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex,
                            "Interest Engine: error computing accrual for BookingId: {BookingId}, RunId: {RunId}",
                            booking.Id, model.eocRunId);
                        products.TryGetValue(booking.ProductId, out var failedProduct);
                        logObjects.Add(BuildFailureLog(booking, failedProduct, "Accrual Computation", ex.Message));
                        failedCount++;
                    }
                }

                // ── 6. PHASE 2 — post NETTED vouchers, one per (currency + GL-account set) — SEQUENTIAL ──
                // The central journal service REJECTS a voucher whose debit lines resolve to different source
                // branches ("Source Account Branch Code cannot be different for each debit entry when multiple
                // entry is passed", responseCode 97). Debit entries carry NO branch — the service derives it
                // from the account — so every debit line in a voucher must share one account. Holdings that
                // share a GL account share it entirely, so per-holding GL lines add no granularity anyway
                // (the per-holding breakdown lives in the CouponAccrualAndAmortizationEod audit rows). So we
                // GROUP by the GL-account set and NET each group into ONE balanced voucher: ~500 posts collapse
                // to a few (one per distinct GL mapping × currency), posted sequentially — one ledger txn each,
                // uniform branch, no cross-post 40P01 deadlocks. Content-hashed requestIds keep retries
                // idempotent; a netted voucher is atomic, so a group is all-or-nothing (never partial).
                foreach (var group in plans.GroupBy(p => (
                             p.Booking.Currency ?? "NGN",
                             p.CouponReceivableAccount, p.InterestIncomeAccount,
                             p.PremiumAccount, p.DiscountAccount)))
                {
                    var (grpSuccess, grpFailed) = await PostAccrualGroup(
                        group.OrderBy(p => p.Booking.Id).ToList(),
                        businessDate, eodUser, model, token.access,
                        eodRecordsToInsert, bookingsToUpdate, logObjects);
                    successCount += grpSuccess;
                    failedCount += grpFailed;
                }

                // ── 7. Persist all changes ────────────────────────────────────────
                if (bookingsToUpdate.Count > 0)
                    await _bookingRepo.UpdateRangeAsync(bookingsToUpdate);

                if (eodRecordsToInsert.Count > 0)
                    await _eodRepo.AddManyAsync(eodRecordsToInsert);

                // ── 7. Build the completion picture (mirrors SettlementProcessor.LogBatchCompletion) ──
                var duration = DateTime.UtcNow - startedAt;
                var failedLogs = logObjects.Where(l => l.recordStatus == "Failed").ToList();
                var journalsPosted = logObjects.Count(l =>
                    l.recordStatus == "Processed" && !string.IsNullOrEmpty(l.journalRequest));

                // Structured multi-line summary so a run's outcome is legible at a glance in the app log.
                _logger.LogInformation(
                    "═══ Interest Engine COMPLETED ═══\n" +
                    "  RunId:            {RunId}\n" +
                    "  BusinessDate:     {BusinessDate}\n" +
                    "  Duration:         {Duration:F1}s\n" +
                    "  Eligible:         {Eligible}\n" +
                    "  Processed:        {Processed}\n" +
                    "  Failed:           {Failed}\n" +
                    "  Journals Posted:  {Journals}\n" +
                    "  Status:           {Status}",
                    model.eocRunId, businessDate, duration.TotalSeconds,
                    pending.Count, successCount, failedCount, journalsPosted,
                    failedCount == 0 ? "SUCCESS" : "COMPLETED WITH ERRORS");

                await _eodStage.CompleteStageAsync(EodStage.InterestEngine, model, businessDate, new EodStageOutcome
                {
                    Eligible = pending.Count,
                    Processed = successCount,
                    Failed = failedCount,
                    Details = $"Interest Engine processed {successCount} holding(s), {failedCount} failed."
                });

                // Aggregate every failed booking's reason so the activity log spells out WHY the run
                // failed instead of publishing an empty Log Object — exactly like Trade Settlement.
                var errorSummary = failedLogs.Any()
                    ? string.Join(" | ", failedLogs
                        .Select(l => $"{l.securityCode}/{l.bookingId}: {l.processingStep} — {l.reasonForFailure}")
                        .Distinct()
                        .Take(20))
                    : null;

                var firstFailure = failedLogs.FirstOrDefault();
                var completionMessage =
                    $"Interest Engine completed. Processed:{successCount}, Failed:{failedCount} of {pending.Count} eligible holding(s). Journals posted:{journalsPosted}."
                    + (firstFailure != null
                        ? $" First failure: {firstFailure.securityCode}/{firstFailure.bookingId} — {firstFailure.processingStep}: {firstFailure.reasonForFailure}"
                        : "");

                // Publish only the (bounded) FAILURE log objects — exactly like Trade Settlement.
                // Sending a LogObject per processed record, each carrying the serialized journal
                // request+response, produced a multi-MB payload for hundreds of holdings that the
                // EOC transport could not deliver — so NO terminal log was published and the stage
                // hung in "Processing". The full per-record detail (incl. journal payloads) is
                // already persisted in the CouponAccrualAndAmortizationEods table.
                await PublishLog(model,
                    failedCount == 0 ? "Successful" : "PartialFailure",
                    completionMessage,
                    hasEnded: true, success: successCount, failed: failedCount,
                    isSuccess: failedCount == 0,
                    logObjects: failedLogs.Take(500).ToList(), errors: errorSummary);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Interest Engine failed — RunId: {RunId}, Date: {Date}",
                    model.eocRunId, model.coreBankingDate);

                await _eodStage.CompleteStageAsync(EodStage.InterestEngine, model, businessDate,
                    EodStageOutcome.Failure(ex.Message));

                await PublishLog(model, "Failed",
                    $"Interest Engine failed: {ex.Message}",
                    hasEnded: true, success: 0, failed: 1, isSuccess: false);
            }
        }

        // ════════════════════════════════════════════════════════════════════════
        // JOURNAL POSTING
        // ════════════════════════════════════════════════════════════════════════

        // One holding's fully-computed daily accrual, ready to contribute its DR/CR lines to a
        // consolidated voucher in Phase 2. Amounts and accounts are exactly what the per-holding
        // posts used before — only the transport (one voucher for many holdings) changes.
        private sealed record AccrualPlan(
            SecurityBooking Booking,
            Product Product,
            decimal OpeningBV,
            decimal DailyCouponAccrual,
            decimal DailyEirInterest,
            decimal DailyAmortization,
            decimal ClosingBV,
            string CouponReceivableAccount,
            string InterestIncomeAccount,
            bool HasAmort,
            bool IsPremium,
            decimal AbsAmort,
            string PremiumAccount,
            string DiscountAccount,
            IReadOnlyList<DayAccrual> Days);

        // One calendar day's accrual for a holding; OpeningBV chains from the previous day's ClosingBV.
        private sealed record DayAccrual(
            DateOnly Date,
            decimal OpeningBV,
            decimal CouponAccrual,
            decimal EirInterest,
            decimal Amortization,
            decimal ClosingBV);

        // Posts ONE group (single currency, single GL-account set) as NETTED vouchers: a coupon voucher of
        // one DR CouponReceivable / CR InterestIncome line summing the group, then (only if any holding has a
        // material amortization) premium- and discount-amortization vouchers — split so InterestIncome never
        // lands on both sides of one voucher. Every debit line shares one account = one source branch, which
        // the central journal service requires for a multi-entry voucher (responseCode 97 otherwise). Returns
        // (processed, failed). The coupon voucher is atomic: if it fails, the whole group is unprocessed (no
        // state change, no EOD rows) and a retry re-posts it idempotently. Amortization is best-effort: if it
        // fails, the coupon still stands and the book value is simply not advanced, so amort retries next run.
        private async Task<(int Success, int Failed)> PostAccrualGroup(
            IReadOnlyList<AccrualPlan> group,
            DateOnly today,
            string eodUser,
            EocRequestModel model,
            string accessToken,
            List<CouponAccrualAndAmortizationEod> eodRecords,
            List<SecurityBooking> bookingsToUpdate,
            List<LogObject> logObjects)
        {
            // ── Voucher 1: Coupon Accrual — NETTED to one DR/CR line ─────────────
            // Every holding in the group shares CouponReceivableAccount + InterestIncomeAccount, so the whole
            // group posts as a single balanced line pair. Per-holding amounts are kept in the EOD rows below.
            var couponTotal = group.Sum(p => p.DailyCouponAccrual);
            var couponVoucher = NewVoucher(
                group, "Coupon Accrual", "INTEREST_ENGINE_COUPON", today, eodUser, model,
                StableRequestId(model.eocRunId, "COUPON", group));
            couponVoucher.AddDebitEntry(new Debitentry
            {
                debitAccountNumber = group[0].CouponReceivableAccount,
                debitAmount = couponTotal,
                debitNarration = $"Accrued Coupon Receivable — {group.Count} holding(s) — {PeriodLabel(group, today)}"
            });
            couponVoucher.AddCreditEntry(new Creditentry
            {
                creditAccountNumber = group[0].InterestIncomeAccount,
                creditAmount = couponTotal,
                creditNarration = $"Coupon Interest Income — {group.Count} holding(s) — {PeriodLabel(group, today)}"
            });
            ValidateBalance(couponVoucher, "Coupon Accrual (netted)", Guid.Empty);

            string couponResponseJson;
            try
            {
                var couponResult = await _journalPostService.PostJournal(couponVoucher, null, accessToken);
                couponResponseJson = JsonConvert.SerializeObject(couponResult);
                _logger.LogInformation(
                    "Interest Engine: coupon accrual voucher posted for {Count} holding(s) — " +
                    "Ref: {Ref}, RunId: {RunId}",
                    group.Count, couponResult.value?.transactionId, model.eocRunId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Interest Engine: coupon accrual voucher FAILED for {Count} holding(s) — whole group " +
                    "unprocessed, will retry — RunId: {RunId}", group.Count, model.eocRunId);
                foreach (var p in group)
                    logObjects.Add(BuildFailureLog(p.Booking, p.Product, "Journal Posting (coupon batch)", ex.Message));
                return (0, group.Count);
            }

            // ── Voucher 2/3: Amortization — split premium vs discount, each netted ─
            var premiumPlans = group.Where(p => p.HasAmort && p.IsPremium).ToList();
            var discountPlans = group.Where(p => p.HasAmort && !p.IsPremium).ToList();

            var premium = await PostAmortVoucher(premiumPlans, isPremium: true, today, eodUser, model, accessToken);
            var discount = await PostAmortVoucher(discountPlans, isPremium: false, today, eodUser, model, accessToken);

            // ── Finalize each holding (coupon succeeded for the whole group) ─────
            foreach (var p in group)
            {
                var amortApplicable = p.HasAmort;
                var amortOk = !amortApplicable || (p.IsPremium ? premium.Ok : discount.Ok);
                var amortResponseJson = amortApplicable ? (p.IsPremium ? premium.ResponseJson : discount.ResponseJson) : null;
                var booking = p.Booking;

                booking.AccruedInterest += p.DailyCouponAccrual;
                if (amortOk)
                {
                    booking.BookValue = p.ClosingBV;
                    // Premium/discount remaining is DERIVED from the amortized book value — the single
                    // source of truth — not accumulated independently. By the booking invariant
                    // BookValue = FaceValue + Discount_Premium (Discount_Premium = Premium − Discount:
                    // POSITIVE for a premium, NEGATIVE for a discount — see PortFolioBalancing and
                    // SecurityBookngService.Queries), the premium/discount still outstanding is exactly
                    // ClosingBV − FaceValue. It unwinds toward zero as the book value amortizes toward
                    // face and hits zero at maturity, and it stays in lock-step with BookValue (set just
                    // above). This also self-corrects a holding whose Discount_Premium was seeded with the
                    // GL-posting sign (calc.DiscountPremiumAmount = FaceValue − cleanValue, negative for a
                    // premium) by the booking money path. The old `+= DailyAmortization` drove a premium's
                    // magnitude the WRONG way: a premium's DailyAmortization is negative, so the stored
                    // premium grew more negative each run instead of unwinding toward zero.
                    booking.Discount_Premium = p.ClosingBV - booking.FaceValue;
                }
                else
                {
                    // Amortization voucher failed — do NOT advance the book value, so the ledger (amort not
                    // posted) and the holding stay in step. Tomorrow's run re-amortizes from the same BV.
                    booking.BookValue = p.OpeningBV;
                }
                bookingsToUpdate.Add(booking);

                var couponRequestJson = SerializeCouponLines(p, today);
                var amortRequestJson = (amortApplicable && amortOk) ? SerializeAmortLines(p, today) : null;

                // One EOD row per calendar day covered by this run (SEC-290): the per-day breakdown is the
                // audit trail and tomorrow's "last accrual" marker. The voucher payloads are stored on the
                // business-date row only — they are one netted post for the whole span, not one per day.
                var businessDateRow = p.Days[^1];
                foreach (var day in p.Days)
                {
                    var isBusinessDateRow = ReferenceEquals(day, businessDateRow);
                    eodRecords.Add(BuildEodRecord(
                        booking, day.Date,
                        amortOk ? day.OpeningBV : p.OpeningBV,
                        day.CouponAccrual, day.EirInterest,
                        amortOk ? day.Amortization : 0m,
                        amortOk ? day.ClosingBV : p.OpeningBV,
                        isBusinessDateRow ? couponRequestJson : null,
                        isBusinessDateRow ? couponResponseJson : null,
                        amortizationJournalPosted: isBusinessDateRow && amortApplicable && amortOk,
                        isBusinessDateRow ? amortRequestJson : null,
                        isBusinessDateRow ? amortResponseJson : null,
                        eodUser, model));
                }

                logObjects.Add(BuildProcessedLog(booking, p.Product, "Coupon Accrual / Amortization",
                    "Processed", p.DailyCouponAccrual, couponRequestJson, couponResponseJson));

                _logger.LogInformation(
                    "Interest Engine: processed BookingId: {BookingId}, CouponAccrual: {Coupon:N4}, " +
                    "EirInterest: {Eir:N4}, Amortization: {Amort:N4}, ClosingBV: {BV:N4}, RunId: {RunId}",
                    booking.Id, p.DailyCouponAccrual, p.DailyEirInterest,
                    amortOk ? p.DailyAmortization : 0m, amortOk ? p.ClosingBV : p.OpeningBV, model.eocRunId);
            }

            return (group.Count, 0);
        }

        // Posts a single NETTED amortization voucher (premium OR discount) — one DR/CR line summing the
        // holdings that need it (all share the group's accounts). No holdings → no-op success. Failure is
        // non-fatal to the coupon accrual (see PostAccrualGroup).
        private async Task<(bool Ok, string? ResponseJson)> PostAmortVoucher(
            IReadOnlyList<AccrualPlan> plans, bool isPremium, DateOnly today,
            string eodUser, EocRequestModel model, string accessToken)
        {
            if (plans.Count == 0)
                return (true, null);

            var label = isPremium ? "Premium Amortization" : "Discount Accretion";
            var voucher = NewVoucher(
                plans, label,
                isPremium ? "INTEREST_ENGINE_AMORT_PREMIUM" : "INTEREST_ENGINE_AMORT_DISCOUNT",
                today, eodUser, model,
                StableRequestId(model.eocRunId, isPremium ? "AMORT_PREMIUM" : "AMORT_DISCOUNT", plans));

            // NETTED to one DR/CR line — all holdings share the group's accounts (same source branch).
            var amortTotal = plans.Sum(p => p.AbsAmort);
            if (isPremium)
            {
                // Premium amortization: DR Interest Income (reduce income to EIR), CR Premium (reduce B/S).
                voucher.AddDebitEntry(new Debitentry
                {
                    debitAccountNumber = plans[0].InterestIncomeAccount,
                    debitAmount = amortTotal,
                    debitNarration = $"Premium Amortization — {plans.Count} holding(s) — {PeriodLabel(plans, today)}"
                });
                voucher.AddCreditEntry(new Creditentry
                {
                    creditAccountNumber = plans[0].PremiumAccount,
                    creditAmount = amortTotal,
                    creditNarration = $"Premium Ledger Reduction — {plans.Count} holding(s) — {PeriodLabel(plans, today)}"
                });
            }
            else
            {
                // Discount accretion: DR Discount (reduce B/S discount), CR Interest Income (extra income).
                voucher.AddDebitEntry(new Debitentry
                {
                    debitAccountNumber = plans[0].DiscountAccount,
                    debitAmount = amortTotal,
                    debitNarration = $"Discount Accretion — {plans.Count} holding(s) — {PeriodLabel(plans, today)}"
                });
                voucher.AddCreditEntry(new Creditentry
                {
                    creditAccountNumber = plans[0].InterestIncomeAccount,
                    creditAmount = amortTotal,
                    creditNarration = $"Discount Accretion Income — {plans.Count} holding(s) — {PeriodLabel(plans, today)}"
                });
            }
            ValidateBalance(voucher, label + " (netted)", Guid.Empty);

            try
            {
                var result = await _journalPostService.PostJournal(voucher, null, accessToken);
                _logger.LogInformation(
                    "Interest Engine: {Label} voucher posted for {Count} holding(s) — Ref: {Ref}, RunId: {RunId}",
                    label, plans.Count, result.value?.transactionId, model.eocRunId);
                return (true, JsonConvert.SerializeObject(result));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Interest Engine: {Label} voucher FAILED for {Count} holding(s) — coupon stands, " +
                    "amortization will retry next run — RunId: {RunId}", label, plans.Count, model.eocRunId);
                return (false, JsonConvert.SerializeObject(new { error = ex.Message }));
            }
        }

        // Common voucher header for a group of holdings. Currency comes from the (single-currency) group.
        private static JournalPostModel NewVoucher(
            IReadOnlyList<AccrualPlan> plans, string label, string channelId,
            DateOnly today, string eodUser, EocRequestModel model, string requestId) =>
            new JournalPostModel
            {
                requestId = requestId,
                currencyCode = plans.Count > 0 ? (plans[0].Booking.Currency ?? "NGN") : "NGN",
                reconciliationRemarks = $"{label} (batch × {plans.Count}) — {PeriodLabel(plans, today)}",
                transactionCategory = TransactionCategory.SI,
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                valueDate = today,
                ChannelId = channelId,
                approvedBy = eodUser,
                postedBy = eodUser,
                InitiatedBy = eodUser,
                InitiatedByBranchCode = model.ResolveJournalBranchCode(),
                PostedByBranchCode = model.ResolveJournalBranchCode(),
                ApprovedByBranchCode = model.ResolveJournalBranchCode(),
            };

        // Deterministic requestId from the group's booking Ids, so a retry that re-groups the SAME
        // unprocessed subset produces the SAME requestId and the central journal service dedupes it
        // (idempotent) — even if a prior response was lost after a successful post.
        private static string StableRequestId(Guid runId, string tag, IEnumerable<AccrualPlan> plans)
        {
            var joined = string.Join(",", plans.Select(p => p.Booking.Id).OrderBy(id => id));
            var hash = Convert.ToHexString(
                System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes(joined)));
            return $"{runId}:{tag}:{hash}";
        }

        // Compact per-holding audit of the lines this holding contributed to the consolidated voucher —
        // stored on its EOD row (the full per-holding amounts are already dedicated columns there).
        private static string SerializeCouponLines(AccrualPlan p, DateOnly today) =>
            JsonConvert.SerializeObject(new
            {
                type = "CouponAccrual",
                valueDate = today.ToString(IsoDateFormat),
                daysAccrued = p.Days.Count,
                periodStart = p.Days[0].Date.ToString(IsoDateFormat),
                amount = p.DailyCouponAccrual,
                debit = new { account = p.CouponReceivableAccount, amount = p.DailyCouponAccrual },
                credit = new { account = p.InterestIncomeAccount, amount = p.DailyCouponAccrual }
            });

        private static string SerializeAmortLines(AccrualPlan p, DateOnly today) =>
            JsonConvert.SerializeObject(p.IsPremium
                ? (object)new
                {
                    type = "PremiumAmortization",
                    valueDate = today.ToString(IsoDateFormat),
                    amount = p.AbsAmort,
                    debit = new { account = p.InterestIncomeAccount, amount = p.AbsAmort },
                    credit = new { account = p.PremiumAccount, amount = p.AbsAmort }
                }
                : new
                {
                    type = "DiscountAccretion",
                    valueDate = today.ToString(IsoDateFormat),
                    amount = p.AbsAmort,
                    debit = new { account = p.DiscountAccount, amount = p.AbsAmort },
                    credit = new { account = p.InterestIncomeAccount, amount = p.AbsAmort }
                });

        // ════════════════════════════════════════════════════════════════════════
        // HELPERS
        // ════════════════════════════════════════════════════════════════════════

        private static CouponAccrualAndAmortizationEod BuildEodRecord(
            SecurityBooking booking,
            DateOnly today,
            decimal openingBV,
            decimal dailyCouponAccrual,
            decimal dailyEirInterest,
            decimal dailyAmortization,
            decimal closingBV,
            string? couponAccrualJournalRequest,
            string? couponAccrualJournalResponse,
            bool amortizationJournalPosted,
            string? amortizationJournalRequest,
            string? amortizationJournalResponse,
            string eodUser,
            EocRequestModel model)
        {
            return new CouponAccrualAndAmortizationEod
            {
                Id = Guid.NewGuid(),
                SecurityBookingId = booking.Id,
                AccrualDate = today,
                OpeningBookValue = openingBV,
                DailyCouponAccrual = dailyCouponAccrual,
                DailyEirInterest = dailyEirInterest,
                DailyAmortization = dailyAmortization,
                ClosingBookValue = closingBV,
                Currency = booking.Currency,
                CouponAccrualJournalRequest = couponAccrualJournalRequest,
                CouponAccrualJournalResponse = couponAccrualJournalResponse,
                AmortizationJournalPosted = amortizationJournalPosted,
                AmortizationJournalRequest = amortizationJournalRequest,
                AmortizationJournalResponse = amortizationJournalResponse,
                Created_By = eodUser,
                Created_By_Id = eodUser,
                Created_By_Branch = model.branchName ?? "SYSTEM",
                Created_By_BranchName = model.branchName ?? "SYSTEM",
                Created_At = DateTime.UtcNow,
                Updated_At = DateTime.UtcNow
            };
        }

        // ── SEC-290 catch-up helpers ─────────────────────────────────────────

        // Calendar days this run must accrue: every date after the last accrual up to the business date.
        // No prior accrual (first run), or a prior accrual on/after the business date (a re-run for an
        // older date), means exactly one day — the business date itself.
        private static int OutstandingAccrualDays(DateOnly? lastAccrualDate, DateOnly businessDate) =>
            lastAccrualDate is null
                ? 1
                : Math.Max(1, businessDate.DayNumber - lastAccrualDate.Value.DayNumber);

        private static List<DateOnly> AccrualDatesEndingOn(DateOnly businessDate, int days)
        {
            var dates = new List<DateOnly>(days);
            for (var offset = days - 1; offset >= 0; offset--)
                dates.Add(businessDate.AddDays(-offset));
            return dates;
        }

        // Walks the dates in order, compounding: each day's EIR interest is taken on the previous day's
        // closing book value, and the maturity true-up ("At maturity: Book Value = Face Value. Always.")
        // fires on the maturity date itself even when that date fell inside a skipped weekend, then
        // holds the book value at face for every later date.
        private static List<DayAccrual> ComputeDailyAccruals(
            SecurityBooking booking, Product product, IReadOnlyList<DateOnly> dates,
            decimal openingBV, decimal couponRate)
        {
            var days = new List<DayAccrual>(dates.Count);
            var bv = openingBV;
            foreach (var date in dates)
            {
                var dayFraction = GetDayFraction(product.CountBasis, date.Year);
                //var coupon = Math.Round(booking.FaceValue * (couponRate / 100m) * dayFraction, 2);
                var coupon = IsMonthlyActualActual(product)
                    ? MonthlyActualActualDailyCoupon(booking.FaceValue, couponRate, product.MaturityDate, date)
                    : Math.Round(booking.FaceValue * (couponRate / 100m) * dayFraction, 2);

                decimal eir, amort;
                if (booking.PortfolioEIR > 0)
                {
                    eir = Math.Round(bv * booking.PortfolioEIR * dayFraction, 2);
                    amort = Math.Round(eir - coupon, 2);
                }
                else
                {
                    eir = coupon;
                    amort = 0m;
                }
                var closing = bv + amort;

                if (date >= product.MaturityDate)
                {
                    amort = booking.FaceValue - bv;
                    closing = booking.FaceValue;
                    eir = coupon + amort;
                }

                days.Add(new DayAccrual(date, bv, coupon, eir, amort, closing));
                bv = closing;
            }
            return days;
        }

        private static bool IsMonthlyActualActual(Product product) =>
            product.CountBasis == CountBasis.Actual_Actual
            && product.CouponFrequency == SecurityPurchaseIntervals.Monthly;

        // Monthly Actual/Actual (ICMA) — same basis as the trade-level accrued interest
        // (BondsCalculator.AccruedInterestCalc): the monthly coupon (Face × rate / 12) accrues evenly over
        // the ACTUAL days of its coupon period (28/29/30/31), not over 365/366 days of the year.
        // `date` accrues the calendar day ending on it, inside the period (lastCoupon, nextCoupon].
        // The day's amount is the change in the ROUNDED cumulative accrual, so the days of a period sum to
        // exactly the rounded contractual coupon, and the running total on any date equals the trade-level
        // accrued interest for that date (rounding each day independently would drift by a few kobo).
        private static decimal MonthlyActualActualDailyCoupon(
            decimal faceValue, decimal couponRate, DateOnly maturityDate, DateOnly date)
        {
            var monthly = (int)SecurityPurchaseIntervals.Monthly;
            var dayBefore = date.AddDays(-1);
            var lastCoupon = CouponDates.COUPPCDCalc(dayBefore, maturityDate, monthly);
            var nextCoupon = CouponDates.COUPNCDCalc(dayBefore, maturityDate, monthly);

            var daysInCouponPeriod = nextCoupon.DayNumber - lastCoupon.DayNumber;
            if (daysInCouponPeriod <= 0) return 0m;
            var daysAccrued = date.DayNumber - lastCoupon.DayNumber; // 1 … daysInCouponPeriod

            var periodCoupon = faceValue * (couponRate / 100m) / 12m;
            return Math.Round(periodCoupon * daysAccrued / daysInCouponPeriod, 2)
                 - Math.Round(periodCoupon * (daysAccrued - 1) / daysInCouponPeriod, 2);
        }

        // Ledger-line date label: the business date alone for a normal single-day run, or the span when
        // the run is catching up skipped days, so a larger-than-usual amount explains itself on the ledger.
        private static string PeriodLabel(IEnumerable<AccrualPlan> plans, DateOnly today)
        {
            var start = plans.Select(p => p.Days[0].Date).DefaultIfEmpty(today).Min();
            var span = today.DayNumber - start.DayNumber + 1;
            return span <= 1
                ? today.ToString(IsoDateFormat)
                : $"{start:yyyy-MM-dd} to {today:yyyy-MM-dd} ({span} days)";
        }

        private static decimal GetDayFraction(CountBasis basis, int year)
        {
            return basis switch
            {
                CountBasis.Actual_Actual => 1m / (DateTime.IsLeapYear(year) ? 366m : 365m),
                CountBasis.Actual_365 => 1m / 365m,
                CountBasis.Thirty_360 => 1m / 360m,
                CountBasis.Actual_360 => 1m / 360m,
                _ => 1m / 365m
            };
        }

        //private async Task<PortfolioCategory?> ResolveGlMapping(SecurityBooking booking, Product product)
        //{
        //    var sanitized = product.InstrumentName?.Replace(" ", "_");
        //    if (string.IsNullOrEmpty(sanitized) ||
        //        !Enum.TryParse<Security_Category>(sanitized, out var subCategory))
        //        return null;

        //    var matches = await _portfolioCategoryRepo.GetAsync(c =>
        //        c.Category == booking.Portfolio_Type_Category &&
        //        c.Sub_Category == subCategory &&
        //        !c.Deleted);

        //    return matches.FirstOrDefault();
        //}

        private Task<PortfolioCategory?> ResolveGlMapping(SecurityBooking booking, Product product) =>
          PortfolioCategoryResolver.ResolveAsync(
              _portfolioCategoryRepo, booking.Portfolio_Type_Category,
              product.InterestBearingInstrumentType, product.InstrumentName);

        private static void ValidateBalance(JournalPostModel journal, string label, Guid bookingId)
        {
            var totalDebits = journal.debitEntries.Sum(d => d.debitAmount);
            var totalCredits = journal.creditEntries.Sum(c => c.creditAmount);
            if (Math.Abs(totalDebits - totalCredits) > BalanceTolerance)
                throw new ValidationException(
                    $"Interest Engine {label} journal does not balance for BookingId: {bookingId}. " +
                    $"DR: {totalDebits}, CR: {totalCredits}");
        }

        private async Task PublishLog(EocRequestModel model, string status, string message,
            bool hasEnded, int success, int failed, bool isSuccess,
            List<LogObject>? logObjects = null, string? errors = null)
        {
            // Publishing the activity log must NEVER break the engine, and a terminal (hasEnded)
            // log must reach the EOC system even if a payload/transport issue occurs — mirrors
            // SettlementProcessor.LogBatchCompletion (which wraps PublishEocActivityLog in try/catch).
            try
            {
                await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                {
                    RequestModel = model,
                    ActivityStatus = status,
                    LogMessage = message,
                    LogLevel = (isSuccess ? LogLevel.Information : LogLevel.Error).ToString(),
                    AuditLogToken = "Null",
                    ImpactedDatabaseTables = new List<string>
                        { "SecurityBookings", "CouponAccrualAndAmortizationEods" },
                    HasActivityRunEnded = hasEnded,
                    TotalSuccessful = success,
                    TotalFailed = failed,
                    IsSuccess = isSuccess,
                    Errors = errors,
                    LogObjects = logObjects ?? new List<LogObject>()
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Interest Engine: failed to publish EOC activity log (status {Status}) — RunId: {RunId}",
                    status, model.eocRunId);
            }
        }

        /// <summary>
        /// Interest Income posts to the configured InterestIncomeAccount, falling back to the
        /// P&amp;L account (PorLAccount) when it is not set — matching AccountEntry.Amortised.Accrual.cs.
        /// </summary>
        private static string? ResolveInterestIncomeAccount(PortfolioCategory glMapping) =>
            !string.IsNullOrWhiteSpace(glMapping.InterestIncomeAccount)
                ? glMapping.InterestIncomeAccount
                : glMapping.PorLAccount;

        private static LogObject BuildFailureLog(
            SecurityBooking booking, Product? product, string step, string reason) =>
            new LogObject
            {
                bookingId = booking.Id.ToString(),
                transactionId = booking.TransactionId,
                securityCode = booking.SecurityCode,
                instrumentName = product?.InstrumentName ?? booking.InstrumentName,
                accountNumber = booking.SecurityCode,
                processingStep = step,
                recordStatus = "Failed",
                reasonForFailure = reason
            };

        private static LogObject BuildProcessedLog(
            SecurityBooking booking, Product product, string step, string status,
            decimal amount, string? journalRequest, string? journalResponse) =>
            new LogObject
            {
                bookingId = booking.Id.ToString(),
                transactionId = booking.TransactionId,
                securityCode = booking.SecurityCode,
                instrumentName = product?.InstrumentName ?? booking.InstrumentName,
                accountNumber = booking.SecurityCode,
                processingStep = step,
                recordStatus = status,
                amount = amount,
                amountToAccrue = amount,
                journalRequest = journalRequest,
                journalResponse = journalResponse
            };
    }
}






/*
using Newtonsoft.Json;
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
using RetailCore_Securities_Management.Service.Util;
using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Threading;

namespace Securities_Interest_Engine.Services
{
    /// <summary>
    /// Interest Engine EOD — EIR Interest, Coupon Accrual, and Amortization.
    ///
    /// For each settled long interest-bearing holding not yet processed today:
    ///   1. DailyCouponAccrual  = FaceValue × (CouponRate / 100) × DayFraction
    ///   2. DailyEirInterest    = OpeningBookValue × PortfolioEIR × DayFraction
    ///   3. DailyAmortization   = DailyEirInterest − DailyCouponAccrual
    ///      • Negative → Premium amortization (book value falls toward face value)
    ///      • Positive → Discount accretion  (book value rises toward face value)
    ///
    /// Journal 1 — Coupon Accrual:
    ///   DR CouponReceivableAccount, CR InterestIncomeAccount
    ///
    /// Journal 2 — Amortization (only if |DailyAmortization| ≥ 0.01):
    ///   Premium: DR InterestIncomeAccount, CR PremiumAccount (fallback: Discount_PremiumAccount)
    ///   Discount: DR Discount_PremiumAccount, CR InterestIncomeAccount
    ///
    /// Booking updates (persisted in bulk at the end):
    ///   AccruedInterest  += DailyCouponAccrual
    ///   BookValue         = OpeningBV + DailyAmortization
    ///   Discount_Premium += DailyAmortization
    ///
    /// EOD record inserted per booking into CouponAccrualAndAmortizationEods:
    ///   Stores all computed amounts plus serialized journal request/response payloads.
    ///   Idempotency: skip booking if a record already exists for SecurityBookingId + today.
    /// </summary>
    public class InterestEngineService : IInterestEngineService
    {
        private readonly ILogger<InterestEngineService> _logger;
        private readonly IGenericRepository<SecurityBooking> _bookingRepo;
        private readonly IGenericRepository<Product> _productRepo;
        private readonly IGenericRepository<PortfolioCategory> _portfolioCategoryRepo;
        private readonly IGenericRepository<CouponAccrualAndAmortizationEod> _eodRepo;
        private readonly IJournalPostService _journalPostService;
        private readonly IEocLogService _eocLogService;
        private readonly ILoginService _loginService;
        private readonly IEodStageService _eodStage;

        private const decimal BalanceTolerance = 0.000001m;
        private const decimal MinAmortizationThreshold = 0.01m;
        // A holding whose opening book value exceeds this is treated as corrupt data: it is NOT
        // amortised and NO journal is posted, so garbage (e.g. a booking seeded to ~₦1e17) cannot
        // contaminate the GL with a trillion-naira accrual. Mirrors the snapshot's plausibility guard.
        private const decimal MaxPlausibleBookValue = 100_000_000_000_000m; // ₦100 trillion
        // Max seconds to wait for the system-user auth token before failing the run fast.
        private const int AuthTimeoutSeconds = 45;

        // Bounded parallelism for the per-holding journal posts, which are HTTP-bound — overlapping them
        // cuts EOD wall-clock without touching the accrual math or per-booking audit. Kept moderate on
        // purpose: every journal debits/credits the SHARED interest-income GL account, so the central
        // journal service may row-lock/serialize on it — raising this too far yields diminishing returns
        // (or contention). Tune after watching the journal service under load.
        private const int InterestEngineMaxParallelism = 8;

        public InterestEngineService(
            ILogger<InterestEngineService> logger,
            IGenericRepository<SecurityBooking> bookingRepo,
            IGenericRepository<Product> productRepo,
            IGenericRepository<PortfolioCategory> portfolioCategoryRepo,
            IGenericRepository<CouponAccrualAndAmortizationEod> eodRepo,
            IJournalPostService journalPostService,
            IEocLogService eocLogService,
            ILoginService loginService,
            IEodStageService eodStage)
        {
            _logger = logger;
            _bookingRepo = bookingRepo;
            _productRepo = productRepo;
            _portfolioCategoryRepo = portfolioCategoryRepo;
            _eodRepo = eodRepo;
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
            // Stage tracking keys on the orchestrator's business date so the whole chain lines up,
            // even though accruals below are stamped with today's date.
            var businessDate = DateOnly.TryParse(model?.coreBankingDate, out var parsedDate)
                ? parsedDate
                : DateOnly.FromDateTime(DateTime.Now);

            var startedAt = DateTime.UtcNow;

            _logger.LogInformation(
                "Interest Engine started — RunId: {RunId}, Date: {Date}, RequestPayload: {Payload}",
                model.eocRunId, businessDate, LogObjectFactory.SafeSerialize(model));

            await PublishLog(model, "Initiated",
                $"Interest Engine started for date {businessDate} (RunId {model.eocRunId}).",
                hasEnded: false, success: 0, failed: 0, isSuccess: true,
                logObjects: new List<LogObject> { LogObjectFactory.RequestPayload(model) });

            try
            {
                // ── 0. Record stage start and gate on the previous stage (Settlement + EIR) ──
                await _eodStage.BeginStageAsync(EodStage.InterestEngine, model, businessDate);
                var dependency = await _eodStage.CheckDependenciesAsync(EodStage.InterestEngine, businessDate);
                if (!dependency.CanRun)
                {
                    _logger.LogWarning(
                        "Interest Engine blocked — {Message}, RunId: {RunId}", dependency.Message, model.eocRunId);
                    await _eodStage.CompleteStageAsync(EodStage.InterestEngine, model, businessDate,
                        EodStageOutcome.Blocked(dependency.Message));
                    await PublishLog(model, "Blocked",
                        $"Interest Engine cannot run for {businessDate} — {dependency.Message}",
                        hasEnded: true, success: 0, failed: 0, isSuccess: false);
                    return;
                }

                var today = DateOnly.FromDateTime(DateTime.UtcNow);

                // ── 1. Load all eligible long interest-bearing settled holdings ─
                var allBookings = await _bookingRepo.GetAsync(b =>
                    b.FaceValue > 0 &&
                    b.ProductType == ProductType.InterestBearing &&
                    b.SettlementStatus == SettlementStatus.Settled &&
                    b.BookingTransactionType != BookingTransactionType.Sell &&
                    !b.Deleted);

                if (!allBookings.Any())
                {
                    await _eodStage.CompleteStageAsync(EodStage.InterestEngine, model, businessDate,
                        EodStageOutcome.NoRecord("No eligible interest-bearing holdings found."));
                    await PublishLog(model, "NoRecord",
                        "No eligible interest-bearing holdings found.",
                        hasEnded: true, success: 0, failed: 0, isSuccess: true);
                    return;
                }

                // ── 2. Idempotency: skip bookings already processed today ────────
                var allBookingIds = allBookings.Select(b => b.Id).ToList();
                var processedToday = await _eodRepo.GetAsync(r =>
                    r.AccrualDate == today &&
                    allBookingIds.Contains(r.SecurityBookingId));
                var processedIds = processedToday.Select(r => r.SecurityBookingId).ToHashSet();

                var pending = allBookings.Where(b => !processedIds.Contains(b.Id)).ToList();

                if (!pending.Any())
                {
                    _logger.LogInformation(
                        "Interest Engine: all eligible holdings already processed for {Date} — RunId: {RunId}",
                        today, model.eocRunId);
                    await _eodStage.CompleteStageAsync(EodStage.InterestEngine, model, businessDate,
                        EodStageOutcome.NoRecord($"All eligible holdings already processed for {today}."));
                    await PublishLog(model, "NoRecord",
                        $"All eligible holdings already processed for {today}.",
                        hasEnded: true, success: 0, failed: 0, isSuccess: true);
                    return;
                }

                // ── 3. Pre-load products ─────────────────────────────────────────
                var productIds = pending.Select(b => b.ProductId).Distinct().ToList();
                var products = (await _productRepo.GetAsync(p => productIds.Contains(p.Id)))
                    .ToDictionary(p => p.Id, p => p);

                // Preload GL mappings ONCE so the parallel loop below does no per-booking DB query — the
                // shared EF DbContext is not thread-safe. Keyed on (Category, Sub_Category), exactly as
                // PortfolioCategoryResolver.ResolveAsync matches.
                var glByKey = ((await _portfolioCategoryRepo.GetAsync(c => !c.Deleted)) ?? new List<PortfolioCategory>())
                    .GroupBy(c => (c.Category, c.Sub_Category))
                    .ToDictionary(g => g.Key, g => g.First());

                // ── 4. Get auth token once ───────────────────────────────────────
                // Breadcrumbs bracket the external auth call: if the log shows "requesting system-user
                // token" but never "token obtained", the engine is blocked on the auth service
                // (AUTH_SERVICE_API_URL). If it shows "token obtained" but no per-holding "processed"
                // lines follow, it is blocked on the first journal post (CAMS_POST_JOURNAL_API_URL).
                // Either external call uses the default 100s HttpClient timeout before it throws.
                _logger.LogInformation(
                    "Interest Engine: {Count} holding(s) to process for {Date}; requesting system-user token " +
                    "from the auth service — RunId: {RunId}", pending.Count, today, model.eocRunId);

                // Bounded so a hung/unreachable auth service fails fast with a terminal "Failed"
                // instead of sitting in "Processing" on the 100s HttpClient default.
                var loginTask = _loginService.SystemUserLogin(model);
                if (await Task.WhenAny(loginTask, Task.Delay(TimeSpan.FromSeconds(AuthTimeoutSeconds))) != loginTask)
                    throw new TimeoutException(
                        $"System-user login did not respond within {AuthTimeoutSeconds}s — the auth service " +
                        "(AUTH_SERVICE_API_URL) is unreachable or slow from this environment.");
                var token = await loginTask;

                _logger.LogInformation(
                    "Interest Engine: system-user token obtained; beginning journal posting for {Count} holding(s) " +
                    "— RunId: {RunId}", pending.Count, model.eocRunId);
                var eodUser = Environment.GetEnvironmentVariable(EnvNames.EodUser) ?? "SYSTEM";

                // ── 5. Process each holding ──────────────────────────────────────
                int successCount = 0, failedCount = 0;
                // Thread-safe collections — the loop below runs holdings in parallel.
                var bookingsToUpdate = new ConcurrentBag<SecurityBooking>();
                var eodRecordsToInsert = new ConcurrentBag<CouponAccrualAndAmortizationEod>();
                var logObjects = new ConcurrentBag<LogObject>();

                // Post each holding's journals with BOUNDED concurrency: the accrual/amortization posts are
                // HTTP-bound, so overlapping them (degree = InterestEngineMaxParallelism) cuts wall-clock.
                // The accrual math, per-booking audit rows, and Processed/Failed accounting are unchanged;
                // only the transport is parallelized. No DB access happens inside — products and GL mappings
                // are preloaded — so the shared DbContext is never touched concurrently.
                await Parallel.ForEachAsync(pending,
                    new ParallelOptions { MaxDegreeOfParallelism = InterestEngineMaxParallelism },
                    async (booking, ct) =>
                    {
                        try
                        {
                            if (!products.TryGetValue(booking.ProductId, out var product))
                            {
                                _logger.LogWarning(
                                    "Interest Engine: product not found for BookingId: {BookingId} — skipped",
                                    booking.Id);
                                logObjects.Add(BuildFailureLog(booking, null, "Product Lookup",
                                    $"Product {booking.ProductId} not found for the booking."));
                                Interlocked.Increment(ref failedCount);
                                return;
                            }
                            booking.Currency = product.Currency;

                            // In-memory GL resolve (no DB) — mirrors PortfolioCategoryResolver.ResolveAsync.
                            var subCategory = product.InterestBearingInstrumentType
                                ?? PortfolioCategoryResolver.ParseSubCategory(product.InstrumentName);
                            PortfolioCategory? glMapping = null;
                            if (subCategory.HasValue)
                                glByKey.TryGetValue((booking.Portfolio_Type_Category, subCategory.Value), out glMapping);
                            if (glMapping == null)
                            {
                                var reason =
                                    $"No PortfolioCategory GL mapping for Category '{booking.Portfolio_Type_Category}' " +
                                    $"/ Instrument '{product.InstrumentName}'.";
                                _logger.LogWarning(
                                    "Interest Engine: {Reason} BookingId: {BookingId} — skipped",
                                    reason, booking.Id);
                                logObjects.Add(BuildFailureLog(booking, product, "GL Mapping Resolution", reason));
                                Interlocked.Increment(ref failedCount);
                                return;
                            }

                            // Coupon Receivable is the asset account being recognised — no fallback.
                            // Interest Income falls back to the P&L account when not explicitly configured,
                            // mirroring AccountEntry.Amortised.Accrual.cs, so the engine is not blocked by GL
                            // mappings that pre-date the InterestIncomeAccount column.
                            var interestIncomeAccount = ResolveInterestIncomeAccount(glMapping);
                            if (string.IsNullOrWhiteSpace(glMapping.CouponRecievableAccount) ||
                                string.IsNullOrWhiteSpace(interestIncomeAccount))
                            {
                                var reason = string.IsNullOrWhiteSpace(glMapping.CouponRecievableAccount)
                                    ? "CouponReceivableAccount not configured on the GL mapping."
                                    : "Neither InterestIncomeAccount nor PorLAccount is configured on the GL mapping.";
                                _logger.LogWarning(
                                    "Interest Engine: {Reason} BookingId: {BookingId} — skipped",
                                    reason, booking.Id);
                                logObjects.Add(BuildFailureLog(booking, product, "GL Account Configuration", reason));
                                Interlocked.Increment(ref failedCount);
                                return;
                            }

                            // ── Compute daily amounts ────────────────────────────────
                            var dayFraction = GetDayFraction(product.CountBasis, today.Year);
                            var openingBV = booking.BookValue != 0 ? booking.BookValue : booking.Consideration;

                            // Sanity guard — refuse to amortise an implausible book value. A booking seeded
                            // with garbage (~₦1e17) would otherwise post a trillion-naira EIR/amortisation
                            // journal into the GL (garbage in → garbage out) and poison the EOD snapshot.
                            // Skip-and-flag instead so the bad holding is surfaced, not silently accrued.
                            if (Math.Abs(openingBV) > MaxPlausibleBookValue)
                            {
                                var reason =
                                    $"Opening book value {openingBV:N2} exceeds the plausibility ceiling " +
                                    $"({MaxPlausibleBookValue:N0}) — corrupt book-value data. Skipped: not " +
                                    "amortised and no journal posted, to avoid contaminating the GL.";
                                _logger.LogError(
                                    "Interest Engine: {Reason} BookingId: {BookingId}, RunId: {RunId}",
                                    reason, booking.Id, model.eocRunId);
                                logObjects.Add(BuildFailureLog(booking, product, "Book Value Sanity Check", reason));
                                Interlocked.Increment(ref failedCount);
                                return;
                            }

                            // CouponRate is stored as a percentage (e.g. 10 for 10%) — divide by 100.
                            var couponRate = (product.CouponRate ?? (decimal?)booking.CouponRate) ?? 0m;
                            var dailyCouponAccrual =
                                Math.Round(booking.FaceValue * (couponRate / 100m) * dayFraction, 2);

                            // PortfolioEIR is stored as a decimal fraction (e.g. 0.08 for 8%).
                            // If not yet computed, treat as at-par: EIR interest = coupon, amortization = 0.
                            decimal dailyEirInterest;
                            decimal dailyAmortization;

                            if (booking.PortfolioEIR > 0)
                            {
                                dailyEirInterest =
                                    Math.Round(openingBV * booking.PortfolioEIR * dayFraction, 2);
                                dailyAmortization =
                                    Math.Round(dailyEirInterest - dailyCouponAccrual, 2);
                            }
                            else
                            {
                                dailyEirInterest = dailyCouponAccrual;
                                dailyAmortization = 0m;
                            }

                            var closingBV = openingBV + dailyAmortization;

                            // True-up on the maturity date: "At maturity: Book Value = Face Value.
                            // Always." (PRD). The formula-driven amortization converges toward Face
                            // Value but can leave a few cents of rounding drift over the life of the
                            // bond — the final day's amortization absorbs whatever remains so the
                            // Maturity Engine redeems against an exact, not approximate, book value.
                            if (today >= product.MaturityDate)
                            {
                                dailyAmortization = booking.FaceValue - openingBV;
                                closingBV = booking.FaceValue;
                                dailyEirInterest = dailyCouponAccrual + dailyAmortization;
                            }

                            if (dailyCouponAccrual < MinAmortizationThreshold)
                            {
                                _logger.LogInformation(
                                    "Interest Engine: DailyCouponAccrual {Amount} below threshold for " +
                                    "BookingId: {BookingId} — inserting zero record, no journal posted",
                                    dailyCouponAccrual, booking.Id);

                                eodRecordsToInsert.Add(BuildEodRecord(
                                    booking, today, openingBV, dailyCouponAccrual,
                                    dailyEirInterest, dailyAmortization, closingBV,
                                    couponAccrualJournalRequest: null,
                                    couponAccrualJournalResponse: null,
                                    amortizationJournalPosted: false,
                                    amortizationJournalRequest: null,
                                    amortizationJournalResponse: null,
                                    eodUser, model));

                                logObjects.Add(BuildProcessedLog(booking, product, "Coupon Accrual (below threshold)",
                                    "Skipped", dailyCouponAccrual, null, null));
                                Interlocked.Increment(ref successCount);
                                return;
                            }

                            // ── Post journals and capture serialized payloads ────────
                            var payloads = await PostInterestEngineJournal(
                                glMapping, interestIncomeAccount, booking, product, today,
                                dailyCouponAccrual, dailyAmortization,
                                eodUser, model, token.access);

                            // ── Update booking state ─────────────────────────────────
                            booking.AccruedInterest += dailyCouponAccrual;
                            booking.BookValue = closingBV;
                            booking.Discount_Premium += dailyAmortization;
                            bookingsToUpdate.Add(booking);

                            // ── Record EOD row ───────────────────────────────────────
                            eodRecordsToInsert.Add(BuildEodRecord(
                                booking, today, openingBV, dailyCouponAccrual,
                                dailyEirInterest, dailyAmortization, closingBV,
                                payloads.CouponRequest, payloads.CouponResponse,
                                payloads.AmortizationPosted,
                                payloads.AmortizationRequest, payloads.AmortizationResponse,
                                eodUser, model));

                            logObjects.Add(BuildProcessedLog(booking, product, "Coupon Accrual / Amortization",
                                "Processed", dailyCouponAccrual,
                                payloads.CouponRequest, payloads.CouponResponse));

                            _logger.LogInformation(
                                "Interest Engine: processed BookingId: {BookingId}, " +
                                "CouponAccrual: {Coupon:N4}, EirInterest: {Eir:N4}, " +
                                "Amortization: {Amort:N4}, ClosingBV: {BV:N4}, RunId: {RunId}",
                                booking.Id, dailyCouponAccrual, dailyEirInterest,
                                dailyAmortization, closingBV, model.eocRunId);

                            Interlocked.Increment(ref successCount);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogError(ex,
                                "Interest Engine: error for BookingId: {BookingId}, RunId: {RunId}",
                                booking.Id, model.eocRunId);
                            products.TryGetValue(booking.ProductId, out var failedProduct);
                            logObjects.Add(BuildFailureLog(booking, failedProduct, "Journal Posting", ex.Message));
                            Interlocked.Increment(ref failedCount);
                        }
                    });

                // ── 6. Persist all changes ────────────────────────────────────────
                if (!bookingsToUpdate.IsEmpty)
                    await _bookingRepo.UpdateRangeAsync(bookingsToUpdate.ToList());

                if (!eodRecordsToInsert.IsEmpty)
                    await _eodRepo.AddManyAsync(eodRecordsToInsert.ToList());

                // ── 7. Build the completion picture (mirrors SettlementProcessor.LogBatchCompletion) ──
                var duration = DateTime.UtcNow - startedAt;
                var failedLogs = logObjects.Where(l => l.recordStatus == "Failed").ToList();
                var journalsPosted = logObjects.Count(l =>
                    l.recordStatus == "Processed" && !string.IsNullOrEmpty(l.journalRequest));

                // Structured multi-line summary so a run's outcome is legible at a glance in the app log.
                _logger.LogInformation(
                    "═══ Interest Engine COMPLETED ═══\n" +
                    "  RunId:            {RunId}\n" +
                    "  BusinessDate:     {BusinessDate}\n" +
                    "  Duration:         {Duration:F1}s\n" +
                    "  Eligible:         {Eligible}\n" +
                    "  Processed:        {Processed}\n" +
                    "  Failed:           {Failed}\n" +
                    "  Journals Posted:  {Journals}\n" +
                    "  Status:           {Status}",
                    model.eocRunId, businessDate, duration.TotalSeconds,
                    pending.Count, successCount, failedCount, journalsPosted,
                    failedCount == 0 ? "SUCCESS" : "COMPLETED WITH ERRORS");

                await _eodStage.CompleteStageAsync(EodStage.InterestEngine, model, businessDate, new EodStageOutcome
                {
                    Eligible = pending.Count,
                    Processed = successCount,
                    Failed = failedCount,
                    Details = $"Interest Engine processed {successCount} holding(s), {failedCount} failed."
                });

                // Aggregate every failed booking's reason so the activity log spells out WHY the run
                // failed instead of publishing an empty Log Object — exactly like Trade Settlement.
                var errorSummary = failedLogs.Any()
                    ? string.Join(" | ", failedLogs
                        .Select(l => $"{l.securityCode}/{l.bookingId}: {l.processingStep} — {l.reasonForFailure}")
                        .Distinct()
                        .Take(20))
                    : null;

                var firstFailure = failedLogs.FirstOrDefault();
                var completionMessage =
                    $"Interest Engine completed. Processed:{successCount}, Failed:{failedCount} of {pending.Count} eligible holding(s). Journals posted:{journalsPosted}."
                    + (firstFailure != null
                        ? $" First failure: {firstFailure.securityCode}/{firstFailure.bookingId} — {firstFailure.processingStep}: {firstFailure.reasonForFailure}"
                        : "");

                // Publish only the (bounded) FAILURE log objects — exactly like Trade Settlement.
                // Sending a LogObject per processed record, each carrying the serialized journal
                // request+response, produced a multi-MB payload for hundreds of holdings that the
                // EOC transport could not deliver — so NO terminal log was published and the stage
                // hung in "Processing". The full per-record detail (incl. journal payloads) is
                // already persisted in the CouponAccrualAndAmortizationEods table.
                await PublishLog(model,
                    failedCount == 0 ? "Successful" : "PartialFailure",
                    completionMessage,
                    hasEnded: true, success: successCount, failed: failedCount,
                    isSuccess: failedCount == 0,
                    logObjects: failedLogs.Take(500).ToList(), errors: errorSummary);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Interest Engine failed — RunId: {RunId}, Date: {Date}",
                    model.eocRunId, model.coreBankingDate);

                await _eodStage.CompleteStageAsync(EodStage.InterestEngine, model, businessDate,
                    EodStageOutcome.Failure(ex.Message));

                await PublishLog(model, "Failed",
                    $"Interest Engine failed: {ex.Message}",
                    hasEnded: true, success: 0, failed: 1, isSuccess: false);
            }
        }

        // ════════════════════════════════════════════════════════════════════════
        // JOURNAL POSTING
        // ════════════════════════════════════════════════════════════════════════

        private record JournalPayloads(
            string CouponRequest,
            string CouponResponse,
            bool AmortizationPosted,
            string? AmortizationRequest,
            string? AmortizationResponse);

        private async Task<JournalPayloads> PostInterestEngineJournal(
            PortfolioCategory glMapping,
            string interestIncomeAccount,
            SecurityBooking booking,
            Product product,
            DateOnly valueDate,
            decimal dailyCouponAccrual,
            decimal dailyAmortization,
            string eodUser,
            EocRequestModel model,
            string accessToken)
        {
            // ── Journal 1: Coupon Accrual ────────────────────────────────────────
            // DR Coupon Receivable (asset recognised)
            // CR Interest Income   (income recognised)
            var couponJournal = new JournalPostModel
            {
                requestId = Guid.NewGuid().ToString(),
                currencyCode = booking.Currency ?? "NGN",
                reconciliationRemarks =
                    $"Coupon Accrual — {product.InstrumentName} — {valueDate:yyyy-MM-dd}",
                transactionCategory = TransactionCategory.SI,
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                valueDate = valueDate,
                ChannelId = "INTEREST_ENGINE_COUPON",
                approvedBy = eodUser,
                postedBy = eodUser,
                InitiatedBy = eodUser,
                InitiatedByBranchCode = model.ResolveJournalBranchCode(),
                PostedByBranchCode = model.ResolveJournalBranchCode(),
                ApprovedByBranchCode = model.ResolveJournalBranchCode(),
            };

            couponJournal.AddDebitEntry(new Debitentry
            {
                debitAccountNumber = glMapping.CouponRecievableAccount,
                debitAmount = dailyCouponAccrual,
                debitNarration =
                    $"Accrued Coupon Receivable — {product.InstrumentName} — {valueDate:yyyy-MM-dd}"
            });
            couponJournal.AddCreditEntry(new Creditentry
            {
                creditAccountNumber = interestIncomeAccount,
                creditAmount = dailyCouponAccrual,
                creditNarration =
                    $"Coupon Interest Income — {product.InstrumentName} — {valueDate:yyyy-MM-dd}"
            });

            ValidateBalance(couponJournal, "Coupon Accrual", booking.Id);

            var couponRequestJson = JsonConvert.SerializeObject(couponJournal);
            var couponResult = await _journalPostService.PostJournal(couponJournal, null, accessToken);
            var couponResponseJson = JsonConvert.SerializeObject(couponResult);

            _logger.LogInformation(
                "Interest Engine: coupon accrual journal posted — BookingId: {BookingId}, " +
                "Amount: {Amount:N4}, Ref: {Ref}, RunId: {RunId}",
                booking.Id, dailyCouponAccrual,
                couponResult.value?.transactionId, model.eocRunId);

            // ── Journal 2: Amortization / Accretion (only if material) ───────────
            var absAmort = Math.Abs(dailyAmortization);
            if (absAmort < MinAmortizationThreshold)
            {
                return new JournalPayloads(
                    couponRequestJson, couponResponseJson,
                    AmortizationPosted: false,
                    AmortizationRequest: null, AmortizationResponse: null);
            }

            var isPremium = dailyAmortization < 0;

            var amortJournal = new JournalPostModel
            {
                requestId = Guid.NewGuid().ToString(),
                currencyCode = booking.Currency ?? "NGN",
                reconciliationRemarks = isPremium
                    ? $"Premium Amortization — {product.InstrumentName} — {valueDate:yyyy-MM-dd}"
                    : $"Discount Accretion — {product.InstrumentName} — {valueDate:yyyy-MM-dd}",
                transactionCategory = TransactionCategory.SI,
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                valueDate = valueDate,
                ChannelId = "INTEREST_ENGINE_AMORT",
                approvedBy = eodUser,
                postedBy = eodUser,
                InitiatedBy = eodUser,
                InitiatedByBranchCode = model.ResolveJournalBranchCode(),
                PostedByBranchCode = model.ResolveJournalBranchCode(),
                ApprovedByBranchCode = model.ResolveJournalBranchCode(),
            };

            if (isPremium)
            {
                // Premium amortization: cost of carry (EIR) is less than coupon income.
                // DR Interest Income Account  — reduces net income to the EIR amount
                // CR Premium Account          — reduces the premium balance on the B/S
                var premiumAccount = !string.IsNullOrWhiteSpace(glMapping.PremiumAccount)
                    ? glMapping.PremiumAccount
                    : glMapping.Discount_PremiumAccount;

                amortJournal.AddDebitEntry(new Debitentry
                {
                    debitAccountNumber = interestIncomeAccount,
                    debitAmount = absAmort,
                    debitNarration =
                        $"Premium Amortization — {product.InstrumentName} — {valueDate:yyyy-MM-dd}"
                });
                amortJournal.AddCreditEntry(new Creditentry
                {
                    creditAccountNumber = premiumAccount,
                    creditAmount = absAmort,
                    creditNarration =
                        $"Premium Ledger Reduction — {product.InstrumentName} — {valueDate:yyyy-MM-dd}"
                });
            }
            else
            {
                // Discount accretion: cost of carry (EIR) exceeds coupon income.
                // DR Discount Account         — reduces the discount balance on the B/S
                // CR Interest Income Account  — recognises additional income above coupon
                amortJournal.AddDebitEntry(new Debitentry
                {
                    debitAccountNumber = glMapping.Discount_PremiumAccount,
                    debitAmount = absAmort,
                    debitNarration =
                        $"Discount Accretion — {product.InstrumentName} — {valueDate:yyyy-MM-dd}"
                });
                amortJournal.AddCreditEntry(new Creditentry
                {
                    creditAccountNumber = interestIncomeAccount,
                    creditAmount = absAmort,
                    creditNarration =
                        $"Discount Accretion Income — {product.InstrumentName} — {valueDate:yyyy-MM-dd}"
                });
            }

            ValidateBalance(amortJournal,
                isPremium ? "Premium Amortization" : "Discount Accretion", booking.Id);

            var amortRequestJson = JsonConvert.SerializeObject(amortJournal);
            var amortResult = await _journalPostService.PostJournal(amortJournal, null, accessToken);
            var amortResponseJson = JsonConvert.SerializeObject(amortResult);

            _logger.LogInformation(
                "Interest Engine: {Type} journal posted — BookingId: {BookingId}, " +
                "Amount: {Amount:N4}, Ref: {Ref}, RunId: {RunId}",
                isPremium ? "premium amortization" : "discount accretion",
                booking.Id, absAmort,
                amortResult.value?.transactionId, model.eocRunId);

            return new JournalPayloads(
                couponRequestJson, couponResponseJson,
                AmortizationPosted: true,
                AmortizationRequest: amortRequestJson,
                AmortizationResponse: amortResponseJson);
        }

        // ════════════════════════════════════════════════════════════════════════
        // HELPERS
        // ════════════════════════════════════════════════════════════════════════

        private static CouponAccrualAndAmortizationEod BuildEodRecord(
            SecurityBooking booking,
            DateOnly today,
            decimal openingBV,
            decimal dailyCouponAccrual,
            decimal dailyEirInterest,
            decimal dailyAmortization,
            decimal closingBV,
            string? couponAccrualJournalRequest,
            string? couponAccrualJournalResponse,
            bool amortizationJournalPosted,
            string? amortizationJournalRequest,
            string? amortizationJournalResponse,
            string eodUser,
            EocRequestModel model)
        {
            return new CouponAccrualAndAmortizationEod
            {
                Id = Guid.NewGuid(),
                SecurityBookingId = booking.Id,
                AccrualDate = today,
                OpeningBookValue = openingBV,
                DailyCouponAccrual = dailyCouponAccrual,
                DailyEirInterest = dailyEirInterest,
                DailyAmortization = dailyAmortization,
                ClosingBookValue = closingBV,
                Currency = booking.Currency,
                CouponAccrualJournalRequest = couponAccrualJournalRequest,
                CouponAccrualJournalResponse = couponAccrualJournalResponse,
                AmortizationJournalPosted = amortizationJournalPosted,
                AmortizationJournalRequest = amortizationJournalRequest,
                AmortizationJournalResponse = amortizationJournalResponse,
                Created_By = eodUser,
                Created_By_Id = eodUser,
                Created_By_Branch = model.branchName ?? "SYSTEM",
                Created_By_BranchName = model.branchName ?? "SYSTEM",
                Created_At = DateTime.UtcNow,
                Updated_At = DateTime.UtcNow
            };
        }

        private static decimal GetDayFraction(CountBasis basis, int year)
        {
            return basis switch
            {
                CountBasis.Actual_Actual => 1m / (DateTime.IsLeapYear(year) ? 366m : 365m),
                CountBasis.Actual_365 => 1m / 365m,
                CountBasis.Thirty_360 => 1m / 360m,
                CountBasis.Actual_360 => 1m / 360m,
                _ => 1m / 365m
            };
        }

        //private async Task<PortfolioCategory?> ResolveGlMapping(SecurityBooking booking, Product product)
        //{
        //    var sanitized = product.InstrumentName?.Replace(" ", "_");
        //    if (string.IsNullOrEmpty(sanitized) ||
        //        !Enum.TryParse<Security_Category>(sanitized, out var subCategory))
        //        return null;

        //    var matches = await _portfolioCategoryRepo.GetAsync(c =>
        //        c.Category == booking.Portfolio_Type_Category &&
        //        c.Sub_Category == subCategory &&
        //        !c.Deleted);

        //    return matches.FirstOrDefault();
        //}

        private Task<PortfolioCategory?> ResolveGlMapping(SecurityBooking booking, Product product) =>
          PortfolioCategoryResolver.ResolveAsync(
              _portfolioCategoryRepo, booking.Portfolio_Type_Category,
              product.InterestBearingInstrumentType, product.InstrumentName);

        private static void ValidateBalance(JournalPostModel journal, string label, Guid bookingId)
        {
            var totalDebits = journal.debitEntries.Sum(d => d.debitAmount);
            var totalCredits = journal.creditEntries.Sum(c => c.creditAmount);
            if (Math.Abs(totalDebits - totalCredits) > BalanceTolerance)
                throw new ValidationException(
                    $"Interest Engine {label} journal does not balance for BookingId: {bookingId}. " +
                    $"DR: {totalDebits}, CR: {totalCredits}");
        }

        private async Task PublishLog(EocRequestModel model, string status, string message,
            bool hasEnded, int success, int failed, bool isSuccess,
            List<LogObject>? logObjects = null, string? errors = null)
        {
            // Publishing the activity log must NEVER break the engine, and a terminal (hasEnded)
            // log must reach the EOC system even if a payload/transport issue occurs — mirrors
            // SettlementProcessor.LogBatchCompletion (which wraps PublishEocActivityLog in try/catch).
            try
            {
                await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                {
                    RequestModel = model,
                    ActivityStatus = status,
                    LogMessage = message,
                    LogLevel = (isSuccess ? LogLevel.Information : LogLevel.Error).ToString(),
                    AuditLogToken = "Null",
                    ImpactedDatabaseTables = new List<string>
                        { "SecurityBookings", "CouponAccrualAndAmortizationEods" },
                    HasActivityRunEnded = hasEnded,
                    TotalSuccessful = success,
                    TotalFailed = failed,
                    IsSuccess = isSuccess,
                    Errors = errors,
                    LogObjects = logObjects ?? new List<LogObject>()
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Interest Engine: failed to publish EOC activity log (status {Status}) — RunId: {RunId}",
                    status, model.eocRunId);
            }
        }

        /// <summary>
        /// Interest Income posts to the configured InterestIncomeAccount, falling back to the
        /// P&amp;L account (PorLAccount) when it is not set — matching AccountEntry.Amortised.Accrual.cs.
        /// </summary>
        private static string? ResolveInterestIncomeAccount(PortfolioCategory glMapping) =>
            !string.IsNullOrWhiteSpace(glMapping.InterestIncomeAccount)
                ? glMapping.InterestIncomeAccount
                : glMapping.PorLAccount;

        private static LogObject BuildFailureLog(
            SecurityBooking booking, Product? product, string step, string reason) =>
            new LogObject
            {
                bookingId = booking.Id.ToString(),
                transactionId = booking.TransactionId,
                securityCode = booking.SecurityCode,
                instrumentName = product?.InstrumentName ?? booking.InstrumentName,
                accountNumber = booking.SecurityCode,
                processingStep = step,
                recordStatus = "Failed",
                reasonForFailure = reason
            };

        private static LogObject BuildProcessedLog(
            SecurityBooking booking, Product product, string step, string status,
            decimal amount, string? journalRequest, string? journalResponse) =>
            new LogObject
            {
                bookingId = booking.Id.ToString(),
                transactionId = booking.TransactionId,
                securityCode = booking.SecurityCode,
                instrumentName = product?.InstrumentName ?? booking.InstrumentName,
                accountNumber = booking.SecurityCode,
                processingStep = step,
                recordStatus = status,
                amount = amount,
                amountToAccrue = amount,
                journalRequest = journalRequest,
                journalResponse = journalResponse
            };
    }
}
*/





/*using Newtonsoft.Json;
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
using RetailCore_Securities_Management.Service.Util;
using System.ComponentModel.DataAnnotations;
using System.Globalization;

namespace Securities_Interest_Engine.Services
{
    /// <summary>
    /// Interest Engine EOD — EIR Interest, Coupon Accrual, and Amortization.
    ///
    /// For each settled long interest-bearing holding not yet processed today:
    ///   1. DailyCouponAccrual  = FaceValue × (CouponRate / 100) × DayFraction
    ///   2. DailyEirInterest    = OpeningBookValue × PortfolioEIR × DayFraction
    ///   3. DailyAmortization   = DailyEirInterest − DailyCouponAccrual
    ///      • Negative → Premium amortization (book value falls toward face value)
    ///      • Positive → Discount accretion  (book value rises toward face value)
    ///
    /// Journal 1 — Coupon Accrual:
    ///   DR CouponReceivableAccount, CR InterestIncomeAccount
    ///
    /// Journal 2 — Amortization (only if |DailyAmortization| ≥ 0.01):
    ///   Premium: DR InterestIncomeAccount, CR PremiumAccount (fallback: Discount_PremiumAccount)
    ///   Discount: DR Discount_PremiumAccount, CR InterestIncomeAccount
    ///
    /// Booking updates (persisted in bulk at the end):
    ///   AccruedInterest  += DailyCouponAccrual
    ///   BookValue         = OpeningBV + DailyAmortization
    ///   Discount_Premium += DailyAmortization
    ///
    /// EOD record inserted per booking into CouponAccrualAndAmortizationEods:
    ///   Stores all computed amounts plus serialized journal request/response payloads.
    ///   Idempotency: skip booking if a record already exists for SecurityBookingId + today.
    /// </summary>
    public class InterestEngineService : IInterestEngineService
    {
        private readonly ILogger<InterestEngineService> _logger;
        private readonly IGenericRepository<SecurityBooking> _bookingRepo;
        private readonly IGenericRepository<Product> _productRepo;
        private readonly IGenericRepository<PortfolioCategory> _portfolioCategoryRepo;
        private readonly IGenericRepository<CouponAccrualAndAmortizationEod> _eodRepo;
        private readonly IJournalPostService _journalPostService;
        private readonly IEocLogService _eocLogService;
        private readonly ILoginService _loginService;
        private readonly IEodStageService _eodStage;

        private const decimal BalanceTolerance = 0.000001m;
        private const decimal MinAmortizationThreshold = 0.01m;
        // A holding whose opening book value exceeds this is treated as corrupt data: it is NOT
        // amortised and NO journal is posted, so garbage (e.g. a booking seeded to ~₦1e17) cannot
        // contaminate the GL with a trillion-naira accrual. Mirrors the snapshot's plausibility guard.
        private const decimal MaxPlausibleBookValue = 100_000_000_000_000m; // ₦100 trillion
        // Max seconds to wait for the system-user auth token before failing the run fast.
        private const int AuthTimeoutSeconds = 45;

        private const string EligibleBookingsCountSql = @"
            SELECT COUNT(1)
            FROM ""SecurityBookings"" b
            WHERE b.""FaceValue"" > 0
              AND b.""ProductType"" = @ProductType
              AND b.""SettlementStatus"" = @SettlementStatus
              AND b.""BookingTransactionType"" <> @SellTransactionType
              AND b.""Deleted"" = FALSE;";

        private const string PendingBookingsSql = @"
            SELECT b.*
            FROM ""SecurityBookings"" b
            WHERE b.""FaceValue"" > 0
              AND b.""ProductType"" = @ProductType
              AND b.""SettlementStatus"" = @SettlementStatus
              AND b.""BookingTransactionType"" <> @SellTransactionType
              AND b.""Deleted"" = FALSE
              AND NOT EXISTS (
                  SELECT 1
                  FROM ""CouponAccrualAndAmortizationEods"" e
                  WHERE e.""SecurityBookingId"" = b.""Id""
                    AND e.""AccrualDate"" = @Today
                    AND e.""Deleted"" = FALSE
              );";

        private const string ProductsByIdsSql = @"
            SELECT *
            FROM ""Products""
            WHERE ""Id"" = ANY(@ProductIds)
              AND ""Deleted"" = FALSE;";

        private const string PortfolioCategoryByKeysSql = @"
            SELECT *
            FROM ""PortfolioCategories""
            WHERE ""Category"" = @Category
              AND ""Sub_Category"" = @SubCategory
              AND ""Deleted"" = FALSE
            LIMIT 1;";

        private const string UpdateBookingForInterestRunSql = @"
            UPDATE ""SecurityBookings""
            SET ""AccruedInterest"" = @AccruedInterest,
                ""BookValue"" = @BookValue,
                ""Discount_Premium"" = @DiscountPremium,
                ""Currency"" = @Currency,
                ""Updated_At"" = @UpdatedAt
            WHERE ""Id"" = @Id
              AND ""Deleted"" = FALSE;";

        private const string InsertEodRecordSql = @"
            INSERT INTO ""CouponAccrualAndAmortizationEods"" (
                ""Id"", ""SecurityBookingId"", ""AccrualDate"", ""OpeningBookValue"", ""DailyCouponAccrual"",
                ""DailyEirInterest"", ""DailyAmortization"", ""ClosingBookValue"", ""Currency"",
                ""CouponAccrualJournalRequest"", ""CouponAccrualJournalResponse"", ""AmortizationJournalPosted"",
                ""AmortizationJournalRequest"", ""AmortizationJournalResponse"", ""Created_By"", ""Created_By_Id"",
                ""Created_By_Branch"", ""Created_By_BranchName"", ""Created_At"", ""Updated_At"", ""Deleted""
            ) VALUES (
                @Id, @SecurityBookingId, @AccrualDate, @OpeningBookValue, @DailyCouponAccrual,
                @DailyEirInterest, @DailyAmortization, @ClosingBookValue, @Currency,
                @CouponAccrualJournalRequest, @CouponAccrualJournalResponse, @AmortizationJournalPosted,
                @AmortizationJournalRequest, @AmortizationJournalResponse, @CreatedBy, @CreatedById,
                @CreatedByBranch, @CreatedByBranchName, @CreatedAt, @UpdatedAt, FALSE
            );";

        public InterestEngineService(
            ILogger<InterestEngineService> logger,
            IGenericRepository<SecurityBooking> bookingRepo,
            IGenericRepository<Product> productRepo,
            IGenericRepository<PortfolioCategory> portfolioCategoryRepo,
            IGenericRepository<CouponAccrualAndAmortizationEod> eodRepo,
            IJournalPostService journalPostService,
            IEocLogService eocLogService,
            ILoginService loginService,
            IEodStageService eodStage)
        {
            _logger = logger;
            _bookingRepo = bookingRepo;
            _productRepo = productRepo;
            _portfolioCategoryRepo = portfolioCategoryRepo;
            _eodRepo = eodRepo;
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
            if (model == null)
                throw new ArgumentNullException(nameof(model));

            // Stage tracking keys on the orchestrator's business date so the whole chain lines up,
            // even though accruals below are stamped with today's date.
            var businessDate = DateOnly.TryParse(model.coreBankingDate, out var parsedDate)
                ? parsedDate
                : DateOnly.FromDateTime(DateTime.Now);

            var startedAt = DateTime.UtcNow;

            _logger.LogInformation(
                "Interest Engine started — RunId: {RunId}, Date: {Date}, RequestPayload: {Payload}",
                model.eocRunId, businessDate, LogObjectFactory.SafeSerialize(model));

            await PublishLog(model, "Initiated",
                $"Interest Engine started for date {businessDate} (RunId {model.eocRunId}).",
                hasEnded: false, success: 0, failed: 0, isSuccess: true,
                logObjects: new List<LogObject> { LogObjectFactory.RequestPayload(model) });

            try
            {
                // ── 0. Record stage start and gate on the previous stage (Settlement + EIR) ──
                await _eodStage.BeginStageAsync(EodStage.InterestEngine, model, businessDate);
                var dependency = await _eodStage.CheckDependenciesAsync(EodStage.InterestEngine, businessDate);
                if (!dependency.CanRun)
                {
                    _logger.LogWarning(
                        "Interest Engine blocked — {Message}, RunId: {RunId}", dependency.Message, model.eocRunId);
                    await _eodStage.CompleteStageAsync(EodStage.InterestEngine, model, businessDate,
                        EodStageOutcome.Blocked(dependency.Message));
                    await PublishLog(model, "Blocked",
                        $"Interest Engine cannot run for {businessDate} — {dependency.Message}",
                        hasEnded: true, success: 0, failed: 0, isSuccess: false);
                    return;
                }

                var today = DateOnly.FromDateTime(DateTime.UtcNow);

                // ── 1. Count all eligible long interest-bearing settled holdings ─
                var eligibleCount = await _bookingRepo.ExecuteScalarAsync<int>(
                    EligibleBookingsCountSql,
                    new
                    {
                        ProductType = (int)ProductType.InterestBearing,
                        SettlementStatus = (int)SettlementStatus.Settled,
                        SellTransactionType = (int)BookingTransactionType.Sell
                    });

                if (eligibleCount == 0)
                {
                    await _eodStage.CompleteStageAsync(EodStage.InterestEngine, model, businessDate,
                        EodStageOutcome.NoRecord("No eligible interest-bearing holdings found."));
                    await PublishLog(model, "NoRecord",
                        "No eligible interest-bearing holdings found.",
                        hasEnded: true, success: 0, failed: 0, isSuccess: true);
                    return;
                }

                // ── 2. Idempotency in SQL: load only bookings not processed today ─
                var pending = (await _bookingRepo.ExecuteSqlQueryAsync<SecurityBooking>(
                    PendingBookingsSql,
                    new
                    {
                        ProductType = (int)ProductType.InterestBearing,
                        SettlementStatus = (int)SettlementStatus.Settled,
                        SellTransactionType = (int)BookingTransactionType.Sell,
                        Today = today
                    })).ToList();

                if (!pending.Any())
                {
                    _logger.LogInformation(
                        "Interest Engine: all eligible holdings already processed for {Date} — RunId: {RunId}",
                        today, model.eocRunId);
                    await _eodStage.CompleteStageAsync(EodStage.InterestEngine, model, businessDate,
                        EodStageOutcome.NoRecord($"All eligible holdings already processed for {today}."));
                    await PublishLog(model, "NoRecord",
                        $"All eligible holdings already processed for {today}.",
                        hasEnded: true, success: 0, failed: 0, isSuccess: true);
                    return;
                }

                // ── 3. Pre-load products via SQL ─────────────────────────────────
                var productIds = pending.Select(b => b.ProductId).Distinct().ToList();
                var products = (await _productRepo.ExecuteSqlQueryAsync<Product>(
                    ProductsByIdsSql,
                    new { ProductIds = productIds.ToArray() }))
                    .ToDictionary(p => p.Id, p => p);

                // ── 4. Get auth token once ───────────────────────────────────────
                // Breadcrumbs bracket the external auth call: if the log shows "requesting system-user
                // token" but never "token obtained", the engine is blocked on the auth service
                // (AUTH_SERVICE_API_URL). If it shows "token obtained" but no per-holding "processed"
                // lines follow, it is blocked on the first journal post (CAMS_POST_JOURNAL_API_URL).
                // Either external call uses the default 100s HttpClient timeout before it throws.
                _logger.LogInformation(
                    "Interest Engine: {Count} holding(s) to process for {Date}; requesting system-user token " +
                    "from the auth service — RunId: {RunId}", pending.Count, today, model.eocRunId);

                // Bounded so a hung/unreachable auth service fails fast with a terminal "Failed"
                // instead of sitting in "Processing" on the 100s HttpClient default.
                var loginTask = _loginService.SystemUserLogin(model);
                if (await Task.WhenAny(loginTask, Task.Delay(TimeSpan.FromSeconds(AuthTimeoutSeconds))) != loginTask)
                    throw new TimeoutException(
                        $"System-user login did not respond within {AuthTimeoutSeconds}s — the auth service " +
                        "(AUTH_SERVICE_API_URL) is unreachable or slow from this environment.");
                var token = await loginTask;

                _logger.LogInformation(
                    "Interest Engine: system-user token obtained; beginning journal posting for {Count} holding(s) " +
                    "— RunId: {RunId}", pending.Count, model.eocRunId);
                var eodUser = Environment.GetEnvironmentVariable(EnvNames.EodUser) ?? "SYSTEM";

                // ── 5. Process each holding ──────────────────────────────────────
                int successCount = 0, failedCount = 0;
                var bookingsToUpdate = new List<SecurityBooking>();
                var eodRecordsToInsert = new List<CouponAccrualAndAmortizationEod>();
                var logObjects = new List<LogObject>();

                foreach (var booking in pending)
                {
                    try
                    {
                        if (!products.TryGetValue(booking.ProductId, out var product))
                        {
                            _logger.LogWarning(
                                "Interest Engine: product not found for BookingId: {BookingId} — skipped",
                                booking.Id);
                            logObjects.Add(BuildFailureLog(booking, null, "Product Lookup",
                                $"Product {booking.ProductId} not found for the booking."));
                            failedCount++;
                            continue;
                        }
                        booking.Currency = product.Currency;

                        var glMapping = await ResolveGlMapping(booking, product);
                        if (glMapping == null)
                        {
                            var reason =
                                $"No PortfolioCategory GL mapping for Category '{booking.Portfolio_Type_Category}' " +
                                $"/ Instrument '{product.InstrumentName}'.";
                            _logger.LogWarning(
                                "Interest Engine: {Reason} BookingId: {BookingId} — skipped",
                                reason, booking.Id);
                            logObjects.Add(BuildFailureLog(booking, product, "GL Mapping Resolution", reason));
                            failedCount++;
                            continue;
                        }

                        // Coupon Receivable is the asset account being recognised — no fallback.
                        // Interest Income falls back to the P&L account when not explicitly configured,
                        // mirroring AccountEntry.Amortised.Accrual.cs, so the engine is not blocked by GL
                        // mappings that pre-date the InterestIncomeAccount column.
                        var interestIncomeAccount = ResolveInterestIncomeAccount(glMapping);
                        if (string.IsNullOrWhiteSpace(glMapping.CouponRecievableAccount) ||
                            string.IsNullOrWhiteSpace(interestIncomeAccount))
                        {
                            var reason = string.IsNullOrWhiteSpace(glMapping.CouponRecievableAccount)
                                ? "CouponReceivableAccount not configured on the GL mapping."
                                : "Neither InterestIncomeAccount nor PorLAccount is configured on the GL mapping.";
                            _logger.LogWarning(
                                "Interest Engine: {Reason} BookingId: {BookingId} — skipped",
                                reason, booking.Id);
                            logObjects.Add(BuildFailureLog(booking, product, "GL Account Configuration", reason));
                            failedCount++;
                            continue;
                        }

                        // ── Compute daily amounts ────────────────────────────────
                        var dayFraction = GetDayFraction(product.CountBasis, today.Year);
                        var openingBV = booking.BookValue != 0 ? booking.BookValue : booking.Consideration;

                        // Sanity guard — refuse to amortise an implausible book value. A booking seeded
                        // with garbage (~₦1e17) would otherwise post a trillion-naira EIR/amortisation
                        // journal into the GL (garbage in → garbage out) and poison the EOD snapshot.
                        // Skip-and-flag instead so the bad holding is surfaced, not silently accrued.
                        if (Math.Abs(openingBV) > MaxPlausibleBookValue)
                        {
                            var reason =
                                $"Opening book value {openingBV:N2} exceeds the plausibility ceiling " +
                                $"({MaxPlausibleBookValue:N0}) — corrupt book-value data. Skipped: not " +
                                "amortised and no journal posted, to avoid contaminating the GL.";
                            _logger.LogError(
                                "Interest Engine: {Reason} BookingId: {BookingId}, RunId: {RunId}",
                                reason, booking.Id, model.eocRunId);
                            logObjects.Add(BuildFailureLog(booking, product, "Book Value Sanity Check", reason));
                            failedCount++;
                            continue;
                        }

                        // CouponRate is stored as a percentage (e.g. 10 for 10%) — divide by 100.
                        var couponRate = (product.CouponRate ?? (decimal?)booking.CouponRate) ?? 0m;
                        var dailyCouponAccrual =
                            Math.Round(booking.FaceValue * (couponRate / 100m) * dayFraction, 2);

                        // PortfolioEIR is stored as a decimal fraction (e.g. 0.08 for 8%).
                        // If not yet computed, treat as at-par: EIR interest = coupon, amortization = 0.
                        decimal dailyEirInterest;
                        decimal dailyAmortization;

                        if (booking.PortfolioEIR > 0)
                        {
                            dailyEirInterest =
                                Math.Round(openingBV * booking.PortfolioEIR * dayFraction, 2);
                            dailyAmortization =
                                Math.Round(dailyEirInterest - dailyCouponAccrual, 2);
                        }
                        else
                        {
                            dailyEirInterest = dailyCouponAccrual;
                            dailyAmortization = 0m;
                        }

                        var closingBV = openingBV + dailyAmortization;

                        // True-up on the maturity date: "At maturity: Book Value = Face Value.
                        // Always." (PRD). The formula-driven amortization converges toward Face
                        // Value but can leave a few cents of rounding drift over the life of the
                        // bond — the final day's amortization absorbs whatever remains so the
                        // Maturity Engine redeems against an exact, not approximate, book value.
                        if (today >= product.MaturityDate)
                        {
                            dailyAmortization = booking.FaceValue - openingBV;
                            closingBV = booking.FaceValue;
                            dailyEirInterest = dailyCouponAccrual + dailyAmortization;
                        }

                        if (dailyCouponAccrual < MinAmortizationThreshold)
                        {
                            _logger.LogInformation(
                                "Interest Engine: DailyCouponAccrual {Amount} below threshold for " +
                                "BookingId: {BookingId} — inserting zero record, no journal posted",
                                dailyCouponAccrual, booking.Id);

                            eodRecordsToInsert.Add(BuildEodRecord(
                                booking, today, openingBV, dailyCouponAccrual,
                                dailyEirInterest, dailyAmortization, closingBV,
                                couponAccrualJournalRequest: null,
                                couponAccrualJournalResponse: null,
                                amortizationJournalPosted: false,
                                amortizationJournalRequest: null,
                                amortizationJournalResponse: null,
                                eodUser, model));

                            logObjects.Add(BuildProcessedLog(booking, product, "Coupon Accrual (below threshold)",
                                "Skipped", dailyCouponAccrual, null, null));
                            successCount++;
                            continue;
                        }

                        // ── Post journals and capture serialized payloads ────────
                        var payloads = await PostInterestEngineJournal(
                            glMapping, interestIncomeAccount, booking, product, today,
                            dailyCouponAccrual, dailyAmortization,
                            eodUser, model, token.access);

                        // ── Update booking state ─────────────────────────────────
                        booking.AccruedInterest += dailyCouponAccrual;
                        booking.BookValue = closingBV;
                        booking.Discount_Premium += dailyAmortization;
                        bookingsToUpdate.Add(booking);

                        // ── Record EOD row ───────────────────────────────────────
                        eodRecordsToInsert.Add(BuildEodRecord(
                            booking, today, openingBV, dailyCouponAccrual,
                            dailyEirInterest, dailyAmortization, closingBV,
                            payloads.CouponRequest, payloads.CouponResponse,
                            payloads.AmortizationPosted,
                            payloads.AmortizationRequest, payloads.AmortizationResponse,
                            eodUser, model));

                        logObjects.Add(BuildProcessedLog(booking, product, "Coupon Accrual / Amortization",
                            "Processed", dailyCouponAccrual,
                            payloads.CouponRequest, payloads.CouponResponse));

                        _logger.LogInformation(
                            "Interest Engine: processed BookingId: {BookingId}, " +
                            "CouponAccrual: {Coupon:N4}, EirInterest: {Eir:N4}, " +
                            "Amortization: {Amort:N4}, ClosingBV: {BV:N4}, RunId: {RunId}",
                            booking.Id, dailyCouponAccrual, dailyEirInterest,
                            dailyAmortization, closingBV, model.eocRunId);

                        successCount++;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex,
                            "Interest Engine: error for BookingId: {BookingId}, RunId: {RunId}",
                            booking.Id, model.eocRunId);
                        products.TryGetValue(booking.ProductId, out var failedProduct);
                        logObjects.Add(BuildFailureLog(booking, failedProduct, "Journal Posting", ex.Message));
                        failedCount++;
                    }
                }

                // ── 6. Persist all changes ────────────────────────────────────────
                if (bookingsToUpdate.Any())
                {
                    foreach (var booking in bookingsToUpdate)
                    {
                        await _bookingRepo.ExecuteSqlCommandAsync(UpdateBookingForInterestRunSql, new
                        {
                            booking.Id,
                            booking.AccruedInterest,
                            booking.BookValue,
                            DiscountPremium = booking.Discount_Premium,
                            booking.Currency,
                            UpdatedAt = DateTime.UtcNow
                        });
                    }
                }

                if (eodRecordsToInsert.Any())
                {
                    foreach (var record in eodRecordsToInsert)
                    {
                        await _eodRepo.ExecuteSqlCommandAsync(InsertEodRecordSql, new
                        {
                            record.Id,
                            record.SecurityBookingId,
                            record.AccrualDate,
                            record.OpeningBookValue,
                            record.DailyCouponAccrual,
                            record.DailyEirInterest,
                            record.DailyAmortization,
                            record.ClosingBookValue,
                            record.Currency,
                            record.CouponAccrualJournalRequest,
                            record.CouponAccrualJournalResponse,
                            record.AmortizationJournalPosted,
                            record.AmortizationJournalRequest,
                            record.AmortizationJournalResponse,
                            CreatedBy = record.Created_By,
                            CreatedById = record.Created_By_Id,
                            CreatedByBranch = record.Created_By_Branch,
                            CreatedByBranchName = record.Created_By_BranchName,
                            record.Created_At,
                            record.Updated_At
                        });
                    }
                }

                // ── 7. Build the completion picture (mirrors SettlementProcessor.LogBatchCompletion) ──
                var duration = DateTime.UtcNow - startedAt;
                var failedLogs = logObjects.Where(l => l.recordStatus == "Failed").ToList();
                var journalsPosted = logObjects.Count(l =>
                    l.recordStatus == "Processed" && !string.IsNullOrEmpty(l.journalRequest));

                // Structured multi-line summary so a run's outcome is legible at a glance in the app log.
                _logger.LogInformation(
                    "═══ Interest Engine COMPLETED ═══\n" +
                    "  RunId:            {RunId}\n" +
                    "  BusinessDate:     {BusinessDate}\n" +
                    "  Duration:         {Duration:F1}s\n" +
                    "  Eligible:         {Eligible}\n" +
                    "  Processed:        {Processed}\n" +
                    "  Failed:           {Failed}\n" +
                    "  Journals Posted:  {Journals}\n" +
                    "  Status:           {Status}",
                    model.eocRunId, businessDate, duration.TotalSeconds,
                    pending.Count, successCount, failedCount, journalsPosted,
                    failedCount == 0 ? "SUCCESS" : "COMPLETED WITH ERRORS");

                await _eodStage.CompleteStageAsync(EodStage.InterestEngine, model, businessDate, new EodStageOutcome
                {
                    Eligible = pending.Count,
                    Processed = successCount,
                    Failed = failedCount,
                    Details = $"Interest Engine processed {successCount} holding(s), {failedCount} failed."
                });

                // Aggregate every failed booking's reason so the activity log spells out WHY the run
                // failed instead of publishing an empty Log Object — exactly like Trade Settlement.
                var errorSummary = failedLogs.Any()
                    ? string.Join(" | ", failedLogs
                        .Select(l => $"{l.securityCode}/{l.bookingId}: {l.processingStep} — {l.reasonForFailure}")
                        .Distinct()
                        .Take(20))
                    : null;

                var firstFailure = failedLogs.FirstOrDefault();
                var completionMessage =
                    $"Interest Engine completed. Processed:{successCount}, Failed:{failedCount} of {pending.Count} eligible holding(s). Journals posted:{journalsPosted}."
                    + (firstFailure != null
                        ? $" First failure: {firstFailure.securityCode}/{firstFailure.bookingId} — {firstFailure.processingStep}: {firstFailure.reasonForFailure}"
                        : "");

                // Publish only the (bounded) FAILURE log objects — exactly like Trade Settlement.
                // Sending a LogObject per processed record, each carrying the serialized journal
                // request+response, produced a multi-MB payload for hundreds of holdings that the
                // EOC transport could not deliver — so NO terminal log was published and the stage
                // hung in "Processing". The full per-record detail (incl. journal payloads) is
                // already persisted in the CouponAccrualAndAmortizationEods table.
                await PublishLog(model,
                    failedCount == 0 ? "Successful" : "PartialFailure",
                    completionMessage,
                    hasEnded: true, success: successCount, failed: failedCount,
                    isSuccess: failedCount == 0,
                    logObjects: failedLogs.Take(500).ToList(), errors: errorSummary);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Interest Engine failed — RunId: {RunId}, Date: {Date}",
                    model.eocRunId, model.coreBankingDate);

                await _eodStage.CompleteStageAsync(EodStage.InterestEngine, model, businessDate,
                    EodStageOutcome.Failure(ex.Message));

                await PublishLog(model, "Failed",
                    $"Interest Engine failed: {ex.Message}",
                    hasEnded: true, success: 0, failed: 1, isSuccess: false);
            }
        }

        // ════════════════════════════════════════════════════════════════════════
        // JOURNAL POSTING
        // ════════════════════════════════════════════════════════════════════════

        private record JournalPayloads(
            string CouponRequest,
            string CouponResponse,
            bool AmortizationPosted,
            string? AmortizationRequest,
            string? AmortizationResponse);

        private async Task<JournalPayloads> PostInterestEngineJournal(
            PortfolioCategory glMapping,
            string interestIncomeAccount,
            SecurityBooking booking,
            Product product,
            DateOnly valueDate,
            decimal dailyCouponAccrual,
            decimal dailyAmortization,
            string eodUser,
            EocRequestModel model,
            string accessToken)
        {
            // ── Journal 1: Coupon Accrual ────────────────────────────────────────
            // DR Coupon Receivable (asset recognised)
            // CR Interest Income   (income recognised)
            var couponJournal = new JournalPostModel
            {
                requestId = Guid.NewGuid().ToString(),
                currencyCode = booking.Currency ?? "NGN",
                reconciliationRemarks =
                    $"Coupon Accrual — {product.InstrumentName} — {valueDate:yyyy-MM-dd}",
                transactionCategory = TransactionCategory.SI,
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                valueDate = valueDate,
                ChannelId = "INTEREST_ENGINE_COUPON",
                approvedBy = eodUser,
                postedBy = eodUser,
                InitiatedBy = eodUser,
                InitiatedByBranchCode = model.ResolveJournalBranchCode(),
                PostedByBranchCode = model.ResolveJournalBranchCode(),
                ApprovedByBranchCode = model.ResolveJournalBranchCode(),
            };

            couponJournal.AddDebitEntry(new Debitentry
            {
                debitAccountNumber = glMapping.CouponRecievableAccount,
                debitAmount = dailyCouponAccrual,
                debitNarration =
                    $"Accrued Coupon Receivable — {product.InstrumentName} — {valueDate:yyyy-MM-dd}"
            });
            couponJournal.AddCreditEntry(new Creditentry
            {
                creditAccountNumber = interestIncomeAccount,
                creditAmount = dailyCouponAccrual,
                creditNarration =
                    $"Coupon Interest Income — {product.InstrumentName} — {valueDate:yyyy-MM-dd}"
            });

            ValidateBalance(couponJournal, "Coupon Accrual", booking.Id);

            var couponRequestJson = JsonConvert.SerializeObject(couponJournal);
            var couponResult = await _journalPostService.PostJournal(couponJournal, null, accessToken);
            var couponResponseJson = JsonConvert.SerializeObject(couponResult);

            _logger.LogInformation(
                "Interest Engine: coupon accrual journal posted — BookingId: {BookingId}, " +
                "Amount: {Amount:N4}, Ref: {Ref}, RunId: {RunId}",
                booking.Id, dailyCouponAccrual,
                couponResult.value?.transactionId, model.eocRunId);

            // ── Journal 2: Amortization / Accretion (only if material) ───────────
            var absAmort = Math.Abs(dailyAmortization);
            if (absAmort < MinAmortizationThreshold)
            {
                return new JournalPayloads(
                    couponRequestJson, couponResponseJson,
                    AmortizationPosted: false,
                    AmortizationRequest: null, AmortizationResponse: null);
            }

            var isPremium = dailyAmortization < 0;

            var amortJournal = new JournalPostModel
            {
                requestId = Guid.NewGuid().ToString(),
                currencyCode = booking.Currency ?? "NGN",
                reconciliationRemarks = isPremium
                    ? $"Premium Amortization — {product.InstrumentName} — {valueDate:yyyy-MM-dd}"
                    : $"Discount Accretion — {product.InstrumentName} — {valueDate:yyyy-MM-dd}",
                transactionCategory = TransactionCategory.SI,
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                valueDate = valueDate,
                ChannelId = "INTEREST_ENGINE_AMORT",
                approvedBy = eodUser,
                postedBy = eodUser,
                InitiatedBy = eodUser,
                InitiatedByBranchCode = model.ResolveJournalBranchCode(),
                PostedByBranchCode = model.ResolveJournalBranchCode(),
                ApprovedByBranchCode = model.ResolveJournalBranchCode(),
            };

            if (isPremium)
            {
                // Premium amortization: cost of carry (EIR) is less than coupon income.
                // DR Interest Income Account  — reduces net income to the EIR amount
                // CR Premium Account          — reduces the premium balance on the B/S
                var premiumAccount = !string.IsNullOrWhiteSpace(glMapping.PremiumAccount)
                    ? glMapping.PremiumAccount
                    : glMapping.Discount_PremiumAccount;

                amortJournal.AddDebitEntry(new Debitentry
                {
                    debitAccountNumber = interestIncomeAccount,
                    debitAmount = absAmort,
                    debitNarration =
                        $"Premium Amortization — {product.InstrumentName} — {valueDate:yyyy-MM-dd}"
                });
                amortJournal.AddCreditEntry(new Creditentry
                {
                    creditAccountNumber = premiumAccount,
                    creditAmount = absAmort,
                    creditNarration =
                        $"Premium Ledger Reduction — {product.InstrumentName} — {valueDate:yyyy-MM-dd}"
                });
            }
            else
            {
                // Discount accretion: cost of carry (EIR) exceeds coupon income.
                // DR Discount Account         — reduces the discount balance on the B/S
                // CR Interest Income Account  — recognises additional income above coupon
                amortJournal.AddDebitEntry(new Debitentry
                {
                    debitAccountNumber = glMapping.Discount_PremiumAccount,
                    debitAmount = absAmort,
                    debitNarration =
                        $"Discount Accretion — {product.InstrumentName} — {valueDate:yyyy-MM-dd}"
                });
                amortJournal.AddCreditEntry(new Creditentry
                {
                    creditAccountNumber = interestIncomeAccount,
                    creditAmount = absAmort,
                    creditNarration =
                        $"Discount Accretion Income — {product.InstrumentName} — {valueDate:yyyy-MM-dd}"
                });
            }

            ValidateBalance(amortJournal,
                isPremium ? "Premium Amortization" : "Discount Accretion", booking.Id);

            var amortRequestJson = JsonConvert.SerializeObject(amortJournal);
            var amortResult = await _journalPostService.PostJournal(amortJournal, null, accessToken);
            var amortResponseJson = JsonConvert.SerializeObject(amortResult);

            _logger.LogInformation(
                "Interest Engine: {Type} journal posted — BookingId: {BookingId}, " +
                "Amount: {Amount:N4}, Ref: {Ref}, RunId: {RunId}",
                isPremium ? "premium amortization" : "discount accretion",
                booking.Id, absAmort,
                amortResult.value?.transactionId, model.eocRunId);

            return new JournalPayloads(
                couponRequestJson, couponResponseJson,
                AmortizationPosted: true,
                AmortizationRequest: amortRequestJson,
                AmortizationResponse: amortResponseJson);
        }

        // ════════════════════════════════════════════════════════════════════════
        // HELPERS
        // ════════════════════════════════════════════════════════════════════════

        private static CouponAccrualAndAmortizationEod BuildEodRecord(
            SecurityBooking booking,
            DateOnly today,
            decimal openingBV,
            decimal dailyCouponAccrual,
            decimal dailyEirInterest,
            decimal dailyAmortization,
            decimal closingBV,
            string? couponAccrualJournalRequest,
            string? couponAccrualJournalResponse,
            bool amortizationJournalPosted,
            string? amortizationJournalRequest,
            string? amortizationJournalResponse,
            string eodUser,
            EocRequestModel model)
        {
            return new CouponAccrualAndAmortizationEod
            {
                Id = Guid.NewGuid(),
                SecurityBookingId = booking.Id,
                AccrualDate = today,
                OpeningBookValue = openingBV,
                DailyCouponAccrual = dailyCouponAccrual,
                DailyEirInterest = dailyEirInterest,
                DailyAmortization = dailyAmortization,
                ClosingBookValue = closingBV,
                Currency = booking.Currency,
                CouponAccrualJournalRequest = couponAccrualJournalRequest,
                CouponAccrualJournalResponse = couponAccrualJournalResponse,
                AmortizationJournalPosted = amortizationJournalPosted,
                AmortizationJournalRequest = amortizationJournalRequest,
                AmortizationJournalResponse = amortizationJournalResponse,
                Created_By = eodUser,
                Created_By_Id = eodUser,
                Created_By_Branch = model.branchName ?? "SYSTEM",
                Created_By_BranchName = model.branchName ?? "SYSTEM",
                Created_At = DateTime.UtcNow,
                Updated_At = DateTime.UtcNow
            };
        }

        private static decimal GetDayFraction(CountBasis basis, int year)
        {
            return basis switch
            {
                CountBasis.Actual_Actual => 1m / (DateTime.IsLeapYear(year) ? 366m : 365m),
                CountBasis.Actual_365 => 1m / 365m,
                CountBasis.Thirty_360 => 1m / 360m,
                CountBasis.Actual_360 => 1m / 360m,
                _ => 1m / 365m
            };
        }

        //private async Task<PortfolioCategory?> ResolveGlMapping(SecurityBooking booking, Product product)
        //{
        //    var sanitized = product.InstrumentName?.Replace(" ", "_");
        //    if (string.IsNullOrEmpty(sanitized) ||
        //        !Enum.TryParse<Security_Category>(sanitized, out var subCategory))
        //        return null;

        //    var matches = await _portfolioCategoryRepo.GetAsync(c =>
        //        c.Category == booking.Portfolio_Type_Category &&
        //        c.Sub_Category == subCategory &&
        //        !c.Deleted);

        //    return matches.FirstOrDefault();
        //}

        private async Task<PortfolioCategory?> ResolveGlMapping(SecurityBooking booking, Product product)
        {
            var resolvedSubCategory = product.InterestBearingInstrumentType
                ?? PortfolioCategoryResolver.ParseSubCategory(product.InstrumentName);
            if (resolvedSubCategory == null)
                return null;

            var matches = await _portfolioCategoryRepo.ExecuteSqlQueryAsync<PortfolioCategory>(
                PortfolioCategoryByKeysSql,
                new
                {
                    Category = (int)booking.Portfolio_Type_Category,
                    SubCategory = (int)resolvedSubCategory.Value
                });

            return matches.FirstOrDefault();
        }

        private static void ValidateBalance(JournalPostModel journal, string label, Guid bookingId)
        {
            var totalDebits = journal.debitEntries.Sum(d => d.debitAmount);
            var totalCredits = journal.creditEntries.Sum(c => c.creditAmount);
            if (Math.Abs(totalDebits - totalCredits) > BalanceTolerance)
                throw new ValidationException(
                    $"Interest Engine {label} journal does not balance for BookingId: {bookingId}. " +
                    $"DR: {totalDebits}, CR: {totalCredits}");
        }

        private async Task PublishLog(EocRequestModel model, string status, string message,
            bool hasEnded, int success, int failed, bool isSuccess,
            List<LogObject>? logObjects = null, string? errors = null)
        {
            // Publishing the activity log must NEVER break the engine, and a terminal (hasEnded)
            // log must reach the EOC system even if a payload/transport issue occurs — mirrors
            // SettlementProcessor.LogBatchCompletion (which wraps PublishEocActivityLog in try/catch).
            try
            {
                await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                {
                    RequestModel = model,
                    ActivityStatus = status,
                    LogMessage = message,
                    LogLevel = (isSuccess ? LogLevel.Information : LogLevel.Error).ToString(),
                    AuditLogToken = "Null",
                    ImpactedDatabaseTables = new List<string>
                        { "SecurityBookings", "CouponAccrualAndAmortizationEods" },
                    HasActivityRunEnded = hasEnded,
                    TotalSuccessful = success,
                    TotalFailed = failed,
                    IsSuccess = isSuccess,
                    Errors = errors,
                    LogObjects = logObjects ?? new List<LogObject>()
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Interest Engine: failed to publish EOC activity log (status {Status}) — RunId: {RunId}",
                    status, model.eocRunId);
            }
        }

        /// <summary>
        /// Interest Income posts to the configured InterestIncomeAccount, falling back to the
        /// P&amp;L account (PorLAccount) when it is not set — matching AccountEntry.Amortised.Accrual.cs.
        /// </summary>
        private static string? ResolveInterestIncomeAccount(PortfolioCategory glMapping) =>
            !string.IsNullOrWhiteSpace(glMapping.InterestIncomeAccount)
                ? glMapping.InterestIncomeAccount
                : glMapping.PorLAccount;

        private static LogObject BuildFailureLog(
            SecurityBooking booking, Product? product, string step, string reason) =>
            new LogObject
            {
                bookingId = booking.Id.ToString(),
                transactionId = booking.TransactionId,
                securityCode = booking.SecurityCode,
                instrumentName = product?.InstrumentName ?? booking.InstrumentName,
                accountNumber = booking.SecurityCode,
                processingStep = step,
                recordStatus = "Failed",
                reasonForFailure = reason
            };

        private static LogObject BuildProcessedLog(
            SecurityBooking booking, Product product, string step, string status,
            decimal amount, string? journalRequest, string? journalResponse) =>
            new LogObject
            {
                bookingId = booking.Id.ToString(),
                transactionId = booking.TransactionId,
                securityCode = booking.SecurityCode,
                instrumentName = product?.InstrumentName ?? booking.InstrumentName,
                accountNumber = booking.SecurityCode,
                processingStep = step,
                recordStatus = status,
                amount = amount,
                amountToAccrue = amount,
                journalRequest = journalRequest,
                journalResponse = journalResponse
            };
    }
}
*/