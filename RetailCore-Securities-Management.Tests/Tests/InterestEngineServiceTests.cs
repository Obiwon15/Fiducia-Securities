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
    /// IMPORTANT: unlike every other EOD engine, InterestEngineService computes its own
    /// processing date via `DateOnly.FromDateTime(DateTime.UtcNow)` rather than parsing
    /// model.coreBankingDate — the caller-supplied business date is accepted but never
    /// actually used for date logic. Tests below mirror that real behavior by deriving
    /// "today" the same way, rather than pinning a fixed historical date like the other
    /// engines' test files do. (Flagged separately as a cross-engine consistency finding —
    /// not fixed here since it's a behavioral design question, not a typo.)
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
        // Helpers
        // ════════════════════════════════════════════════════════════════

        private EocRequestModel BuildRequest() => new()
        {
            eocRunId = Guid.NewGuid(),
            coreBankingDate = _today.ToString("yyyy-MM-dd"),
            branchName = "001"
        };

        private SecurityBooking BuildBooking(decimal faceValue, decimal bookValue, decimal portfolioEir) => new()
        {
            Id = _bookingId,
            ProductId = _productId,
            SecurityCode = SECURITY_CODE,
            FaceValue = faceValue,
            BookValue = bookValue,
            Consideration = bookValue,
            PortfolioEIR = portfolioEir,
            Discount_Premium = 0m,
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
