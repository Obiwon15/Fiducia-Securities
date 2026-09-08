using Microsoft.Extensions.Logging;
using Moq;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.EocLogFeature;
using RetailCore_Securities_Management.Service.Features.EodStageFeature;
using Securities_Snapshot_Freeze_Job.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using Xunit;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// Unit tests for SnapshotFreezeService — the final EOD control gate.
    /// _bookingRepo.GetAsync is wired to compile-and-filter against a shared in-memory list
    /// since the production code queries it three different ways (negative-face-value scan,
    /// missing-price scan, "all non-deleted for snapshotting") that must not cross-contaminate.
    /// </summary>
    public class SnapshotFreezeServiceTests
    {
        private readonly Guid _bookingId = Guid.NewGuid();
        private readonly Guid _productId = Guid.NewGuid();
        private readonly DateOnly _businessDate = new(2026, 7, 27);

        private readonly Mock<IGenericRepository<SecurityBooking>> _bookingRepo = new();
        private readonly Mock<IGenericRepository<Product>> _productRepo = new();
        private readonly Mock<IGenericRepository<SubPortfolio>> _subPortfolioRepo = new();
        private readonly Mock<IGenericRepository<SecurityTransaction>> _transactionRepo = new();
        private readonly Mock<IGenericRepository<CouponAccrualAndAmortizationEod>> _interestEngineRepo = new();
        private readonly Mock<IGenericRepository<SecurityValuationEodEntry>> _valuationRepo = new();
        private readonly Mock<IGenericRepository<OciRecyclingRecord>> _ociRecyclingRepo = new();
        private readonly Mock<IGenericRepository<CouponPaymentEodRecord>> _couponPaymentRepo = new();
        private readonly Mock<IGenericRepository<SecurityMaturityEodJob>> _maturityJobRepo = new();
        private readonly Mock<IGenericRepository<EirRecomputeAuditLog>> _eirAuditRepo = new();
        private readonly Mock<IGenericRepository<PositionSnapshot>> _positionSnapshotRepo = new();
        private readonly Mock<IGenericRepository<PortfolioSnapshot>> _portfolioSnapshotRepo = new();
        private readonly Mock<IGenericRepository<SubPortfolioSnapshot>> _subPortfolioSnapshotRepo = new();
        private readonly Mock<IGenericRepository<GlAccountSnapshot>> _glSnapshotRepo = new();
        private readonly Mock<IGenericRepository<BusinessDateFreeze>> _freezeRepo = new();
        private readonly Mock<IEocLogService> _eocLogService = new();
        private readonly Mock<IEodStageService> _eodStage = new();

        private readonly List<SecurityBooking> _allBookings = new();
        private readonly List<PositionSnapshot> _capturedPositions = new();
        private readonly List<PortfolioSnapshot> _capturedPortfolios = new();
        private readonly List<PositionSnapshot> _deletedPositions = new();
        private readonly List<BusinessDateFreeze> _capturedFreezeUpdates = new();
        private readonly List<EocActivityLogModel> _capturedLogs = new();

        private readonly SnapshotFreezeService _service;

        public SnapshotFreezeServiceTests()
        {
            _freezeRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<BusinessDateFreeze, bool>>>()))
                .ReturnsAsync((BusinessDateFreeze)null);
            _freezeRepo.Setup(r => r.AddAsync(It.IsAny<BusinessDateFreeze>())).ReturnsAsync((BusinessDateFreeze f) => f);
            _freezeRepo
                .Setup(r => r.UpdateAsync(It.IsAny<BusinessDateFreeze>()))
                .Callback<BusinessDateFreeze>(f => _capturedFreezeUpdates.Add(f))
                .Returns(Task.CompletedTask);

            _bookingRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityBooking, bool>>>()))
                .Returns<Expression<Func<SecurityBooking, bool>>>(predicate =>
                    Task.FromResult(_allBookings.Where(predicate.Compile()).ToList()));

            _productRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<Product, bool>>>()))
                .ReturnsAsync(new List<Product> { BuildProduct() });

            _subPortfolioRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SubPortfolio, bool>>>()))
                .ReturnsAsync(new List<SubPortfolio>());

            _transactionRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityTransaction, bool>>>()))
                .ReturnsAsync(new List<SecurityTransaction>());

            // Interest Engine: satisfied by default (one record for today) -- the only
            // hard-blocking dependency. Overridden for the dependency-gate test.
            _interestEngineRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<CouponAccrualAndAmortizationEod, bool>>>()))
                .ReturnsAsync(new List<CouponAccrualAndAmortizationEod>
                {
                    new() { SecurityBookingId = _bookingId, AccrualDate = _businessDate, OpeningBookValue = 10_000_000m, ClosingBookValue = 10_000_000m }
                });

            _valuationRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityValuationEodEntry, bool>>>()))
                .ReturnsAsync(new List<SecurityValuationEodEntry>());
            _ociRecyclingRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<OciRecyclingRecord, bool>>>()))
                .ReturnsAsync(new List<OciRecyclingRecord>());
            _couponPaymentRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<CouponPaymentEodRecord, bool>>>()))
                .ReturnsAsync(new List<CouponPaymentEodRecord>());
            _maturityJobRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityMaturityEodJob, bool>>>()))
                .ReturnsAsync(new List<SecurityMaturityEodJob>());
            _eirAuditRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<EirRecomputeAuditLog, bool>>>()))
                .ReturnsAsync(new List<EirRecomputeAuditLog>());

            _positionSnapshotRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<PositionSnapshot, bool>>>()))
                .ReturnsAsync(new List<PositionSnapshot>());
            _positionSnapshotRepo
                .Setup(r => r.AddManyAsync(It.IsAny<List<PositionSnapshot>>()))
                .Callback<List<PositionSnapshot>>(p => _capturedPositions.AddRange(p))
                .ReturnsAsync(0);
            _positionSnapshotRepo
                .Setup(r => r.DeleteAsync(It.IsAny<PositionSnapshot>()))
                .Callback<PositionSnapshot>(p => _deletedPositions.Add(p))
                .Returns(Task.CompletedTask);

            _portfolioSnapshotRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<PortfolioSnapshot, bool>>>()))
                .ReturnsAsync(new List<PortfolioSnapshot>());
            _portfolioSnapshotRepo
                .Setup(r => r.AddManyAsync(It.IsAny<List<PortfolioSnapshot>>()))
                .Callback<List<PortfolioSnapshot>>(p => _capturedPortfolios.AddRange(p))
                .ReturnsAsync(0);
            _portfolioSnapshotRepo.Setup(r => r.DeleteAsync(It.IsAny<PortfolioSnapshot>())).Returns(Task.CompletedTask);

            _subPortfolioSnapshotRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SubPortfolioSnapshot, bool>>>()))
                .ReturnsAsync(new List<SubPortfolioSnapshot>());
            _subPortfolioSnapshotRepo
                .Setup(r => r.AddManyAsync(It.IsAny<List<SubPortfolioSnapshot>>()))
                .ReturnsAsync(0);
            _subPortfolioSnapshotRepo.Setup(r => r.DeleteAsync(It.IsAny<SubPortfolioSnapshot>())).Returns(Task.CompletedTask);

            _glSnapshotRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<GlAccountSnapshot, bool>>>()))
                .ReturnsAsync(new List<GlAccountSnapshot>());
            _glSnapshotRepo.Setup(r => r.AddManyAsync(It.IsAny<List<GlAccountSnapshot>>())).ReturnsAsync(0);
            _glSnapshotRepo.Setup(r => r.DeleteAsync(It.IsAny<GlAccountSnapshot>())).Returns(Task.CompletedTask);

            _eocLogService
                .Setup(s => s.PublishEocActivityLog(It.IsAny<EocActivityLogModel>()))
                .Callback<EocActivityLogModel>(m => _capturedLogs.Add(m))
                .Returns(Task.CompletedTask);

            _eodStage
                .Setup(s => s.CheckDependenciesAsync(It.IsAny<EodStage>(), It.IsAny<DateOnly>()))
                .ReturnsAsync(new EodDependencyCheck { CanRun = true });

            _service = new SnapshotFreezeService(
                Mock.Of<ILogger<SnapshotFreezeService>>(),
                _bookingRepo.Object,
                _productRepo.Object,
                _subPortfolioRepo.Object,
                _transactionRepo.Object,
                _interestEngineRepo.Object,
                _valuationRepo.Object,
                _ociRecyclingRepo.Object,
                _couponPaymentRepo.Object,
                _maturityJobRepo.Object,
                _eirAuditRepo.Object,
                _positionSnapshotRepo.Object,
                _portfolioSnapshotRepo.Object,
                _subPortfolioSnapshotRepo.Object,
                _glSnapshotRepo.Object,
                _freezeRepo.Object,
                _eocLogService.Object,
                _eodStage.Object);

            _allBookings.Add(BuildBooking());
        }

        // ════════════════════════════════════════════════════════════════
        // Clean run
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task NoBlockingIssues_BuildsSnapshotsAndFreezesTheDate()
        {
            await _service.ProcessAsync(BuildRequest());

            var freeze = Assert.Single(_capturedFreezeUpdates.Where(f => f.FreezeStatus == FreezeStatus.Frozen));
            Assert.Equal(SnapshotStatus.Completed, freeze.SnapshotStatus);
            Assert.Equal(BusinessDateStatus.Frozen, freeze.BusinessDateStatus);
            Assert.Equal(1, freeze.SnapshotVersion);
            Assert.NotNull(freeze.FrozenAt);
            Assert.Null(freeze.FailureReason);

            var position = Assert.Single(_capturedPositions);
            Assert.Equal(10_000_000m, position.ClosingFaceValue);
            Assert.Equal(FinalPositionStatus.Active, position.FinalPositionStatus);

            Assert.Single(_capturedPortfolios);
            Assert.Contains(_capturedLogs, l => l.ActivityStatus == "Successful");
        }

        // ════════════════════════════════════════════════════════════════
        // Blocking exceptions
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task FailedValuationPosting_BlocksFreezeAndRecordsReason()
        {
            // §7.1 — a FVPL/FVOCI holding whose CURRENT ValuationStatus is Failed for the business date
            // blocks the freeze. The scan reads the booking's retry-stable ValuationStatus, NOT the
            // append-only SecurityValuationEodEntry rows (which would keep a stale failure after a
            // successful re-value).
            _allBookings[0].ValuationStatus = ValuationStatus.Failed;
            _allBookings[0].ValuationDate = _businessDate;

            await _service.ProcessAsync(BuildRequest());

            var freeze = Assert.Single(_capturedFreezeUpdates.Where(f => f.SnapshotStatus == SnapshotStatus.Failed));
            Assert.Equal(FreezeStatus.NotFrozen, freeze.FreezeStatus);
            Assert.Contains("failed valuation posting", freeze.FailureReason);

            Assert.Empty(_capturedPositions); // never reached snapshot construction
            Assert.Contains(_capturedLogs, l => l.ActivityStatus == "Failed");
        }

        [Fact]
        public async Task SkippedValuation_DoesNotBlockFreeze()
        {
            // A holding SKIPPED because no market price was uploaded for the day (MTM's no-price policy) is
            // a clean, expected state — it must NOT block the freeze the way a Failed valuation does. The
            // §7.2 scan blocks only on ValuationStatus.Failed, so a Skipped holding for the business date
            // still freezes normally. Mirrors FailedValuationPosting_BlocksFreeze, but with Skipped.
            _allBookings[0].ValuationStatus = ValuationStatus.Skipped;
            _allBookings[0].ValuationDate = _businessDate;

            await _service.ProcessAsync(BuildRequest());

            var freeze = Assert.Single(_capturedFreezeUpdates.Where(f => f.FreezeStatus == FreezeStatus.Frozen));
            Assert.Equal(SnapshotStatus.Completed, freeze.SnapshotStatus);
            Assert.Equal(BusinessDateStatus.Frozen, freeze.BusinessDateStatus);
            Assert.Null(freeze.FailureReason);
            Assert.Contains(_capturedLogs, l => l.ActivityStatus == "Successful");
        }

        [Fact]
        public async Task InterestEngineDidNotRunToday_HardBlocksFreeze()
        {
            _interestEngineRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<CouponAccrualAndAmortizationEod, bool>>>()))
                .ReturnsAsync(new List<CouponAccrualAndAmortizationEod>());

            await _service.ProcessAsync(BuildRequest());

            var freeze = Assert.Single(_capturedFreezeUpdates.Where(f => f.SnapshotStatus == SnapshotStatus.Failed));
            Assert.Contains("Interest Engine has not produced any accrual record", freeze.FailureReason);
            Assert.Empty(_capturedPositions);
        }

        [Fact]
        public async Task SubPortfolioTotalsDisagreeWithSummedPositions_SelfHealsInsteadOfBlocking()
        {
            // §7.5 — the stored SubPortfolio aggregate drifts from the true summed positions every EOD
            // (the Interest Engine mutates each booking's BookValue daily but never the aggregate). A
            // PLAUSIBLE drift is SELF-HEALED — Snapshot recomputes the aggregate from the authoritative
            // position snapshots and persists it — rather than blocking the freeze. (Only an implausibly
            // large sum, i.e. corrupt booking data, still blocks.)
            var subPortfolioId = Guid.NewGuid();
            _allBookings[0].SubPortfolioId = subPortfolioId;

            _subPortfolioRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SubPortfolio, bool>>>()))
                .ReturnsAsync(new List<SubPortfolio>
                {
                    // Stored TotalFaceValue (999,999,999) has drifted from the true summed 10,000,000.
                    new() { Id = subPortfolioId, SubPortfolioName = "SUB-1", TotalFaceValue = 999_999_999m, TotalBookValue = 10_000_000m }
                });

            var healed = new List<SubPortfolio>();
            _subPortfolioRepo
                .Setup(r => r.UpdateRangeAsync(It.IsAny<List<SubPortfolio>>()))
                .Callback<List<SubPortfolio>>(list => healed.AddRange(list))
                .ReturnsAsync(0);

            await _service.ProcessAsync(BuildRequest());

            // NOT blocked — the freeze completes and the aggregate is corrected in place.
            Assert.DoesNotContain(_capturedFreezeUpdates, f => f.SnapshotStatus == SnapshotStatus.Failed);
            var freeze = Assert.Single(_capturedFreezeUpdates.Where(f => f.FreezeStatus == FreezeStatus.Frozen));
            Assert.True(freeze.PositionToSubPortfolioReconciled);
            Assert.Contains("Self-healed", freeze.ReconciliationDetails);

            // The drifted aggregate was recomputed from the summed positions (10,000,000) and persisted.
            var corrected = Assert.Single(healed);
            Assert.Equal(subPortfolioId, corrected.Id);
            Assert.Equal(10_000_000m, corrected.TotalFaceValue);
        }

        // ════════════════════════════════════════════════════════════════
        // Idempotency + retry
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task AlreadyFrozenDate_ReturnsImmediatelyWithoutReprocessing()
        {
            _freezeRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<BusinessDateFreeze, bool>>>()))
                .ReturnsAsync(new BusinessDateFreeze
                {
                    BusinessDate = _businessDate,
                    FreezeStatus = FreezeStatus.Frozen,
                    SnapshotVersion = 2
                });

            await _service.ProcessAsync(BuildRequest());

            Assert.Empty(_capturedPositions);
            _freezeRepo.Verify(r => r.UpdateAsync(It.IsAny<BusinessDateFreeze>()), Times.Never);
            Assert.Contains(_capturedLogs, l => l.LogMessage.Contains("already frozen (version 2)"));
        }

        [Fact]
        public async Task RetryAfterPriorFailure_SupersedesOldSnapshotsAndBumpsVersion()
        {
            _freezeRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<BusinessDateFreeze, bool>>>()))
                .ReturnsAsync(new BusinessDateFreeze
                {
                    Id = Guid.NewGuid(),
                    BusinessDate = _businessDate,
                    FreezeStatus = FreezeStatus.NotFrozen,
                    SnapshotStatus = SnapshotStatus.Failed,
                    SnapshotVersion = 1
                });

            var priorPosition = new PositionSnapshot { Id = Guid.NewGuid(), BusinessDate = _businessDate, SnapshotVersion = 1 };
            _positionSnapshotRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<PositionSnapshot, bool>>>()))
                .ReturnsAsync(new List<PositionSnapshot> { priorPosition });

            await _service.ProcessAsync(BuildRequest());

            Assert.Contains(priorPosition, _deletedPositions); // superseded before the new row was added
            Assert.Single(_capturedPositions); // the fresh row for this attempt

            // Same freeze object is updated twice (InProgress stamp, then final Frozen stamp) --
            // take the last captured state, since both list entries share the one mutated reference.
            var freeze = _capturedFreezeUpdates.Last();
            Assert.Equal(FreezeStatus.Frozen, freeze.FreezeStatus);
            Assert.Equal(2, freeze.SnapshotVersion);
        }

        // ════════════════════════════════════════════════════════════════
        // Helpers
        // ════════════════════════════════════════════════════════════════

        private EocRequestModel BuildRequest() => new()
        {
            eocRunId = Guid.NewGuid(),
            coreBankingDate = _businessDate.ToString("yyyy-MM-dd")
        };

        private SecurityBooking BuildBooking() => new()
        {
            Id = _bookingId,
            ProductId = _productId,
            SecurityCode = "FGN-2028-12",
            FaceValue = 10_000_000m,
            BookValue = 10_000_000m,
            Position = 10_000_000m,
            Currency = "NGN",
            Portfolio_Type_Category = Portfolio_Type_Category.FVPL,
            ProductType = ProductType.InterestBearing,
            Deleted = false
        };

        private Product BuildProduct() => new()
        {
            Id = _productId,
            SecurityCode = "FGN-2028-12",
            InstrumentName = "FGN Bonds",
            ISIN = "NGFGN12345",
            Issuer = "FGN"
        };
    }
}
