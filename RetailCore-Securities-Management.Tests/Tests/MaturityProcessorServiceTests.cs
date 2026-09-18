using Microsoft.Extensions.Logging;
using Moq;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.EocLogFeature;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using RetailCore_Securities_Management.Service.Features.EodStageFeature;
using RetailCore_Securities_Management.Service.Features.LoginFeature;
using RetailCore_Securities_Management.Service.Util;
using Securities_Maturity_Processing.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using Xunit;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// Unit tests for MaturityProcessingService — the outcome-derivation matrix
    /// (Completed / PartiallySettled / MaturedAwaitingRedemption / CouponSettlementPending /
    /// MaturityDefaulted) is the core of this engine's logic, mirroring the Examples doc's
    /// highest-frequency scenarios. IHttpHelper.PostDatawithkey is mocked directly since this
    /// engine posts journals through it rather than through IJournalPostService.
    ///
    /// _bookingRepo.GetAsync is wired to compile and apply the REAL predicate against an
    /// in-memory list, since the production code calls it three different ways (per-product
    /// discovery, retry-eligible sweep, sub-portfolio roll-up) that must not cross-contaminate.
    /// </summary>
    public class MaturityProcessorServiceTests
    {
        private const string SECURITY_CODE = "FGN-2028-12";
        private readonly Guid _productId = Guid.NewGuid();
        private readonly Guid _bookingId = Guid.NewGuid();
        private readonly DateOnly _businessDate = new(2026, 7, 27);

        private readonly Mock<IGenericRepository<Product>> _productRepo = new();
        private readonly Mock<IGenericRepository<SecurityBooking>> _bookingRepo = new();
        private readonly Mock<IGenericRepository<PortfolioCategory>> _glRepo = new();
        private readonly Mock<IGenericRepository<SecurityMaturityEodJob>> _maturityJobRepo = new();
        private readonly Mock<IGenericRepository<CouponSchedule>> _couponScheduleRepo = new();
        private readonly Mock<IGenericRepository<SecurityValuationEodEntry>> _valuationEntryRepo = new();
        private readonly Mock<IGenericRepository<CouponAccrualAndAmortizationEod>> _accrualRepo = new();
        private readonly Mock<IGenericRepository<SecurityTransaction>> _transactionRepo = new();
        private readonly Mock<IGenericRepository<SubPortfolio>> _subPortfolioRepo = new();
        private readonly Mock<IGenericRepository<CouponPayment>> _couponPaymentRepo = new();
        private readonly Mock<ILoginService> _loginService = new();
        private readonly Mock<IHttpHelper> _httpHelper = new();
        private readonly Mock<IEocLogService> _eocLogService = new();
        private readonly Mock<IEodStageService> _eodStage = new();

        private readonly List<SecurityBooking> _allBookings = new();
        private readonly List<SecurityMaturityEodJob> _createdJobs = new();
        private readonly List<JournalPostModel> _capturedJournals = new();
        private readonly List<EocActivityLogModel> _capturedLogs = new();

        private readonly MaturityProcessingService _service;

        public MaturityProcessorServiceTests()
        {
            // ── Dependency gates: satisfied by default ──────────────────────
            _valuationEntryRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<SecurityValuationEodEntry, bool>>>()))
                .ReturnsAsync(new SecurityValuationEodEntry { IsSuccessful = true, Status = Status.Completed });
            _accrualRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<CouponAccrualAndAmortizationEod, bool>>>()))
                .ReturnsAsync(new CouponAccrualAndAmortizationEod { AccrualDate = _businessDate });

            // ── Bookings: compiled-predicate lookup against a shared in-memory list ──
            _bookingRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityBooking, bool>>>()))
                .Returns<Expression<Func<SecurityBooking, bool>>>(predicate =>
                    Task.FromResult(_allBookings.Where(predicate.Compile()).ToList()));
            _bookingRepo
                .Setup(r => r.GetByIdAsync(It.IsAny<Guid>()))
                .Returns<Guid>(id => Task.FromResult(_allBookings.FirstOrDefault(b => b.Id == id)));
            _bookingRepo.Setup(r => r.UpdateAsync(It.IsAny<SecurityBooking>())).Returns(Task.CompletedTask);

            // ── Products: single instance, reused across both lookup call sites ──
            _productRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<Product, bool>>>()))
                .Returns<Expression<Func<Product, bool>>>(predicate =>
                    Task.FromResult(_allProducts.Where(predicate.Compile()).ToList()));
            _productRepo
                .Setup(r => r.GetByIdAsync(It.IsAny<Guid>()))
                .Returns<Guid>(id => Task.FromResult(_allProducts.FirstOrDefault(p => p.Id == id)));
            _productRepo.Setup(r => r.UpdateAsync(It.IsAny<Product>())).Returns(Task.CompletedTask);

            // ── GL mapping: always resolvable with valid settlement instructions ──
            _glRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<PortfolioCategory, bool>>>()))
                .ReturnsAsync(new List<PortfolioCategory> { BuildGlMapping() });

            // ── Maturity job lifecycle ───────────────────────────────────────
            _maturityJobRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<SecurityMaturityEodJob, bool>>>()))
                .ReturnsAsync((SecurityMaturityEodJob)null); // no existing job today, by default
            _maturityJobRepo
                .Setup(r => r.AddManyAsync(It.IsAny<List<SecurityMaturityEodJob>>()))
                .Callback<List<SecurityMaturityEodJob>>(jobs => _createdJobs.AddRange(jobs))
                .ReturnsAsync(0);
            _maturityJobRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityMaturityEodJob, bool>>>()))
                .Returns<Expression<Func<SecurityMaturityEodJob, bool>>>(predicate =>
                    Task.FromResult(_createdJobs.Where(predicate.Compile()).ToList()));
            _maturityJobRepo.Setup(r => r.UpdateAsync(It.IsAny<SecurityMaturityEodJob>())).Returns(Task.CompletedTask);

            // ── FVOCI OCI-recycling gate: clear by default ───────────────────
            _transactionRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<SecurityTransaction, bool>>>()))
                .ReturnsAsync((SecurityTransaction)null);

            // ── Coupon schedule / payment: no coupon activity by default ─────
            _couponScheduleRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<CouponSchedule, bool>>>()))
                .ReturnsAsync(new List<CouponSchedule>());
            _couponScheduleRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<CouponSchedule, bool>>>()))
                .ReturnsAsync((CouponSchedule)null);
            _couponScheduleRepo.Setup(r => r.UpdateAsync(It.IsAny<CouponSchedule>())).Returns(Task.CompletedTask);
            _couponPaymentRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<CouponPayment, bool>>>()))
                .ReturnsAsync((CouponPayment)null);
            _couponPaymentRepo.Setup(r => r.AddAsync(It.IsAny<CouponPayment>())).ReturnsAsync((CouponPayment p) => p);

            _subPortfolioRepo.Setup(r => r.UpdateAsync(It.IsAny<SubPortfolio>())).Returns(Task.CompletedTask);

            _loginService
                .Setup(s => s.SystemUserLogin(It.IsAny<EocRequestModel>()))
                .ReturnsAsync(new LoginResponse { access = "test-token" });

            _httpHelper
                .Setup(h => h.PostDatawithkey<JournalPostResponse>(
                    It.IsAny<object>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()))
                .Callback<object, string, string, string, bool>((model, _, __, ___, ____) =>
                    _capturedJournals.Add((JournalPostModel)model))
                .ReturnsAsync((true, "", new JournalPostResponse
                {
                    IsSuccess = true,
                    value = new Value { transactionId = Guid.NewGuid().ToString() }
                }));

            _eocLogService
                .Setup(s => s.PublishEocActivityLog(It.IsAny<EocActivityLogModel>()))
                .Callback<EocActivityLogModel>(m => _capturedLogs.Add(m))
                .Returns(Task.CompletedTask);

            _eodStage
                .Setup(s => s.CheckDependenciesAsync(It.IsAny<EodStage>(), It.IsAny<DateOnly>()))
                .ReturnsAsync(new EodDependencyCheck { CanRun = true });

            _service = new MaturityProcessingService(
                _productRepo.Object,
                _bookingRepo.Object,
                _glRepo.Object,
                _maturityJobRepo.Object,
                _couponScheduleRepo.Object,
                _valuationEntryRepo.Object,
                _accrualRepo.Object,
                _transactionRepo.Object,
                _subPortfolioRepo.Object,
                _couponPaymentRepo.Object,
                Mock.Of<ILogger<MaturityProcessingService>>(),
                _loginService.Object,
                _httpHelper.Object,
                _eocLogService.Object,
                _eodStage.Object);
        }

        private readonly List<Product> _allProducts = new();

        // ════════════════════════════════════════════════════════════════
        // Outcome derivation matrix
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task FullPrincipalNoCouponDue_ClosesPositionAsCompleted()
        {
            var product = BuildProduct();
            var booking = BuildBooking(faceValue: 10_000_000m, actualPrincipalReceived: null, accruedInterest: 0m);
            _allProducts.Add(product);
            _allBookings.Add(booking);

            var futureSchedule = BuildCouponSchedule(couponDate: _businessDate.AddMonths(6), issuerAmountReceived: null);
            _couponScheduleRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<CouponSchedule, bool>>>()))
                .ReturnsAsync(new List<CouponSchedule> { futureSchedule });

            var result = await _service.ProcessMaturingSecuritiesAsync(BuildRequest());

            Assert.Equal("DONE", result);
            Assert.Equal(MaturityProcessingStatus.Completed, booking.MaturityProcessingStatus);
            Assert.Equal(0m, booking.FaceValue);
            Assert.Equal(0m, booking.Position);
            Assert.True(booking.EIR_Recompute_Flag);
            Assert.Equal(CouponProcessingStatus.Cancelled, futureSchedule.ProcessingStatus);
            Assert.Equal(ProductState.Inactive, product.State); // not the separate Matured state — stays visible in the product catalog

            var journal = Assert.Single(_capturedJournals);
            Assert.Equal(10_000_000m, journal.debitEntries.Single().debitAmount);
        }

        [Fact]
        public async Task Maturity_BookingWithNoGlMapping_SurfacesFailedJob_AndKeepsProductActive() // SEC-291
        {
            // A maturing booking whose GL mapping can't resolve must NOT be silently skipped: it surfaces as
            // a visible failed job, stays at par (not zeroed), and its product must stay Active (not flip to
            // Inactive) so it isn't stranded — previously it was skipped, left at par, and the product was
            // wrongly marked matured off the one sibling booking that did settle.
            var product = BuildProduct();
            var booking = BuildBooking(faceValue: 10_000_000m, actualPrincipalReceived: null, accruedInterest: 0m);
            _allProducts.Add(product);
            _allBookings.Add(booking);

            // No active PortfolioCategory GL mapping → PortfolioCategoryResolver returns null.
            _glRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<PortfolioCategory, bool>>>()))
                .ReturnsAsync(new List<PortfolioCategory>());

            await _service.ProcessMaturingSecuritiesAsync(BuildRequest());

            Assert.NotEqual(MaturityProcessingStatus.Completed, booking.MaturityProcessingStatus);
            Assert.Equal(10_000_000m, booking.FaceValue);            // untouched — still at par
            Assert.Equal(ProductState.Active, product.State);        // NOT flipped to Inactive
            var failed = Assert.Single(_createdJobs);                // a visible failed job was recorded
            Assert.Equal(Status.Failed, failed.Status);
            Assert.False(failed.IsSuccessful);
            Assert.Contains("GL mapping", failed.FailureReason);
        }

        [Fact]
        public async Task Maturity_Completed_ZeroesBookValueMarketValueAndConsideration()
        {
            // SEC-291: at maturity, Face/Position were zeroed but Book Value, Market Value (MTM/OCI) and
            // Consideration lingered, so a matured instrument kept showing balances and stayed on the
            // dashboard. A completed maturity must flatten the position entirely.
            var product = BuildProduct();
            var booking = BuildBooking(faceValue: 10_000_000m, actualPrincipalReceived: null, accruedInterest: 0m);
            booking.Consideration = 10_050_000m;
            booking.Mtm_Adjustment_Amount = 35_000m;
            booking.OciReserve = 35_000m;
            booking.Premium = 50_000m;
            _allProducts.Add(product);
            _allBookings.Add(booking);

            _couponScheduleRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<CouponSchedule, bool>>>()))
                .ReturnsAsync(new List<CouponSchedule>());

            var result = await _service.ProcessMaturingSecuritiesAsync(BuildRequest());

            Assert.Equal(MaturityProcessingStatus.Completed, booking.MaturityProcessingStatus);
            Assert.Equal(0m, booking.BookValue);
            Assert.Equal(0m, booking.Consideration);
            Assert.Equal(0m, booking.Mtm_Adjustment_Amount);
            Assert.Equal(0m, booking.OciReserve);
            Assert.Equal(0m, booking.Premium);
            Assert.Equal(0m, booking.WeightedAverage);
        }

        [Fact]
        public async Task NothingReceivedAtAll_MarksMaturityDefaultedWithoutTouchingPosition()
        {
            var product = BuildProduct();
            var booking = BuildBooking(faceValue: 10_000_000m, actualPrincipalReceived: 0m, accruedInterest: 0m);
            _allProducts.Add(product);
            _allBookings.Add(booking);

            var result = await _service.ProcessMaturingSecuritiesAsync(BuildRequest());

            Assert.Equal("DONE", result);
            Assert.Equal(MaturityProcessingStatus.MaturityDefaulted, booking.MaturityProcessingStatus);
            // Position untouched -- nothing at all was received this attempt.
            Assert.Equal(10_000_000m, booking.FaceValue);
            Assert.False(booking.EIR_Recompute_Flag);
            Assert.Empty(_capturedJournals); // no principal (0) and no coupon due -> nothing to post
        }

        [Fact]
        public async Task CouponPaidButNoPrincipal_MarksMaturedAwaitingRedemption()
        {
            var product = BuildProduct();
            var booking = BuildBooking(faceValue: 10_000_000m, actualPrincipalReceived: 0m, accruedInterest: 600_000m);
            _allProducts.Add(product);
            _allBookings.Add(booking);

            var schedule = BuildCouponSchedule(couponDate: product.MaturityDate, issuerAmountReceived: null);
            _couponScheduleRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<CouponSchedule, bool>>>()))
                .ReturnsAsync(schedule);

            var result = await _service.ProcessMaturingSecuritiesAsync(BuildRequest());

            Assert.Equal("DONE", result);
            Assert.Equal(MaturityProcessingStatus.MaturedAwaitingRedemption, booking.MaturityProcessingStatus);
            // Coupon cleared, but principal leg untouched since nothing was received on it.
            Assert.Equal(0m, booking.AccruedInterest);
            Assert.Equal(10_000_000m, booking.FaceValue);

            var journal = Assert.Single(_capturedJournals); // coupon-only journal
            Assert.Equal(600_000m, journal.debitEntries.Single().debitAmount);
        }

        [Fact]
        public async Task FullPrincipalPartialCoupon_MarksCouponSettlementPendingButStillZeroesFaceValue()
        {
            var product = BuildProduct();
            var booking = BuildBooking(faceValue: 10_000_000m, actualPrincipalReceived: null, accruedInterest: 600_000m);
            _allProducts.Add(product);
            _allBookings.Add(booking);

            var schedule = BuildCouponSchedule(couponDate: product.MaturityDate, issuerAmountReceived: 200_000m);
            _couponScheduleRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<CouponSchedule, bool>>>()))
                .ReturnsAsync(schedule);

            var result = await _service.ProcessMaturingSecuritiesAsync(BuildRequest());

            Assert.Equal("DONE", result);
            Assert.Equal(MaturityProcessingStatus.CouponSettlementPending, booking.MaturityProcessingStatus);

            // Principal leg fully received -> FaceValue still goes to zero even though the
            // job as a whole isn't "Completed" (that status is reserved for BOTH legs settling).
            Assert.Equal(0m, booking.FaceValue);
            // But it is NOT formally closed: no EIR flag, coupon schedule not cancelled.
            Assert.False(booking.EIR_Recompute_Flag);
            Assert.Equal(CouponProcessingStatus.PartiallyProcessed, schedule.ProcessingStatus);

            Assert.Equal(400_000m, booking.AccruedInterest); // 600,000 - 200,000 still owed

            Assert.Equal(2, _capturedJournals.Count); // principal + partial coupon
        }

        [Fact]
        public async Task PartialPrincipalNoCoupon_MarksPartiallySettledAndReducesBalance()
        {
            var product = BuildProduct();
            var booking = BuildBooking(faceValue: 10_000_000m, actualPrincipalReceived: 4_000_000m, accruedInterest: 0m);
            _allProducts.Add(product);
            _allBookings.Add(booking);

            var result = await _service.ProcessMaturingSecuritiesAsync(BuildRequest());

            Assert.Equal("DONE", result);
            Assert.Equal(MaturityProcessingStatus.PartiallySettled, booking.MaturityProcessingStatus);
            Assert.Equal(6_000_000m, booking.FaceValue); // 10M - 4M received
            Assert.Equal(6_000_000m, booking.Position);
            Assert.False(booking.EIR_Recompute_Flag);

            var journal = Assert.Single(_capturedJournals);
            Assert.Equal(4_000_000m, journal.debitEntries.Single().debitAmount);
        }

        // ════════════════════════════════════════════════════════════════
        // Dependency gates
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task ValuationNotRunToday_AbortsBeforeCreatingAnyJob()
        {
            // "Valuation not run" is now surfaced by the cross-engine stage gate as an unsatisfied
            // dependency (a missing / Failed / InProgress Valuation stage). A legitimately quiet
            // Valuation (Status = NoRecord — nothing to value) is treated as satisfied and does NOT
            // block Maturity; the redundant valuation-entry presence check was removed.
            _eodStage
                .Setup(s => s.CheckDependenciesAsync(It.IsAny<EodStage>(), It.IsAny<DateOnly>()))
                .ReturnsAsync(new EodDependencyCheck
                {
                    CanRun = false,
                    Message = "Maturity blocked — upstream not complete: Valuation (never ran for 2026-08-12)"
                });

            var result = await _service.ProcessMaturingSecuritiesAsync(BuildRequest());

            Assert.Equal("BLOCKED_DEPENDENCY_NOT_MET", result);
            Assert.Empty(_createdJobs);
            Assert.Contains(_capturedLogs, l => l.LogMessage.Contains("Valuation"));
        }

        [Fact]
        public async Task InterestEngineNotRunToday_AbortsBeforeCreatingAnyJob()
        {
            // "Interest Engine not run" is now surfaced by the stage gate as an unsatisfied dependency,
            // not by a per-entry presence check (which mis-read a quiet NoRecord run as "did not run").
            _eodStage
                .Setup(s => s.CheckDependenciesAsync(It.IsAny<EodStage>(), It.IsAny<DateOnly>()))
                .ReturnsAsync(new EodDependencyCheck
                {
                    CanRun = false,
                    Message = "Maturity blocked — upstream not complete: InterestEngine (never ran for 2026-08-12)"
                });

            var result = await _service.ProcessMaturingSecuritiesAsync(BuildRequest());

            Assert.Equal("BLOCKED_DEPENDENCY_NOT_MET", result);
            Assert.Empty(_createdJobs);
            Assert.Contains(_capturedLogs, l => l.LogMessage.Contains("Interest"));
        }

        [Fact]
        public async Task FvociBookingWithUnrecycledSell_SkippedUntilOciRecyclingClears()
        {
            var product = BuildProduct();
            var booking = BuildBooking(faceValue: 10_000_000m, actualPrincipalReceived: null, accruedInterest: 0m);
            booking.Portfolio_Type_Category = Portfolio_Type_Category.FVOCI;
            _allProducts.Add(product);
            _allBookings.Add(booking);

            _transactionRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<SecurityTransaction, bool>>>()))
                .ReturnsAsync(new SecurityTransaction { SecurityBookingId = booking.Id, OciRecycled = false });

            var result = await _service.ProcessMaturingSecuritiesAsync(BuildRequest());

            Assert.Equal("DONE", result);
            Assert.Empty(_createdJobs);
            Assert.Empty(_capturedJournals);
            Assert.Equal(MaturityProcessingStatus.Pending, booking.MaturityProcessingStatus); // untouched
        }

        [Fact]
        public async Task NoMaturingOrRetryEligibleBookings_ReturnsDoneWithoutCreatingJobs()
        {
            var result = await _service.ProcessMaturingSecuritiesAsync(BuildRequest());

            Assert.Equal("DONE", result);
            Assert.Empty(_createdJobs);
            Assert.Empty(_capturedJournals);
        }

        [Fact]
        public async Task RetryEligibleBooking_PickedUpEvenThoughItsMaturityDateHasAlreadyPassed()
        {
            // MaturityDate is in the past relative to today's business date, and no Product
            // matures today -- this booking must be found ONLY via the retry-eligible sweep.
            var product = BuildProduct();
            product.MaturityDate = _businessDate.AddDays(-5);
            var booking = BuildBooking(faceValue: 6_000_000m, actualPrincipalReceived: null, accruedInterest: 0m);
            booking.MaturityDate = product.MaturityDate;
            booking.MaturityProcessingStatus = MaturityProcessingStatus.PartiallySettled;
            _allProducts.Add(product);
            _allBookings.Add(booking);

            var result = await _service.ProcessMaturingSecuritiesAsync(BuildRequest());

            Assert.Equal("DONE", result);
            Assert.Single(_createdJobs);
            Assert.Equal(MaturityProcessingStatus.Completed, booking.MaturityProcessingStatus);
        }

        // ════════════════════════════════════════════════════════════════
        // Helpers
        // ════════════════════════════════════════════════════════════════

        private EocRequestModel BuildRequest() => new()
        {
            eocRunId = Guid.NewGuid(),
            eocRunName = "MaturityTestRun",
            coreBankingDate = _businessDate.ToString("yyyy-MM-dd"),
            branchCode = "001",
            branchName = "001",
            id = Guid.NewGuid().ToString()
        };

        private Product BuildProduct() => new()
        {
            Id = _productId,
            SecurityCode = SECURITY_CODE,
            SecurityName = SECURITY_CODE,
            InstrumentName = "FGN Bonds",
            State = ProductState.Active,
            MaturityDate = _businessDate,
            CouponRate = 12m,
            Currency = "NGN",
            ISIN = "NGFGN12345"
        };

        private SecurityBooking BuildBooking(decimal faceValue, decimal? actualPrincipalReceived, decimal accruedInterest) => new()
        {
            Id = _bookingId,
            ProductId = _productId,
            SecurityCode = SECURITY_CODE,
            SecurityName = SECURITY_CODE,
            MaturityDate = _businessDate,
            FaceValue = faceValue,
            Position = faceValue,
            BookValue = faceValue,
            ActualPrincipalReceived = actualPrincipalReceived,
            AccruedInterest = accruedInterest,
            Currency = "NGN",
            Portfolio_Type_Category = Portfolio_Type_Category.FVPL,
            MaturityProcessingStatus = MaturityProcessingStatus.Pending
        };

        private CouponSchedule BuildCouponSchedule(DateOnly couponDate, decimal? issuerAmountReceived) => new()
        {
            Id = Guid.NewGuid(),
            SecurityBookingId = _bookingId,
            SecurityCode = SECURITY_CODE,
            CouponDate = couponDate,
            CouponRate = 12m,
            IssuerAmountReceived = issuerAmountReceived,
            ProcessingStatus = CouponProcessingStatus.Pending,
            Currency = "NGN"
        };

        private PortfolioCategory BuildGlMapping() => new()
        {
            Category = Portfolio_Type_Category.FVPL,
            Sub_Category = Security_Category.FGN_Bonds,
            State = ProductState.Active,
            CBN_NostroAccount = "1004-CBN-NOSTRO",
            FaceValueAccount = "1001-FACE-VALUE",
            NewInvestmentAccount = "1001-INVESTMENT",
            CouponRecievableAccount = "1003-COUPON-REC"
        };
    }
}
