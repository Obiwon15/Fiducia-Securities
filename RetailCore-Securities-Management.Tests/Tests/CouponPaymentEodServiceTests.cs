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
using Securities_Coupon_Pay_Processing_Job;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// Unit tests for CouponPaymentEodService using the established Moq pattern:
    /// mock all repository / journal / log / login boundaries, exercise the
    /// REAL service logic, and assert on captured journals / records / mutated entities.
    ///
    /// Covers the PRD's three payment scenarios (Normal / Partial / Missed) plus the
    /// gating checks the engine performs before it will post anything (Interest Engine
    /// dependency, zero-accrual skip, missing GL mapping) and the no-work path.
    /// </summary>
    public class CouponPaymentEodServiceTests
    {
        private const string INSTRUMENT_NAME = "FGN 12.00% 2028";
        private const string SECURITY_CODE = "FGN-2028-12";

        private readonly Guid _productId = Guid.NewGuid();
        private readonly Guid _bookingId = Guid.NewGuid();
        private readonly Guid _scheduleId = Guid.NewGuid();
        private readonly DateOnly _processingDate = new(2026, 7, 27);
        private readonly DateOnly _maturityDate = new(2028, 1, 31);

        private readonly Mock<IGenericRepository<CouponSchedule>> _scheduleRepo = new();
        private readonly Mock<IGenericRepository<SecurityBooking>> _bookingRepo = new();
        private readonly Mock<IGenericRepository<Product>> _productRepo = new();
        private readonly Mock<IGenericRepository<PortfolioCategory>> _glRepo = new();
        private readonly Mock<IGenericRepository<CouponAccrualAndAmortizationEod>> _accrualRepo = new();
        private readonly Mock<IGenericRepository<CouponPaymentEodRecord>> _eodRecordRepo = new();
        private readonly Mock<IJournalPostService> _journalPostService = new();
        private readonly Mock<IEocLogService> _eocLogService = new();
        private readonly Mock<ILoginService> _loginService = new();
        private readonly Mock<IEodStageService> _eodStage = new();

        private readonly List<JournalPostModel> _capturedJournals = new();
        private readonly List<CouponPaymentEodRecord> _capturedRecords = new();
        private readonly List<EocActivityLogModel> _capturedLogs = new();

        private readonly CouponPaymentEodService _service;

        public CouponPaymentEodServiceTests()
        {
            _journalPostService
                .Setup(s => s.PostJournal(It.IsAny<JournalPostModel>(), It.IsAny<AppUser>(), It.IsAny<string>()))
                .Callback<JournalPostModel, AppUser, string>((j, _, __) => _capturedJournals.Add(j))
                .ReturnsAsync(new JournalPostResponse { value = new Value { transactionId = Guid.NewGuid().ToString() } });

            _loginService
                .Setup(s => s.SystemUserLogin(It.IsAny<EocRequestModel>()))
                .ReturnsAsync(new LoginResponse { access = "test-token", refresh = "test-refresh" });

            _eodRecordRepo
                .Setup(r => r.AddManyAsync(It.IsAny<List<CouponPaymentEodRecord>>()))
                .Callback<List<CouponPaymentEodRecord>>(recs => _capturedRecords.AddRange(recs))
                .ReturnsAsync(0);

            _scheduleRepo
                .Setup(r => r.UpdateRangeAsync(It.IsAny<List<CouponSchedule>>()))
                .ReturnsAsync(0);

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

            _service = new CouponPaymentEodService(
                Mock.Of<ILogger<CouponPaymentEodService>>(),
                _scheduleRepo.Object,
                _bookingRepo.Object,
                _productRepo.Object,
                _glRepo.Object,
                _accrualRepo.Object,
                _eodRecordRepo.Object,
                _journalPostService.Object,
                _eocLogService.Object,
                _loginService.Object,
                _eodStage.Object);
        }

        // ════════════════════════════════════════════════════════════════
        // Scenario: Normal — full coupon received
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task Normal_FullPaymentReceived_PostsJournalAndClearsAccrual()
        {
            var booking = BuildBooking(accruedInterest: 600_000m);
            var schedule = BuildSchedule(issuerAmountReceived: 600_000m);
            WireHappyPath(schedule, booking, accrualExists: true, gl: BuildGlMapping());

            await _service.ProcessAsync(BuildRequest(), CancellationToken.None);

            Assert.Single(_capturedJournals);
            var journal = _capturedJournals[0];
            AssertBalanced(journal);
            Assert.Equal(600_000m, journal.debitEntries.Single().debitAmount);
            Assert.Equal(600_000m, journal.creditEntries.Single().creditAmount);

            Assert.Single(_capturedRecords);
            var record = _capturedRecords[0];
            Assert.Equal(CouponPaymentScenario.Normal, record.PaymentScenario);
            Assert.Equal(CouponPaymentEodStatus.Settled, record.PaymentStatus);
            Assert.Equal(600_000m, record.CouponDue);
            Assert.Equal(600_000m, record.CouponReceived);
            Assert.Equal(0m, record.OutstandingCoupon);

            Assert.Equal(0m, booking.AccruedInterest);
            Assert.Equal(CouponProcessingStatus.Completed, schedule.ProcessingStatus);
        }

        [Fact]
        public async Task Normal_IssuerAmountReceivedNull_DefaultsToFullCouponDue()
        {
            // Spec: when IssuerAmountReceived is not yet populated, treat as full payment of AccruedInterest.
            var booking = BuildBooking(accruedInterest: 250_000m);
            var schedule = BuildSchedule(issuerAmountReceived: null);
            WireHappyPath(schedule, booking, accrualExists: true, gl: BuildGlMapping());

            await _service.ProcessAsync(BuildRequest(), CancellationToken.None);

            var record = Assert.Single(_capturedRecords);
            Assert.Equal(CouponPaymentScenario.Normal, record.PaymentScenario);
            Assert.Equal(250_000m, record.CouponReceived);
            Assert.Equal(0m, booking.AccruedInterest);
        }

        // ════════════════════════════════════════════════════════════════
        // Scenario: Partial — issuer paid less than due
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task Partial_UnderPayment_PostsJournalForReceivedAmountAndLeavesOutstanding()
        {
            var booking = BuildBooking(accruedInterest: 600_000m);
            var schedule = BuildSchedule(issuerAmountReceived: 400_000m);
            WireHappyPath(schedule, booking, accrualExists: true, gl: BuildGlMapping());

            await _service.ProcessAsync(BuildRequest(), CancellationToken.None);

            Assert.Single(_capturedJournals);
            var journal = _capturedJournals[0];
            AssertBalanced(journal);
            Assert.Equal(400_000m, journal.debitEntries.Single().debitAmount);

            var record = Assert.Single(_capturedRecords);
            Assert.Equal(CouponPaymentScenario.Partial, record.PaymentScenario);
            Assert.Equal(CouponPaymentEodStatus.PartiallySettled, record.PaymentStatus);
            Assert.Equal(600_000m, record.CouponDue);
            Assert.Equal(400_000m, record.CouponReceived);
            Assert.Equal(200_000m, record.OutstandingCoupon);

            // Booking's receivable is reduced only by what was actually received.
            Assert.Equal(200_000m, booking.AccruedInterest);

            // No processing errors occurred, so the schedule job itself is marked Completed
            // even though the payment was only partial — PaymentScenario/OutstandingCoupon on
            // the audit record is what tracks the shortfall, not the schedule's job status.
            Assert.Equal(CouponProcessingStatus.Completed, schedule.ProcessingStatus);
        }

        // ════════════════════════════════════════════════════════════════
        // Scenario: Missed — issuer paid nothing
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task Missed_ZeroPaymentFromIssuer_NoJournalPostedAndReceivableStaysOpen()
        {
            var booking = BuildBooking(accruedInterest: 600_000m);
            var schedule = BuildSchedule(issuerAmountReceived: 0m);
            WireHappyPath(schedule, booking, accrualExists: true, gl: BuildGlMapping());

            await _service.ProcessAsync(BuildRequest(), CancellationToken.None);

            Assert.Empty(_capturedJournals);

            var record = Assert.Single(_capturedRecords);
            Assert.Equal(CouponPaymentScenario.Missed, record.PaymentScenario);
            Assert.Equal(CouponPaymentEodStatus.Defaulted, record.PaymentStatus);

            // Receivable must NOT be cleared — the coupon is still owed.
            Assert.Equal(600_000m, booking.AccruedInterest);

            // Job-level failure: schedule flips to Failed and is queued for retry.
            Assert.Equal(CouponProcessingStatus.Failed, schedule.ProcessingStatus);
            Assert.Equal(1, schedule.RetryCount);
        }

        // ════════════════════════════════════════════════════════════════
        // No work to do
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task NoDueSchedules_PublishesNoRecordLogAndWritesNothing()
        {
            _scheduleRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<CouponSchedule, bool>>>()))
                .ReturnsAsync(new List<CouponSchedule>());

            await _service.ProcessAsync(BuildRequest(), CancellationToken.None);

            Assert.Empty(_capturedJournals);
            Assert.Empty(_capturedRecords);
            _eodRecordRepo.Verify(r => r.AddManyAsync(It.IsAny<List<CouponPaymentEodRecord>>()), Times.Never);
            _bookingRepo.Verify(r => r.UpdateRangeAsync(It.IsAny<List<SecurityBooking>>()), Times.Never);

            Assert.Equal(2, _capturedLogs.Count); // Initiated + NoRecord
            Assert.Equal("Initiated", _capturedLogs[0].ActivityStatus);
            Assert.Equal("NoRecord", _capturedLogs[1].ActivityStatus);
            Assert.True(_capturedLogs[1].HasActivityRunEnded);
        }

        [Fact]
        public async Task NoActivePositionsForSchedule_MarksScheduleCompletedWithoutPosting()
        {
            var schedule = BuildSchedule(issuerAmountReceived: 500_000m);

            _scheduleRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<CouponSchedule, bool>>>()))
                .ReturnsAsync(new List<CouponSchedule> { schedule });
            _productRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<Product, bool>>>()))
                .ReturnsAsync(new List<Product> { BuildProduct() });
            _bookingRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityBooking, bool>>>()))
                .ReturnsAsync(new List<SecurityBooking>());

            await _service.ProcessAsync(BuildRequest(), CancellationToken.None);

            Assert.Empty(_capturedJournals);
            Assert.Empty(_capturedRecords);
            Assert.Equal(CouponProcessingStatus.Completed, schedule.ProcessingStatus);
            Assert.True(schedule.IsProcessed);
        }

        // ════════════════════════════════════════════════════════════════
        // Dependency / gating checks
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task InterestEngineAccrualMissing_SkipsPositionWithoutPosting()
        {
            var booking = BuildBooking(accruedInterest: 600_000m);
            var schedule = BuildSchedule(issuerAmountReceived: 600_000m);
            WireHappyPath(schedule, booking, accrualExists: false, gl: BuildGlMapping());

            await _service.ProcessAsync(BuildRequest(), CancellationToken.None);

            Assert.Empty(_capturedJournals);
            var record = Assert.Single(_capturedRecords);
            Assert.Equal(CouponPaymentEodStatus.Skipped, record.PaymentStatus);
            Assert.Equal("Interest Engine accrual record not found for processing date", record.ErrorMessage);

            // Untouched — booking must not be added to the update batch.
            Assert.Equal(600_000m, booking.AccruedInterest);
        }

        [Fact]
        public async Task ZeroAccruedInterest_SkipsPositionWithoutPosting()
        {
            var booking = BuildBooking(accruedInterest: 0m);
            var schedule = BuildSchedule(issuerAmountReceived: 100_000m);
            WireHappyPath(schedule, booking, accrualExists: true, gl: BuildGlMapping());

            await _service.ProcessAsync(BuildRequest(), CancellationToken.None);

            Assert.Empty(_capturedJournals);
            var record = Assert.Single(_capturedRecords);
            Assert.Equal(CouponPaymentEodStatus.Skipped, record.PaymentStatus);
            Assert.Equal("Accrued interest is zero", record.ErrorMessage);
        }

        [Fact]
        public async Task MissingGlMapping_FailsPositionWithoutPosting()
        {
            var booking = BuildBooking(accruedInterest: 600_000m);
            var schedule = BuildSchedule(issuerAmountReceived: 600_000m);
            WireHappyPath(schedule, booking, accrualExists: true, gl: null);

            await _service.ProcessAsync(BuildRequest(), CancellationToken.None);

            Assert.Empty(_capturedJournals);
            var record = Assert.Single(_capturedRecords);
            Assert.Equal(CouponPaymentEodStatus.Failed, record.PaymentStatus);
            Assert.Equal("PortfolioCategory GL mapping not found", record.ErrorMessage);
        }

        // ════════════════════════════════════════════════════════════════
        // Helpers
        // ════════════════════════════════════════════════════════════════

        private EocRequestModel BuildRequest() => new()
        {
            eocRunId = Guid.NewGuid(),
            eocRunName = "CouponPaymentEodTestRun",
            coreBankingDate = _processingDate.ToString("yyyy-MM-dd"),
            branchName = "001"
        };

        private CouponSchedule BuildSchedule(decimal? issuerAmountReceived) => new()
        {
            Id = _scheduleId,
            SecurityBookingId = _bookingId,
            SecurityCode = SECURITY_CODE,
            CouponDate = _processingDate,
            ProcessingStatus = CouponProcessingStatus.Pending,
            IssuerAmountReceived = issuerAmountReceived,
            Currency = "NGN"
        };

        private SecurityBooking BuildBooking(decimal accruedInterest) => new()
        {
            Id = _bookingId,
            ProductId = _productId,
            SecurityCode = SECURITY_CODE,
            SecurityName = INSTRUMENT_NAME,
            FaceValue = 10_000_000m,
            MaturityDate = _maturityDate,
            AccruedInterest = accruedInterest,
            Portfolio_Type_Category = Portfolio_Type_Category.FVPL,
            Currency = "NGN"
        };

        private Product BuildProduct() => new()
        {
            Id = _productId,
            SecurityCode = SECURITY_CODE,
            SecurityName = INSTRUMENT_NAME,
            InstrumentName = "FGN Bonds",
            InterestBearingInstrumentType = Security_Category.FGN_Bonds,
            ISIN = "NGFGN12345",
            MaturityDate = _maturityDate,
            CouponRate = 12m,
            Currency = "NGN"
        };

        private PortfolioCategory BuildGlMapping() => new()
        {
            Category = Portfolio_Type_Category.FVPL,
            Sub_Category = Security_Category.FGN_Bonds,
            CBN_NostroAccount = "1004-CBN-NOSTRO",
            CouponRecievableAccount = "1003-COUPON-REC"
        };

        private CouponAccrualAndAmortizationEod BuildAccrual() => new()
        {
            SecurityBookingId = _bookingId,
            AccrualDate = _processingDate
        };

        /// <summary>
        /// Wires the full chain of repo calls for a single due schedule / single position,
        /// letting each test vary only the accrual-exists and GL-mapping-present toggles.
        /// </summary>
        private void WireHappyPath(CouponSchedule schedule, SecurityBooking booking, bool accrualExists, PortfolioCategory? gl)
        {
            _scheduleRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<CouponSchedule, bool>>>()))
                .ReturnsAsync(new List<CouponSchedule> { schedule });

            _productRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<Product, bool>>>()))
                .ReturnsAsync(new List<Product> { BuildProduct() });

            _bookingRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityBooking, bool>>>()))
                .ReturnsAsync(new List<SecurityBooking> { booking });

            _accrualRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<CouponAccrualAndAmortizationEod, bool>>>()))
                .ReturnsAsync(accrualExists ? BuildAccrual() : null);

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
