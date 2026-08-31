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
        // Max seconds to wait for the system-user auth token before failing the run fast.
        private const int AuthTimeoutSeconds = 45;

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
                const string eligibleBookingsQuery = @"
                    SELECT *
                                        FROM ""SecurityBookings""
                                        WHERE ""FaceValue"" > 0
                                            AND ""ProductType"" = @ProductType
                                            AND ""SettlementStatus"" = @SettlementStatus
                                            AND ""BookingTransactionType"" <> @SellTransactionType
                                            AND ""Deleted"" = FALSE;";

                var allBookings = (await _bookingRepo.ExecuteSqlQueryAsync<SecurityBooking>(
                    eligibleBookingsQuery,
                    new
                    {
                        ProductType = (int)ProductType.InterestBearing,
                        SettlementStatus = (int)SettlementStatus.Settled,
                        SellTransactionType = (int)BookingTransactionType.Sell
                    })).ToList();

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
                    await _bookingRepo.UpdateRangeAsync(bookingsToUpdate);

                if (eodRecordsToInsert.Any())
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