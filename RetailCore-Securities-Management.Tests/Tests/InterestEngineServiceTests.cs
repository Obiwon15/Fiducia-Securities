using Microsoft.Extensions.Logging;
using Moq;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.EocLogFeature;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using RetailCore_Securities_Management.Service.Features.EodStageFeature;
using RetailCore_Securities_Management.Service.Features.LoginFeature;
using Securities_Interest_Engine.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using Xunit;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// Unit tests for InterestEngineService.
    ///
    /// The engine keys every date decision on model.coreBankingDate (the orchestrator's business
    /// date). The single-day tests below pass "today" for it; the SEC-290 catch-up tests pin fixed
    /// historical dates (a Friday → Monday span) so weekend arithmetic is explicit and stable.
    ///
    /// CountBasis.Actual_365 is used throughout so the day-fraction is a fixed 1/365,
    /// keeping expected values exact instead of leap-year dependent.
    /// </summary>
    public class InterestEngineServiceTests
    {
        private const string SECURITY_CODE = "FGN-2028-12";
        private readonly Guid _productId = Guid.NewGuid();
        private readonly Guid _bookingId = Guid.NewGuid();
        private readonly DateOnly _today = DateOnly.FromDateTime(DateTime.UtcNow);

        private readonly Mock<IGenericRepository<SecurityBooking>> _bookingRepo = new();
        private readonly Mock<IGenericRepository<Product>> _productRepo = new();
        private readonly Mock<IGenericRepository<PortfolioCategory>> _glRepo = new();
        private readonly Mock<IGenericRepository<CouponAccrualAndAmortizationEod>> _eodRepo = new();
        private readonly Mock<IJournalPostService> _journalPostService = new();
        private readonly Mock<IEocLogService> _eocLogService = new();
        private readonly Mock<ILoginService> _loginService = new();
        private readonly Mock<IEodStageService> _eodStage = new();

        private readonly List<JournalPostModel> _capturedJournals = new();
        private readonly List<CouponAccrualAndAmortizationEod> _capturedEodRecords = new();
        private readonly List<EocActivityLogModel> _capturedLogs = new();

        private readonly InterestEngineService _service;

        public InterestEngineServiceTests()
        {
            _journalPostService
                .Setup(s => s.PostJournal(It.IsAny<JournalPostModel>(), It.IsAny<AppUser>(), It.IsAny<string>()))
                .Callback<JournalPostModel, AppUser, string>((j, _, __) => _capturedJournals.Add(j))
                .ReturnsAsync(new JournalPostResponse { value = new Value { transactionId = Guid.NewGuid().ToString() } });

            _loginService
                .Setup(s => s.SystemUserLogin(It.IsAny<EocRequestModel>()))
                .ReturnsAsync(new LoginResponse { access = "test-token" });

            _eodRepo
                .Setup(r => r.AddManyAsync(It.IsAny<List<CouponAccrualAndAmortizationEod>>()))
                .Callback<List<CouponAccrualAndAmortizationEod>>(recs => _capturedEodRecords.AddRange(recs))
                .ReturnsAsync(0);

            // Default: nothing processed yet today. Overridden per-test for idempotency scenario.
            _eodRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<CouponAccrualAndAmortizationEod, bool>>>()))
                .ReturnsAsync(new List<CouponAccrualAndAmortizationEod>());

            _bookingRepo
                .Setup(r => r.UpdateRangeAsync(It.IsAny<List<SecurityBooking>>()))
                .ReturnsAsync(0);

            _eocLogService
                .Setup(s => s.PublishEocActivityLog(It.IsAny<EocActivityLogModel>()))
                .Callback<EocActivityLogModel>(m => _capturedLogs.Add(m))
                .Returns(Task.CompletedTask);

            _eodStage
                .Setup(s => s.CheckDependenciesAsync(It.IsAny<EodStage>(), It.IsAny<DateOnly>()))
                .ReturnsAsync(new EodDependencyCheck { CanRun = true });

            _service = new InterestEngineService(
                Mock.Of<ILogger<InterestEngineService>>(),
                _bookingRepo.Object,
                _productRepo.Object,
                _glRepo.Object,
                _eodRepo.Object,
                _journalPostService.Object,
                _eocLogService.Object,
                _loginService.Object,
                _eodStage.Object);
        }

        // ════════════════════════════════════════════════════════════════
        // Premium amortization
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task PremiumBooking_PostsBothJournalsAndReducesBookValue()
        {
            var maturity = _today.AddYears(2);
            var booking = BuildBooking(faceValue: 10_000_000m, bookValue: 10_300_000m, portfolioEir: 0.10m);
            var product = BuildProduct(maturity, couponRate: 12m);
            WireCommon(booking, product, gl: BuildGlMapping());

            await _service.ProcessAsync(BuildRequest());

            Assert.Equal(2, _capturedJournals.Count); // coupon + premium amortization
            var couponJournal = _capturedJournals[0];
            AssertBalanced(couponJournal);
            Assert.Equal(3287.67m, couponJournal.debitEntries.Single().debitAmount);

            var amortJournal = _capturedJournals[1];
            AssertBalanced(amortJournal);
            // Premium: DR InterestIncomeAccount / CR PremiumAccount for |amortization|
            Assert.Equal("1005-INT-INCOME", amortJournal.debitEntries.Single().debitAccountNumber);
            Assert.Equal(465.75m, amortJournal.debitEntries.Single().debitAmount);
            Assert.Equal("1006-PREMIUM", amortJournal.creditEntries.Single().creditAccountNumber);

            Assert.Equal(10_299_534.25m, booking.BookValue);
            Assert.Equal(3287.67m, booking.AccruedInterest);

            var record = Assert.Single(_capturedEodRecords);
            Assert.Equal(-465.75m, record.DailyAmortization);
            Assert.True(record.AmortizationJournalPosted);
        }

        // ════════════════════════════════════════════════════════════════
        // Discount accretion
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task DiscountBooking_PostsBothJournalsAndIncreasesBookValue()
        {
            var maturity = _today.AddYears(2);
            var booking = BuildBooking(faceValue: 10_000_000m, bookValue: 9_700_000m, portfolioEir: 0.14m);
            var product = BuildProduct(maturity, couponRate: 12m);
            WireCommon(booking, product, gl: BuildGlMapping());

            await _service.ProcessAsync(BuildRequest());

            Assert.Equal(2, _capturedJournals.Count);
            var amortJournal = _capturedJournals[1];
            AssertBalanced(amortJournal);
            // Discount: DR Discount_PremiumAccount / CR InterestIncomeAccount for |amortization|
            Assert.Equal("1002-DISC-PREM", amortJournal.debitEntries.Single().debitAccountNumber);
            Assert.Equal(432.88m, amortJournal.debitEntries.Single().debitAmount);
            Assert.Equal("1005-INT-INCOME", amortJournal.creditEntries.Single().creditAccountNumber);

            Assert.Equal(9_700_432.88m, booking.BookValue);

            var record = Assert.Single(_capturedEodRecords);
            Assert.Equal(432.88m, record.DailyAmortization);
        }

        // ════════════════════════════════════════════════════════════════
        // Premium/discount remaining tracks the amortized book value and unwinds toward zero
        // (regression guard for the sign bug: it must NOT grow away from zero)
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task PremiumBooking_PremiumRemaining_UnwindsTowardZero_MatchingBookValue()
        {
            var maturity = _today.AddYears(2);
            // Premium bond bought at 103: BookValue 10,300,000, FaceValue 10,000,000 → premium 300,000.
            var booking = BuildBooking(faceValue: 10_000_000m, bookValue: 10_300_000m, portfolioEir: 0.10m);
            var product = BuildProduct(maturity, couponRate: 12m);
            WireCommon(booking, product, gl: BuildGlMapping());

            Assert.Equal(300_000m, booking.Discount_Premium); // seed: positive for a premium

            await _service.ProcessAsync(BuildRequest());

            // One day amortizes the book value down by 465.75 (10,300,000 → 10,299,534.25). The premium
            // remaining is DERIVED as BookValue − FaceValue, so it unwinds toward zero by the same amount.
            Assert.Equal(10_299_534.25m, booking.BookValue);
            Assert.Equal(299_534.25m, booking.Discount_Premium);
            Assert.Equal(booking.BookValue - booking.FaceValue, booking.Discount_Premium);
            Assert.True(booking.Discount_Premium > 0m, "a premium stays positive");
            Assert.True(booking.Discount_Premium < 300_000m, "premium must unwind TOWARD zero, not grow");
        }

        [Fact]
        public async Task DiscountBooking_DiscountRemaining_AccretesTowardZero_MatchingBookValue()
        {
            var maturity = _today.AddYears(2);
            // Discount bond bought at 97: BookValue 9,700,000, FaceValue 10,000,000 → discount −300,000.
            var booking = BuildBooking(faceValue: 10_000_000m, bookValue: 9_700_000m, portfolioEir: 0.14m);
            var product = BuildProduct(maturity, couponRate: 12m);
            WireCommon(booking, product, gl: BuildGlMapping());

            Assert.Equal(-300_000m, booking.Discount_Premium); // seed: negative for a discount

            await _service.ProcessAsync(BuildRequest());

            // One day accretes the book value up by 432.88 (9,700,000 → 9,700,432.88). The discount
            // remaining is DERIVED as BookValue − FaceValue, so it accretes toward zero from below.
            Assert.Equal(9_700_432.88m, booking.BookValue);
            Assert.Equal(-299_567.12m, booking.Discount_Premium);
            Assert.Equal(booking.BookValue - booking.FaceValue, booking.Discount_Premium);
            Assert.True(booking.Discount_Premium < 0m, "a discount stays negative");
            Assert.True(booking.Discount_Premium > -300_000m, "discount must accrete TOWARD zero, not grow");
        }

        // ════════════════════════════════════════════════════════════════
        // No EIR computed yet — at-par treatment, coupon-only journal
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task ZeroPortfolioEir_TreatsAsAtPar_PostsOnlyCouponJournal()
        {
            var maturity = _today.AddYears(2);
            var booking = BuildBooking(faceValue: 10_000_000m, bookValue: 10_000_000m, portfolioEir: 0m);
            var product = BuildProduct(maturity, couponRate: 12m);
            WireCommon(booking, product, gl: BuildGlMapping());

            await _service.ProcessAsync(BuildRequest());

            Assert.Single(_capturedJournals); // coupon only, no amortization journal
            Assert.Equal(10_000_000m, booking.BookValue); // unchanged — zero amortization

            var record = Assert.Single(_capturedEodRecords);
            Assert.Equal(0m, record.DailyAmortization);
            Assert.False(record.AmortizationJournalPosted);
        }

        // ════════════════════════════════════════════════════════════════
        // SEC-290 — weekend/holiday catch-up: accrue every elapsed day, not one
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task SkippedWeekend_AccruesEveryElapsedDay_NotASingleDay()
        {
            var maturity = _today.AddYears(2);
            var booking = BuildBooking(faceValue: 10_000_000m, bookValue: 10_000_000m, portfolioEir: 0m);
            var product = BuildProduct(maturity, couponRate: 12m);
            WireCommon(booking, product, gl: BuildGlMapping());

            // Last accrual was 3 calendar days ago (EOD skipped Sat+Sun, now running Monday). The engine
            // must accrue all 3 days this run, not a flat single day. The mock applies the predicate so the
            // idempotency probe (AccrualDate == today) stays empty while the last-accrual probe
            // (AccrualDate < today) matches this prior record.
            var priorAccrual = new CouponAccrualAndAmortizationEod
            {
                SecurityBookingId = _bookingId,
                AccrualDate = _today.AddDays(-3)
            };
            _eodRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<CouponAccrualAndAmortizationEod, bool>>>()))
                .ReturnsAsync((Expression<Func<CouponAccrualAndAmortizationEod, bool>> pred) =>
                    new List<CouponAccrualAndAmortizationEod> { priorAccrual }.Where(pred.Compile()).ToList());

            await _service.ProcessAsync(BuildRequest());

            // 1 day = 10,000,000 × 12% × 1/365 = 3,287.67 → 3 days = 9,863.01
            var couponJournal = _capturedJournals.Single();
            AssertBalanced(couponJournal);
            Assert.Equal(9_863.01m, couponJournal.debitEntries.Single().debitAmount);
            Assert.Equal(9_863.01m, booking.AccruedInterest);
        }

        // ════════════════════════════════════════════════════════════════
        // Below-threshold coupon accrual — zero record, no journal at all
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task BelowThresholdCouponAccrual_InsertsZeroRecordWithoutPosting()
        {
            var maturity = _today.AddYears(2);
            var booking = BuildBooking(faceValue: 100m, bookValue: 100m, portfolioEir: 0m);
            var product = BuildProduct(maturity, couponRate: 0.01m); // negligible coupon
            WireCommon(booking, product, gl: BuildGlMapping());

            await _service.ProcessAsync(BuildRequest());

            Assert.Empty(_capturedJournals);
            var record = Assert.Single(_capturedEodRecords);
            Assert.Equal(0m, record.DailyCouponAccrual);
            Assert.Null(record.CouponAccrualJournalRequest);

            // Booking is NOT added to the update batch on this path.
            _bookingRepo.Verify(r => r.UpdateRangeAsync(It.IsAny<List<SecurityBooking>>()), Times.Never);
        }

        // ════════════════════════════════════════════════════════════════
        // Maturity-day true-up: BookValue snaps exactly to FaceValue
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task MaturingToday_OverridesFormulaAndSnapsBookValueToFaceValueExactly()
        {
            var booking = BuildBooking(faceValue: 10_000_000m, bookValue: 10_299_534.25m, portfolioEir: 0.10m);
            var product = BuildProduct(maturityDate: _today, couponRate: 12m); // matures today

            WireCommon(booking, product, gl: BuildGlMapping());

            await _service.ProcessAsync(BuildRequest());

            Assert.Equal(10_000_000m, booking.BookValue); // exact snap, not formula-approximate

            var record = Assert.Single(_capturedEodRecords);
            Assert.Equal(-299_534.25m, record.DailyAmortization);
            Assert.Equal(10_000_000m, record.ClosingBookValue);

            // Still material -> both journals post, amortization leg reflects the true-up amount.
            Assert.Equal(2, _capturedJournals.Count);
            Assert.Equal(299_534.25m, _capturedJournals[1].debitEntries.Single().debitAmount);
        }

        // ════════════════════════════════════════════════════════════════
        // No work / idempotency
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task NoEligibleHoldings_PublishesNoRecord()
        {
            _bookingRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityBooking, bool>>>()))
                .ReturnsAsync(new List<SecurityBooking>());

            await _service.ProcessAsync(BuildRequest());

            Assert.Empty(_capturedJournals);
            Assert.Equal(2, _capturedLogs.Count);
            Assert.Equal("NoRecord", _capturedLogs[1].ActivityStatus);
        }

        [Fact]
        public async Task AlreadyProcessedToday_ExcludedFromPendingAndPublishesNoRecord()
        {
            var maturity = _today.AddYears(2);
            var booking = BuildBooking(faceValue: 10_000_000m, bookValue: 10_000_000m, portfolioEir: 0m);
            var product = BuildProduct(maturity, couponRate: 12m);
            WireCommon(booking, product, gl: BuildGlMapping());

            // Idempotency guard: a record already exists for this booking today.
            _eodRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<CouponAccrualAndAmortizationEod, bool>>>()))
                .ReturnsAsync(new List<CouponAccrualAndAmortizationEod>
                {
                    new() { SecurityBookingId = booking.Id, AccrualDate = _today }
                });

            await _service.ProcessAsync(BuildRequest());

            Assert.Empty(_capturedJournals);
            Assert.Empty(_capturedEodRecords);
            Assert.Equal("NoRecord", _capturedLogs.Last().ActivityStatus);
        }

        // ════════════════════════════════════════════════════════════════
        // Per-holding failure isolation
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task ProductNotFound_SkipsHoldingWithoutPostingOrCrashingBatch()
        {
            var booking = BuildBooking(faceValue: 10_000_000m, bookValue: 10_000_000m, portfolioEir: 0m);
            _bookingRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityBooking, bool>>>()))
                .ReturnsAsync(new List<SecurityBooking> { booking });
            _productRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<Product, bool>>>()))
                .ReturnsAsync(new List<Product>()); // product missing entirely

            await _service.ProcessAsync(BuildRequest());

            Assert.Empty(_capturedJournals);
            Assert.Empty(_capturedEodRecords);
            _bookingRepo.Verify(r => r.UpdateRangeAsync(It.IsAny<List<SecurityBooking>>()), Times.Never);
            Assert.Equal("PartialFailure", _capturedLogs.Last().ActivityStatus);
            Assert.Equal(1, _capturedLogs.Last().TotalFailed);
        }

        [Fact]
        public async Task MissingGlMapping_SkipsHoldingWithoutPosting()
        {
            var maturity = _today.AddYears(2);
            var booking = BuildBooking(faceValue: 10_000_000m, bookValue: 10_000_000m, portfolioEir: 0m);
            var product = BuildProduct(maturity, couponRate: 12m);
            WireCommon(booking, product, gl: null);

            await _service.ProcessAsync(BuildRequest());

            Assert.Empty(_capturedJournals);
            Assert.Equal("PartialFailure", _capturedLogs.Last().ActivityStatus);
        }

        // ════════════════════════════════════════════════════════════════
        // SEC-290 — catch-up mechanics: one EOD row per calendar day, day-by-day
        // EIR compounding, maturity inside the gap, leap-year basis, gap guard.
        // Fixed dates: Fri 2026-09-11 → Mon 2026-09-14 (EOD skipped Sat 12 + Sun 13).
        // ════════════════════════════════════════════════════════════════

        private static readonly DateOnly Friday = new(2026, 9, 11);
        private static readonly DateOnly Monday = new(2026, 9, 14);

        [Fact]
        public async Task WeekendCatchUp_WritesOneEodRowPerCalendarDay_VoucherPayloadOnBusinessDateRowOnly()
        {
            var booking = BuildBooking(faceValue: 10_000_000m, bookValue: 10_000_000m, portfolioEir: 0m);
            var product = BuildProduct(Monday.AddYears(2), couponRate: 12m);
            WireCommon(booking, product, gl: BuildGlMapping());
            WirePriorAccrual(Friday);

            await _service.ProcessAsync(BuildRequest(Monday));

            // One netted voucher for the whole span, value-dated on the business date and labelled with it.
            var couponJournal = _capturedJournals.Single();
            AssertBalanced(couponJournal);
            Assert.Equal(9_863.01m, couponJournal.debitEntries.Single().debitAmount);
            Assert.Equal(Monday, couponJournal.valueDate);
            Assert.Contains("2026-09-12 to 2026-09-14 (3 days)", couponJournal.debitEntries.Single().debitNarration);
            Assert.Contains("2026-09-12 to 2026-09-14 (3 days)", couponJournal.reconciliationRemarks);

            // Sat, Sun, Mon — one row each, in order, each carrying its own single-day amount.
            var rows = _capturedEodRecords.OrderBy(r => r.AccrualDate).ToList();
            Assert.Equal(new[] { Friday.AddDays(1), Friday.AddDays(2), Monday }, rows.Select(r => r.AccrualDate));
            Assert.All(rows, r => Assert.Equal(3_287.67m, r.DailyCouponAccrual));

            // Voucher payloads live on the business-date row only; the catch-up rows are audit-only.
            Assert.Null(rows[0].CouponAccrualJournalRequest);
            Assert.Null(rows[1].CouponAccrualJournalRequest);
            Assert.NotNull(rows[2].CouponAccrualJournalRequest);
            Assert.NotNull(rows[2].CouponAccrualJournalResponse);
            Assert.Contains("\"daysAccrued\":3", rows[2].CouponAccrualJournalRequest);
            Assert.Contains("\"periodStart\":\"2026-09-12\"", rows[2].CouponAccrualJournalRequest);

            Assert.Equal(9_863.01m, booking.AccruedInterest);
        }

        [Fact]
        public async Task WeekendCatchUp_CompoundsEirDayByDay_EachDayOpensOnThePriorDaysClose()
        {
            var booking = BuildBooking(faceValue: 10_000_000m, bookValue: 10_300_000m, portfolioEir: 0.10m);
            var product = BuildProduct(Monday.AddYears(2), couponRate: 12m);
            WireCommon(booking, product, gl: BuildGlMapping());
            WirePriorAccrual(Friday);

            await _service.ProcessAsync(BuildRequest(Monday));

            var rows = _capturedEodRecords.OrderBy(r => r.AccrualDate).ToList();
            Assert.Equal(3, rows.Count);

            // Sat: EIR on 10,300,000.00 = 2,821.92; coupon 3,287.67 → amort −465.75 → BV 10,299,534.25
            // Sun: EIR on 10,299,534.25 = 2,821.79                → amort −465.88 → BV 10,299,068.37
            // Mon: EIR on 10,299,068.37 = 2,821.66                → amort −466.01 → BV 10,298,602.36
            Assert.Equal(new[] { 2_821.92m, 2_821.79m, 2_821.66m }, rows.Select(r => r.DailyEirInterest));
            Assert.Equal(new[] { -465.75m, -465.88m, -466.01m }, rows.Select(r => r.DailyAmortization));
            Assert.Equal(10_300_000m, rows[0].OpeningBookValue);
            Assert.Equal(rows[0].ClosingBookValue, rows[1].OpeningBookValue);
            Assert.Equal(rows[1].ClosingBookValue, rows[2].OpeningBookValue);
            Assert.Equal(10_298_602.36m, rows[2].ClosingBookValue);

            // Both vouchers net the three days; the booking lands on the final compounded BV.
            Assert.Equal(2, _capturedJournals.Count);
            Assert.Equal(9_863.01m, _capturedJournals[0].debitEntries.Single().debitAmount);
            var amortJournal = _capturedJournals[1];
            AssertBalanced(amortJournal);
            Assert.Equal("1005-INT-INCOME", amortJournal.debitEntries.Single().debitAccountNumber);
            Assert.Equal(1_397.64m, amortJournal.debitEntries.Single().debitAmount);

            Assert.Equal(10_298_602.36m, booking.BookValue);
            // Premium remaining is DERIVED from the amortized book value (BookValue − FaceValue), so it
            // unwinds toward zero: +300,000 at cost (BV 10,300,000) → +298,602.36 after three days'
            // amortization. Stays in lock-step with BookValue and equals FaceValue + Discount_Premium.
            Assert.Equal(298_602.36m, booking.Discount_Premium);
            Assert.Equal(booking.BookValue - booking.FaceValue, booking.Discount_Premium);
            Assert.Equal(9_863.01m, booking.AccruedInterest);
            Assert.True(rows[2].AmortizationJournalPosted);
            Assert.False(rows[0].AmortizationJournalPosted);
        }

        [Fact]
        public async Task PlainWeekday_PriorAccrualYesterday_AccruesExactlyOneDay()
        {
            var booking = BuildBooking(faceValue: 10_000_000m, bookValue: 10_000_000m, portfolioEir: 0m);
            var product = BuildProduct(Friday.AddYears(2), couponRate: 12m);
            WireCommon(booking, product, gl: BuildGlMapping());
            WirePriorAccrual(Friday.AddDays(-1)); // Thursday

            await _service.ProcessAsync(BuildRequest(Friday));

            var row = Assert.Single(_capturedEodRecords);
            Assert.Equal(Friday, row.AccrualDate);
            var narration = _capturedJournals.Single().debitEntries.Single().debitNarration;
            Assert.Equal(3_287.67m, _capturedJournals.Single().debitEntries.Single().debitAmount);
            Assert.EndsWith("2026-09-11", narration);
            Assert.DoesNotContain("days)", narration);
            Assert.Equal(3_287.67m, booking.AccruedInterest);
        }

        [Fact]
        public async Task FirstEverAccrual_NoPriorRow_AccruesOnlyTheBusinessDate()
        {
            var booking = BuildBooking(faceValue: 10_000_000m, bookValue: 10_000_000m, portfolioEir: 0m);
            var product = BuildProduct(Monday.AddYears(2), couponRate: 12m);
            WireCommon(booking, product, gl: BuildGlMapping());
            // Default _eodRepo mock: no rows at all for this holding.

            await _service.ProcessAsync(BuildRequest(Monday));

            var row = Assert.Single(_capturedEodRecords);
            Assert.Equal(Monday, row.AccrualDate);
            Assert.Equal(3_287.67m, _capturedJournals.Single().debitEntries.Single().debitAmount);
        }

        [Fact]
        public async Task MaturityDateInsideSkippedWeekend_SnapsToFaceValueOnThatDay_AndHoldsItAfter()
        {
            var booking = BuildBooking(faceValue: 10_000_000m, bookValue: 10_300_000m, portfolioEir: 0.10m);
            var product = BuildProduct(maturityDate: Friday.AddDays(1) /* Saturday */, couponRate: 12m);
            WireCommon(booking, product, gl: BuildGlMapping());
            WirePriorAccrual(Friday);

            await _service.ProcessAsync(BuildRequest(Monday));

            var rows = _capturedEodRecords.OrderBy(r => r.AccrualDate).ToList();
            Assert.Equal(3, rows.Count);

            // Saturday IS the maturity date: the true-up absorbs the whole remaining premium that day.
            Assert.Equal(-300_000m, rows[0].DailyAmortization);
            Assert.Equal(10_000_000m, rows[0].ClosingBookValue);
            // Sunday and Monday open at face and stay there — no drift below face after maturity.
            Assert.Equal(10_000_000m, rows[1].OpeningBookValue);
            Assert.Equal(0m, rows[1].DailyAmortization);
            Assert.Equal(0m, rows[2].DailyAmortization);
            Assert.Equal(10_000_000m, rows[2].ClosingBookValue);

            Assert.Equal(10_000_000m, booking.BookValue);
            Assert.Equal(300_000m, _capturedJournals[1].debitEntries.Single().debitAmount); // premium voucher
        }

        [Fact]
        public async Task CatchUpAcrossLeapYearBoundary_UsesEachDatesOwnDayFraction()
        {
            var thursday = new DateOnly(2027, 12, 30);
            var monday = new DateOnly(2028, 1, 3); // 2028 is a leap year
            var booking = BuildBooking(faceValue: 10_000_000m, bookValue: 10_000_000m, portfolioEir: 0m);
            var product = BuildProduct(monday.AddYears(2), couponRate: 12m);
            product.CountBasis = CountBasis.Actual_Actual;
            WireCommon(booking, product, gl: BuildGlMapping());
            WirePriorAccrual(thursday);

            await _service.ProcessAsync(BuildRequest(monday));

            // 31 Dec 2027 → 1,200,000 / 365 = 3,287.67; each 2028 day → 1,200,000 / 366 = 3,278.69
            var rows = _capturedEodRecords.OrderBy(r => r.AccrualDate).ToList();
            Assert.Equal(new[] { 3_287.67m, 3_278.69m, 3_278.69m, 3_278.69m }, rows.Select(r => r.DailyCouponAccrual));
            Assert.Equal(13_123.74m, _capturedJournals.Single().debitEntries.Single().debitAmount);
            Assert.Equal(13_123.74m, booking.AccruedInterest);
        }

        // ════════════════════════════════════════════════════════════════
        // Monthly Actual/Actual (ICMA): the monthly coupon accrues over the ACTUAL days of its coupon
        // period, and the days of a period sum to exactly the contractual coupon.
        // ₦1,000,000 face at 14% → monthly coupon 1,000,000 × 0.14 / 12 = 11,666.67.
        // Maturity on the 31st, so coupon dates clamp: 31-Jan, 28/29-Feb, 31-Aug, 30-Sep, 31-Oct …
        // ════════════════════════════════════════════════════════════════

        private const decimal MonthlyCoupon = 11_666.67m;

        private Product BuildMonthlyActualActualProduct()
        {
            var product = BuildProduct(new DateOnly(2029, 12, 31), couponRate: 14m);
            product.CountBasis = CountBasis.Actual_Actual;
            product.CouponFrequency = SecurityPurchaseIntervals.Monthly;
            return product;
        }

        /// <summary>
        /// Runs the engine once per calendar day over (lastCoupon, throughDate] — the way EOD accrues —
        /// and returns every day's DailyCouponAccrual in order. Each run sees the previous day as its last
        /// accrual, so exactly one day is accrued per run.
        /// </summary>
        private async Task<List<decimal>> AccrueDaily(DateOnly lastCoupon, DateOnly throughDate)
        {
            var booking = BuildBooking(faceValue: 1_000_000m, bookValue: 1_000_000m, portfolioEir: 0m);
            WireCommon(booking, BuildMonthlyActualActualProduct(), gl: BuildGlMapping());

            for (var d = lastCoupon.AddDays(1); d <= throughDate; d = d.AddDays(1))
            {
                WirePriorAccrual(d.AddDays(-1));
                await _service.ProcessAsync(BuildRequest(d));
            }
            return _capturedEodRecords.OrderBy(r => r.AccrualDate).Select(r => r.DailyCouponAccrual).ToList();
        }

        [Theory]
        // last coupon,   next coupon,     days in period
        [InlineData(2026,  1, 31, 2026,  2, 28, 28)] // 28-day February
        [InlineData(2028,  1, 31, 2028,  2, 29, 29)] // 29-day leap-year February
        [InlineData(2026,  8, 31, 2026,  9, 30, 30)] // 30-day month
        [InlineData(2026,  9, 30, 2026, 10, 31, 31)] // 31-day month
        public async Task MonthlyActualActual_FullCouponPeriod_SumsExactlyToContractualCoupon(
            int lY, int lM, int lD, int nY, int nM, int nD, int daysInPeriod)
        {
            var daily = await AccrueDaily(new DateOnly(lY, lM, lD), new DateOnly(nY, nM, nD));

            Assert.Equal(daysInPeriod, daily.Count);
            Assert.Equal(MonthlyCoupon, daily.Sum());
            // Every day is ~coupon / days-in-period (kobo rounding only), never ~coupon×12/365.
            Assert.All(daily, a => Assert.InRange(a, MonthlyCoupon / daysInPeriod - 0.01m, MonthlyCoupon / daysInPeriod + 0.01m));
        }

        [Fact]
        public async Task MonthlyActualActual_September2026_24Days_MatchesTradeLevelAccruedInterest()
        {
            // 31-Aug → 24-Sep-2026: 24 of 30 days. Trade-level AI (AllBondCalc) = 1,000,000 × 0.9333333333 / 100.
            var daily = await AccrueDaily(new DateOnly(2026, 8, 31), new DateOnly(2026, 9, 24));

            Assert.Equal(24, daily.Count);
            Assert.Equal(9_333.33m, daily.Sum());

            var tradeLevelPer100 = Securities.Functions.Features.Bonds.BondsCalculator.AccruedInterestCalc(
                new DateOnly(2026, 9, 24), new DateOnly(2029, 12, 31), 0.14m, frequency: 3, basis: 1);
            Assert.Equal(Math.Round(1_000_000m * tradeLevelPer100 / 100m, 2), daily.Sum());
        }

        [Fact]
        public async Task MonthlyActualActual_RunningTotal_EqualsTradeLevelAccruedInterest_OnEveryDay()
        {
            // For each valuation date in a 31-day period, EOD cumulative accrual == trade-level AI (₦, 2 dp).
            var lastCoupon = new DateOnly(2026, 9, 30);
            var daily = await AccrueDaily(lastCoupon, new DateOnly(2026, 10, 31));

            var running = 0m;
            for (var i = 0; i < daily.Count; i++)
            {
                running += daily[i];
                var valuationDate = lastCoupon.AddDays(i + 1);
                if (valuationDate == new DateOnly(2026, 10, 31)) break; // coupon date: trade-level AI resets to 0

                var tradeLevelPer100 = Securities.Functions.Features.Bonds.BondsCalculator.AccruedInterestCalc(
                    valuationDate, new DateOnly(2029, 12, 31), 0.14m, frequency: 3, basis: 1);
                Assert.Equal(Math.Round(1_000_000m * tradeLevelPer100 / 100m, 2), running);
            }
            Assert.Equal(MonthlyCoupon, daily.Sum()); // the coupon-date day completes the period
        }

        [Fact]
        public async Task MonthlyActualActual_CatchUpAcrossCouponDate_SplitsDaysByTheirOwnPeriod()
        {
            // Fri 29-Jan-2027 → Mon 1-Feb-2027: Sat 30-Jan and Sun 31-Jan (coupon date) are in the 31-day
            // Dec31→Jan31 period; Mon 1-Feb is day 1 of the 28-day Jan31→Feb28 period.
            var booking = BuildBooking(faceValue: 1_000_000m, bookValue: 1_000_000m, portfolioEir: 0m);
            WireCommon(booking, BuildMonthlyActualActualProduct(), gl: BuildGlMapping());
            WirePriorAccrual(new DateOnly(2027, 1, 29));

            await _service.ProcessAsync(BuildRequest(new DateOnly(2027, 2, 1)));

            var rows = _capturedEodRecords.OrderBy(r => r.AccrualDate).ToList();
            Assert.Equal(3, rows.Count);
            Assert.InRange(rows[0].DailyCouponAccrual, MonthlyCoupon / 31 - 0.01m, MonthlyCoupon / 31 + 0.01m);
            Assert.InRange(rows[1].DailyCouponAccrual, MonthlyCoupon / 31 - 0.01m, MonthlyCoupon / 31 + 0.01m);
            Assert.InRange(rows[2].DailyCouponAccrual, MonthlyCoupon / 28 - 0.01m, MonthlyCoupon / 28 + 0.01m);
        }

        [Fact]
        public async Task ActualActual_WithoutMonthlyFrequency_KeepsYearBasedDayFraction()
        {
            // Unchanged path: Actual/Actual on a non-monthly product still accrues Face × rate / 365.
            var booking = BuildBooking(faceValue: 1_000_000m, bookValue: 1_000_000m, portfolioEir: 0m);
            var product = BuildMonthlyActualActualProduct();
            product.CouponFrequency = SecurityPurchaseIntervals.SemiAnnually;
            WireCommon(booking, product, gl: BuildGlMapping());
            WirePriorAccrual(new DateOnly(2026, 9, 23));

            await _service.ProcessAsync(BuildRequest(new DateOnly(2026, 9, 24)));

            Assert.Equal(Math.Round(1_000_000m * 0.14m / 365m, 2), Assert.Single(_capturedEodRecords).DailyCouponAccrual);
        }

        [Fact]
        public async Task GapAboveCeiling_SkipsHoldingAndFlagsIt_NoJournalNoRowsNoBookingChange()
        {
            var booking = BuildBooking(faceValue: 10_000_000m, bookValue: 10_000_000m, portfolioEir: 0m);
            var product = BuildProduct(Monday.AddYears(2), couponRate: 12m);
            WireCommon(booking, product, gl: BuildGlMapping());
            WirePriorAccrual(Monday.AddDays(-30)); // 30 outstanding days > default ceiling of 10

            EodStageOutcome? outcome = null;
            _eodStage
                .Setup(s => s.CompleteStageAsync(It.IsAny<EodStage>(), It.IsAny<EocRequestModel>(), It.IsAny<DateOnly>(), It.IsAny<EodStageOutcome>()))
                .Callback<EodStage, EocRequestModel, DateOnly, EodStageOutcome>((_, __, ___, o) => outcome = o)
                .Returns(Task.CompletedTask);

            await _service.ProcessAsync(BuildRequest(Monday));

            Assert.Empty(_capturedJournals);
            Assert.Empty(_capturedEodRecords);
            Assert.Equal(0m, booking.AccruedInterest);
            Assert.Equal(10_000_000m, booking.BookValue);

            var flagged = Assert.Single(_capturedLogs.Last().LogObjects.Where(l => l.recordStatus == "Failed"));
            Assert.Equal("Accrual Gap Guard", flagged.processingStep);
            Assert.Contains("30 calendar day(s)", flagged.reasonForFailure);
            Assert.Contains("INTEREST_ENGINE_MAX_CATCHUP_DAYS", flagged.reasonForFailure);

            Assert.NotNull(outcome);
            Assert.Equal(1, outcome!.Failed);
            Assert.Equal(0, outcome.Processed);
        }

        [Fact]
        public async Task GapCeiling_CanBeRaisedPerEnvironment_ToBackfillAfterAnOutage()
        {
            Environment.SetEnvironmentVariable("INTEREST_ENGINE_MAX_CATCHUP_DAYS", "40");
            try
            {
                var booking = BuildBooking(faceValue: 10_000_000m, bookValue: 10_000_000m, portfolioEir: 0m);
                var product = BuildProduct(Monday.AddYears(2), couponRate: 12m);
                WireCommon(booking, product, gl: BuildGlMapping());
                WirePriorAccrual(Monday.AddDays(-30));

                await _service.ProcessAsync(BuildRequest(Monday));

                Assert.Equal(30, _capturedEodRecords.Count);
                Assert.Equal(Monday.AddDays(-29), _capturedEodRecords.Min(r => r.AccrualDate));
                Assert.Equal(Monday, _capturedEodRecords.Max(r => r.AccrualDate));
                Assert.Equal(98_630.10m, _capturedJournals.Single().debitEntries.Single().debitAmount); // 30 × 3,287.67
                Assert.Equal(98_630.10m, booking.AccruedInterest);
            }
            finally
            {
                Environment.SetEnvironmentVariable("INTEREST_ENGINE_MAX_CATCHUP_DAYS", null);
            }
        }

        [Fact]
        public async Task WeekendCatchUp_AmortVoucherFails_CouponStandsButNoRowAdvancesBookValue()
        {
            var booking = BuildBooking(faceValue: 10_000_000m, bookValue: 10_300_000m, portfolioEir: 0.10m);
            var product = BuildProduct(Monday.AddYears(2), couponRate: 12m);
            WireCommon(booking, product, gl: BuildGlMapping());
            WirePriorAccrual(Friday);

            // First post (coupon) succeeds; second (premium amortization) throws.
            var calls = 0;
            _journalPostService
                .Setup(s => s.PostJournal(It.IsAny<JournalPostModel>(), It.IsAny<AppUser>(), It.IsAny<string>()))
                .Returns<JournalPostModel, AppUser, string>((j, _, __) =>
                {
                    _capturedJournals.Add(j);
                    if (++calls == 2) throw new Exception("CAMS down");
                    return Task.FromResult(new JournalPostResponse { value = new Value { transactionId = "ok" } });
                });

            await _service.ProcessAsync(BuildRequest(Monday));

            var rows = _capturedEodRecords.OrderBy(r => r.AccrualDate).ToList();
            Assert.Equal(3, rows.Count);
            Assert.All(rows, r => Assert.Equal(0m, r.DailyAmortization));
            Assert.All(rows, r => Assert.Equal(10_300_000m, r.OpeningBookValue));
            Assert.All(rows, r => Assert.Equal(10_300_000m, r.ClosingBookValue));
            Assert.All(rows, r => Assert.False(r.AmortizationJournalPosted));
            Assert.Equal(10_300_000m, booking.BookValue);
            Assert.Equal(9_863.01m, booking.AccruedInterest); // coupon still accrued for all 3 days
        }

        // ════════════════════════════════════════════════════════════════
        // Helpers
        // ════════════════════════════════════════════════════════════════

        private EocRequestModel BuildRequest() => BuildRequest(_today);

        private EocRequestModel BuildRequest(DateOnly businessDate) => new()
        {
            eocRunId = Guid.NewGuid(),
            coreBankingDate = businessDate.ToString("yyyy-MM-dd"),
            branchName = "001"
        };

        /// <summary>
        /// Seeds one prior EOD row so the engine's "last accrual" probe (AccrualDate &lt; businessDate)
        /// finds it while its idempotency probe (AccrualDate == businessDate) stays empty — the mock
        /// applies the engine's own predicate to the seeded rows.
        /// </summary>
        private void WirePriorAccrual(DateOnly lastAccrualDate)
        {
            var rows = new List<CouponAccrualAndAmortizationEod>
            {
                new() { SecurityBookingId = _bookingId, AccrualDate = lastAccrualDate }
            };
            _eodRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<CouponAccrualAndAmortizationEod, bool>>>()))
                .ReturnsAsync((Expression<Func<CouponAccrualAndAmortizationEod, bool>> pred) =>
                    rows.Where(pred.Compile()).ToList());
        }

        private SecurityBooking BuildBooking(decimal faceValue, decimal bookValue, decimal portfolioEir) => new()
        {
            Id = _bookingId,
            ProductId = _productId,
            SecurityCode = SECURITY_CODE,
            FaceValue = faceValue,
            BookValue = bookValue,
            Consideration = bookValue,
            PortfolioEIR = portfolioEir,
            // Seed the invariant BookValue = FaceValue + Discount_Premium so the holding starts consistent:
            // POSITIVE for a premium (BookValue > FaceValue), NEGATIVE for a discount, zero at par.
            Discount_Premium = bookValue - faceValue,
            AccruedInterest = 0m,
            ProductType = ProductType.InterestBearing,
            SettlementStatus = SettlementStatus.Settled,
            BookingTransactionType = BookingTransactionType.Buy,
            Portfolio_Type_Category = Portfolio_Type_Category.FVPL
        };

        private Product BuildProduct(DateOnly maturityDate, decimal couponRate) => new()
        {
            Id = _productId,
            SecurityCode = SECURITY_CODE,
            InstrumentName = "FGN Bonds",
            MaturityDate = maturityDate,
            CouponRate = couponRate,
            CountBasis = CountBasis.Actual_365,
            Currency = "NGN"
        };

        private PortfolioCategory BuildGlMapping() => new()
        {
            Category = Portfolio_Type_Category.FVPL,
            Sub_Category = Security_Category.FGN_Bonds,
            CouponRecievableAccount = "1003-COUPON-REC",
            InterestIncomeAccount = "1005-INT-INCOME",
            PremiumAccount = "1006-PREMIUM",
            Discount_PremiumAccount = "1002-DISC-PREM"
        };

        private void WireCommon(SecurityBooking booking, Product product, PortfolioCategory? gl)
        {
            _bookingRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityBooking, bool>>>()))
                .ReturnsAsync(new List<SecurityBooking> { booking });
            _productRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<Product, bool>>>()))
                .ReturnsAsync(new List<Product> { product });
            _glRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<PortfolioCategory, bool>>>()))
                .ReturnsAsync(gl != null ? new List<PortfolioCategory> { gl } : new List<PortfolioCategory>());
        }

        private static void AssertBalanced(JournalPostModel j)
        {
            decimal dr = j.debitEntries.Sum(e => e.debitAmount);
            decimal cr = j.creditEntries.Sum(e => e.creditAmount);
            Assert.True(Math.Abs(dr - cr) < 0.01m, $"Journal unbalanced: DR={dr}, CR={cr}");
        }
    }
}
