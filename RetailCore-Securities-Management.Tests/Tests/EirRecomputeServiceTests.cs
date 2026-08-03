using Microsoft.Extensions.Logging;
using Moq;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.EirRecomputeFeature;
using RetailCore_Securities_Management.Service.Features.EocLogFeature;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using Xunit;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// Unit tests for EirRecomputeService using the established Moq pattern.
    /// BondsCalculator.ComputePortfolioEir is REAL (not mocked) — an at-par booking
    /// (BookValue == FaceValue) is used for the happy path since a par-priced bond's
    /// yield equals its coupon rate exactly, guaranteeing the internal PV-tolerance
    /// check converges without needing to fake the numerical solver.
    /// </summary>
    public class EirRecomputeServiceTests
    {
        private const string SECURITY_CODE = "FGN-2028-12";
        private readonly Guid _productId = Guid.NewGuid();
        private readonly Guid _bookingId = Guid.NewGuid();
        private readonly Guid _subPortfolioId = Guid.NewGuid();
        private readonly DateOnly _businessDate = new(2026, 7, 27);
        private readonly DateOnly _maturityDate = new(2028, 1, 31);
        private const string BatchId = "TESTBATCH-001";

        private readonly Mock<IGenericRepository<SecurityBooking>> _bookingRepo = new();
        private readonly Mock<IGenericRepository<Product>> _productRepo = new();
        private readonly Mock<IGenericRepository<PortfolioCategory>> _glRepo = new();
        private readonly Mock<IGenericRepository<SubPortfolio>> _subPortfolioRepo = new();
        private readonly Mock<IGenericRepository<EirRecomputeAuditLog>> _auditRepo = new();
        private readonly Mock<IEocLogService> _eocLogService = new();

        private readonly List<EirRecomputeAuditLog> _capturedAudits = new();
        private readonly List<EocActivityLogModel> _capturedLogs = new();

        private readonly EirRecomputeService _service;

        public EirRecomputeServiceTests()
        {
            _auditRepo
                .Setup(r => r.AddAsync(It.IsAny<EirRecomputeAuditLog>()))
                .Callback<EirRecomputeAuditLog>(a => _capturedAudits.Add(a))
                .ReturnsAsync((EirRecomputeAuditLog a) => a);

            _bookingRepo
                .Setup(r => r.UpdateAsync(It.IsAny<SecurityBooking>()))
                .Returns(Task.CompletedTask);

            _eocLogService
                .Setup(s => s.PublishEocActivityLog(It.IsAny<EocActivityLogModel>()))
                .Callback<EocActivityLogModel>(m => _capturedLogs.Add(m))
                .Returns(Task.CompletedTask);

            _service = new EirRecomputeService(
                _bookingRepo.Object,
                _productRepo.Object,
                _glRepo.Object,
                _subPortfolioRepo.Object,
                _auditRepo.Object,
                _eocLogService.Object,
                Mock.Of<ILogger<EirRecomputeService>>());
        }

        // ════════════════════════════════════════════════════════════════
        // Happy path
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task AtParBooking_RecomputesEirToCouponRateAndClearsFlag()
        {
            var booking = BuildBooking(bookValue: 10_000_000m, faceValue: 10_000_000m, subPortfolioId: null);
            WireCommon(booking, product: BuildProduct(), gl: BuildGlMapping());

            var result = await _service.RecomputeAsync(_businessDate, BatchId, BuildRequest());

            Assert.Equal(1, result.SuccessCount);
            Assert.Equal(0, result.FailedCount);
            Assert.Equal(0, result.SkippedCount);

            // Par bond: yield == coupon rate (12%) to high precision.
            Assert.Equal(0.12m, Math.Round(booking.PortfolioEIR, 2));
            Assert.False(booking.EIR_Recompute_Flag);
            Assert.Equal(_businessDate, booking.EIR_Last_Recompute_Date);

            var audit = Assert.Single(_capturedAudits);
            Assert.Equal(EirRecomputeStatus.Success, audit.Status);
            Assert.Equal(booking.Id, audit.BookingId);
            Assert.Equal(0m, audit.PreviousEIR);
            Assert.Equal(0.12m, Math.Round(audit.NewEIR, 2));
            Assert.Equal((_maturityDate.DayNumber - _businessDate.DayNumber), audit.RemainingTenorDays);
        }

        [Fact]
        public async Task ActiveSubPortfolio_DoesNotBlockRecompute()
        {
            var booking = BuildBooking(bookValue: 10_000_000m, faceValue: 10_000_000m, subPortfolioId: _subPortfolioId);
            WireCommon(booking, product: BuildProduct(), gl: BuildGlMapping());
            _subPortfolioRepo
                .Setup(r => r.GetByIdAsync(_subPortfolioId))
                .ReturnsAsync(new SubPortfolio { Id = _subPortfolioId, Status = SubPortfolioStatus.Active });

            var result = await _service.RecomputeAsync(_businessDate, BatchId, BuildRequest());

            Assert.Equal(1, result.SuccessCount);
            Assert.False(booking.EIR_Recompute_Flag);
        }

        // ════════════════════════════════════════════════════════════════
        // No work to do
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task NoFlaggedHoldings_PublishesNoRecordAndWritesNoAudit()
        {
            _bookingRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityBooking, bool>>>()))
                .ReturnsAsync(new List<SecurityBooking>());

            var result = await _service.RecomputeAsync(_businessDate, BatchId, BuildRequest());

            Assert.Equal(0, result.SuccessCount + result.FailedCount + result.SkippedCount);
            Assert.Empty(_capturedAudits);

            Assert.Equal(2, _capturedLogs.Count);
            Assert.Equal("Initiated", _capturedLogs[0].ActivityStatus);
            Assert.Equal("NoRecord", _capturedLogs[1].ActivityStatus);
        }

        // ════════════════════════════════════════════════════════════════
        // Failed — retry-eligible (flag stays TRUE)
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task ProductNotFound_FailsHoldingAndKeepsFlagSetForRetry()
        {
            var booking = BuildBooking(bookValue: 10_000_000m, faceValue: 10_000_000m, subPortfolioId: null);
            _bookingRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityBooking, bool>>>()))
                .ReturnsAsync(new List<SecurityBooking> { booking });
            _productRepo
                .Setup(r => r.GetByIdAsync(_productId))
                .ReturnsAsync((Product)null);

            var result = await _service.RecomputeAsync(_businessDate, BatchId, BuildRequest());

            Assert.Equal(1, result.FailedCount);
            var audit = Assert.Single(_capturedAudits);
            Assert.Equal(EirRecomputeStatus.Failed, audit.Status);
            Assert.Contains("not found", audit.FailureReason);

            // Flag must remain TRUE so the next run retries this holding — FailHolding never touches it.
            Assert.True(booking.EIR_Recompute_Flag);
            _bookingRepo.Verify(r => r.UpdateAsync(It.IsAny<SecurityBooking>()), Times.Never);
        }

        [Fact]
        public async Task MissingOrInactiveGlMapping_FailsHoldingAndKeepsFlagSetForRetry()
        {
            var booking = BuildBooking(bookValue: 10_000_000m, faceValue: 10_000_000m, subPortfolioId: null);
            WireCommon(booking, product: BuildProduct(), gl: null);

            var result = await _service.RecomputeAsync(_businessDate, BatchId, BuildRequest());

            Assert.Equal(1, result.FailedCount);
            var audit = Assert.Single(_capturedAudits);
            Assert.Equal(EirRecomputeStatus.Failed, audit.Status);
            Assert.Contains("GL mapping not found or inactive", audit.FailureReason);
            Assert.True(booking.EIR_Recompute_Flag);
        }

        [Fact]
        public async Task InactiveSubPortfolio_FailsHoldingAndKeepsFlagSetForRetry()
        {
            var booking = BuildBooking(bookValue: 10_000_000m, faceValue: 10_000_000m, subPortfolioId: _subPortfolioId);
            WireCommon(booking, product: BuildProduct(), gl: BuildGlMapping());
            _subPortfolioRepo
                .Setup(r => r.GetByIdAsync(_subPortfolioId))
                .ReturnsAsync(new SubPortfolio { Id = _subPortfolioId, Status = SubPortfolioStatus.Inactive });

            var result = await _service.RecomputeAsync(_businessDate, BatchId, BuildRequest());

            Assert.Equal(1, result.FailedCount);
            var audit = Assert.Single(_capturedAudits);
            Assert.Contains("not found or inactive", audit.FailureReason);
            Assert.True(booking.EIR_Recompute_Flag);
        }

        // ════════════════════════════════════════════════════════════════
        // Skipped — structural, flag CLEARED (no retry benefit)
        // ════════════════════════════════════════════════════════════════

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        public async Task MissingOrZeroCouponRate_SkipsHoldingAndClearsFlag(decimal couponRate)
        {
            var booking = BuildBooking(bookValue: 10_000_000m, faceValue: 10_000_000m, subPortfolioId: null);
            var product = BuildProduct();
            product.CouponRate = couponRate;
            WireCommon(booking, product, gl: BuildGlMapping());

            var result = await _service.RecomputeAsync(_businessDate, BatchId, BuildRequest());

            Assert.Equal(1, result.SkippedCount);
            Assert.False(booking.EIR_Recompute_Flag);
            var audit = Assert.Single(_capturedAudits);
            Assert.Contains("CouponRate missing/zero", audit.FailureReason);
        }

        [Fact]
        public async Task MaturedInstrument_SkipsHoldingAndClearsFlag()
        {
            var booking = BuildBooking(bookValue: 10_000_000m, faceValue: 10_000_000m, subPortfolioId: null);
            var product = BuildProduct();
            product.MaturityDate = _businessDate; // matures today -> <= businessDate
            WireCommon(booking, product, gl: BuildGlMapping());

            var result = await _service.RecomputeAsync(_businessDate, BatchId, BuildRequest());

            Assert.Equal(1, result.SkippedCount);
            Assert.False(booking.EIR_Recompute_Flag);
            var audit = Assert.Single(_capturedAudits);
            Assert.Contains("matured", audit.FailureReason);
        }

        // ════════════════════════════════════════════════════════════════
        // Cron-trigger (model == null) must not publish to the activity log
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task ModelNull_NeverPublishesActivityLog()
        {
            var booking = BuildBooking(bookValue: 10_000_000m, faceValue: 10_000_000m, subPortfolioId: null);
            WireCommon(booking, product: BuildProduct(), gl: BuildGlMapping());

            await _service.RecomputeAsync(_businessDate, BatchId, model: null);

            _eocLogService.Verify(s => s.PublishEocActivityLog(It.IsAny<EocActivityLogModel>()), Times.Never);
        }

        // ════════════════════════════════════════════════════════════════
        // Helpers
        // ════════════════════════════════════════════════════════════════

        private EocRequestModel BuildRequest() => new()
        {
            eocRunId = Guid.NewGuid(),
            coreBankingDate = _businessDate.ToString("yyyy-MM-dd")
        };

        private SecurityBooking BuildBooking(decimal bookValue, decimal faceValue, Guid? subPortfolioId) => new()
        {
            Id = _bookingId,
            ProductId = _productId,
            SecurityCode = SECURITY_CODE,
            Portfolio_Type_Category = Portfolio_Type_Category.FVPL,
            SubPortfolioId = subPortfolioId,
            BookValue = bookValue,
            FaceValue = faceValue,
            PortfolioEIR = 0m,
            EIR_Recompute_Flag = true
        };

        private Product BuildProduct() => new()
        {
            Id = _productId,
            SecurityCode = SECURITY_CODE,
            InstrumentName = "FGN Bonds",
            MaturityDate = _maturityDate,
            CouponRate = 12m,
            CouponFrequency = SecurityPurchaseIntervals.SemiAnnually,
            CountBasis = CountBasis.Actual_Actual
        };

        private PortfolioCategory BuildGlMapping() => new()
        {
            Category = Portfolio_Type_Category.FVPL,
            Sub_Category = Security_Category.FGN_Bonds,
            State = ProductState.Active
        };

        /// <summary>Wires booking/product/GL-mapping repo calls for a single flagged holding.</summary>
        private void WireCommon(SecurityBooking booking, Product product, PortfolioCategory? gl)
        {
            _bookingRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityBooking, bool>>>()))
                .ReturnsAsync(new List<SecurityBooking> { booking });
            _productRepo
                .Setup(r => r.GetByIdAsync(_productId))
                .ReturnsAsync(product);
            _glRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<PortfolioCategory, bool>>>()))
                .ReturnsAsync(gl != null ? new List<PortfolioCategory> { gl } : new List<PortfolioCategory>());
        }
    }
}
