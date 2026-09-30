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
    /// Unit tests for SecurityBookingService.GetInstrumentTrades
    /// (GET v1/booking/instrument/{bookingId}/trades — the instrument detail page's Trades tab).
    ///
    /// Covers the fix for CleanPrice: it must be the trade's own booked clean price
    /// (SecurityTransaction.Price), not DirtyPrice - AccruedInterest. That subtraction only
    /// holds when AccruedInterest is itself a price (the counterparty/general booking
    /// pipeline). CASA customer trades (CustomerTradeService) store AccruedInterest as a MONEY
    /// amount instead, which made the subtraction produce a huge negative "clean price".
    /// </summary>
    public class InstrumentTradesTests
    {
        private readonly Mock<IGenericRepository<SecurityBooking>> _bookingRepo = new();
        private readonly Mock<IGenericRepository<SecurityTransaction>> _txnRepo = new();

        private readonly List<SecurityTransaction> _transactions = new();
        private SecurityBooking _booking;

        private readonly Guid _bookingId = Guid.NewGuid();

        public InstrumentTradesTests()
        {
            _bookingRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<SecurityBooking, bool>>>()))
                .ReturnsAsync(() => _booking);

            _txnRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityTransaction, bool>>>()))
                .ReturnsAsync((Expression<Func<SecurityTransaction, bool>> pred) =>
                    _transactions.Where(pred.Compile()).ToList());
        }

        private SecurityTransaction CasaCustomerBuy(decimal price, decimal dirtyPrice, decimal moneyAccrued)
        {
            var t = new SecurityTransaction
            {
                SecurityBookingId = _bookingId,
                BookingTransactionType = BookingTransactionType.Buy,
                BookingType = BookingType.Customer,
                Price = price,
                DirtyPrice = dirtyPrice,
                AccruedInterest = moneyAccrued, // CASA path stores calc.CouponReceivable here — a money amount
                Consideration = 1_009_863m,
                FaceValue = 1_000_000m,
                TradeDate = DateOnly.FromDateTime(DateTime.Today),
                ValueDate = DateOnly.FromDateTime(DateTime.Today),
                Created_At = DateTime.UtcNow,
                TransactionSplitType = SplitType.None,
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
        public async Task CleanPrice_UsesTradePrice_NotDirtyPriceMinusAccruedInterest()
        {
            // Mirrors a real CASA customer buy: DirtyPrice ~100.99 (price-scale), but
            // AccruedInterest stored as the money amount (~9,863) — DirtyPrice - AccruedInterest
            // would be wildly negative if CleanPrice were still computed that way.
            _booking = new SecurityBooking { Id = _bookingId };
            CasaCustomerBuy(price: 100m, dirtyPrice: 100.9863m, moneyAccrued: 9_863m);

            var result = await BuildService().GetInstrumentTrades(
                _bookingId, 1, 10, null, null, null, null, null, null, null!);

            var row = Assert.Single(result.Data.Trades);
            Assert.Equal(100m, row.CleanPrice);
            Assert.True(row.CleanPrice > 0);
        }
    }
}
