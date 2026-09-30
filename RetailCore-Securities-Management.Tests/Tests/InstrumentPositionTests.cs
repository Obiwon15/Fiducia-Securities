using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Moq;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.BookingFeature;
using Xunit;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// Unit tests for SecurityBookingService.GetInstrumentPosition
    /// (GET v1/booking/instrument/{bookingId}/position — the Position tab's purchase history).
    ///
    /// Covers the fix for the WeightedEIRComputation field: it must reflect the position's own
    /// PortfolioEIR (the same value the sub-portfolio/portfolio endpoints weight into their
    /// "weighted average EIR" figures), not the nominal CouponRate stamped on each purchase
    /// transaction — those only coincide for a bond bought exactly at par.
    /// </summary>
    public class InstrumentPositionTests
    {
        private readonly Mock<IGenericRepository<SecurityBooking>> _bookingRepo = new();
        private readonly Mock<IGenericRepository<SecurityTransaction>> _txnRepo = new();

        private readonly List<SecurityTransaction> _transactions = new();
        private SecurityBooking _booking;

        private readonly Guid _bookingId = Guid.NewGuid();

        public InstrumentPositionTests()
        {
            _bookingRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<SecurityBooking, bool>>>()))
                .ReturnsAsync(() => _booking);

            _txnRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityTransaction, bool>>>()))
                .ReturnsAsync((Expression<Func<SecurityTransaction, bool>> pred) =>
                    _transactions.Where(pred.Compile()).ToList());
        }

        private SecurityTransaction Purchase(decimal couponRate, decimal bookValue = 1_000_000m)
        {
            var t = new SecurityTransaction
            {
                SecurityBookingId = _bookingId,
                BookingTransactionType = BookingTransactionType.Buy,
                BookValue = bookValue,
                CouponRate = couponRate,
                Created_At = DateTime.UtcNow,
                ValueDate = DateOnly.FromDateTime(DateTime.Today),
            };
            _transactions.Add(t);
            return t;
        }

        private SecurityBookingService BuildService() => new SecurityBookingService(
            _bookingRepo.Object,   // repo
            null!,                 // repoRequest
            null!,                 // activitylogService
            null!,                 // accountingEntry
            null!,                 // calculator
            null!,                 // repoProduct
            null!,                 // bookingRequestService
            _txnRepo.Object,       // repoSecurityTransaction
            null!,                 // repoCouponSchedule
            null!,                 // repoCustomerPortfolio
            null!,                 // bondCalculationService
            null!,                 // discountCalculatorService
            null!,                 // env
            null!,                 // httpContextAccessor
            null!,                 // htppHelper
            null!,                 // loginService
            Mock.Of<ILogger<SecurityBookingService>>(),
            null!,                 // repoSubPortfolio
            null!,                 // repoMtmInstrument
            null!,                 // repoGLMapping
            null!,                 // repoSubAccount
            null!);                // repoValuationEod

        [Fact]
        public async Task WeightedEIRComputation_UsesBookingPortfolioEir_NotTransactionCouponRate()
        {
            // A premium purchase: coupon rate (12%) and the solved EIR (9.5%) legitimately differ.
            _booking = new SecurityBooking { Id = _bookingId, PortfolioEIR = 0.095m };
            Purchase(couponRate: 12m);

            var result = await BuildService().GetInstrumentPosition(_bookingId, 1, 10, null, null, null!);

            var row = Assert.Single(result.Data.Purchases);
            // PortfolioEIR fraction 0.095 is surfaced ×100 as a percentage = 9.5.
            Assert.Equal(9.5m, row.WeightedEIRComputation);
            Assert.NotEqual(12m, row.WeightedEIRComputation);
        }

        [Fact]
        public async Task WeightedEIRComputation_IsSameAcrossAllRows_ForOnePosition()
        {
            // The EIR is a position-level figure — every purchase row on the same booking shares it,
            // even though each purchase's own coupon rate could differ trade to trade.
            _booking = new SecurityBooking { Id = _bookingId, PortfolioEIR = 0.1123m };
            Purchase(couponRate: 12m);
            Purchase(couponRate: 10m);

            var result = await BuildService().GetInstrumentPosition(_bookingId, 1, 10, null, null, null!);

            Assert.Equal(2, result.Data.Purchases.Count);
            // PortfolioEIR fraction 0.1123 surfaced ×100 as a percentage = 11.23, shared across rows.
            Assert.All(result.Data.Purchases, r => Assert.Equal(11.23m, r.WeightedEIRComputation));
        }

        [Fact]
        public async Task WeightedEIRComputation_DefaultsToZero_WhenBookingNotFound()
        {
            _booking = null;
            Purchase(couponRate: 12m);

            var result = await BuildService().GetInstrumentPosition(_bookingId, 1, 10, null, null, null!);

            var row = Assert.Single(result.Data.Purchases);
            Assert.Equal(0m, row.WeightedEIRComputation);
        }
    }
}
