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
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.BookingFeature;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using Xunit;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// GET v1/booking/portfolio/{category} (SecurityBookingService.GetPortfolioDetail) — Sub-Portfolios table.
    /// A sub-portfolio gets a row when it has trade history in the category, not only while it holds a
    /// live position: when a short is fully covered and no long is created, the position goes flat but the
    /// sub-portfolio must stay visible (zero balances, the cover's realized P&amp;L).
    /// </summary>
    public class PortfolioDetailSubPortfolioVisibilityTests
    {
        private readonly Mock<IGenericRepository<SecurityBooking>> _bookingRepo = new();
        private readonly Mock<IGenericRepository<SecurityTransaction>> _txnRepo = new();
        private readonly Mock<IGenericRepository<Product>> _productRepo = new();
        private readonly Mock<IGenericRepository<MarkToMarketInstrument>> _mtmRepo = new();
        private readonly Mock<IGenericRepository<SubPortfolio>> _subPortfolioRepo = new();

        private readonly List<SecurityBooking> _bookings = new();
        private readonly List<SecurityTransaction> _transactions = new();
        private readonly List<SubPortfolio> _subPortfolios = new();

        public PortfolioDetailSubPortfolioVisibilityTests()
        {
            _bookingRepo
                .Setup(r => r.GetAllQueryable(
                    It.IsAny<Expression<Func<SecurityBooking, bool>>>(),
                    It.IsAny<Func<IQueryable<SecurityBooking>, IOrderedQueryable<SecurityBooking>>>(),
                    It.IsAny<Expression<Func<SecurityBooking, object>>[]>()))
                .ReturnsAsync(() => _bookings.AsQueryable());

            _txnRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityTransaction, bool>>>()))
                .ReturnsAsync((Expression<Func<SecurityTransaction, bool>> p) => _transactions.Where(p.Compile()).ToList());

            _productRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<Product, bool>>>()))
                .ReturnsAsync(new List<Product>());

            _mtmRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<MarkToMarketInstrument, bool>>>()))
                .ReturnsAsync(new List<MarkToMarketInstrument>());

            _subPortfolioRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SubPortfolio, bool>>>()))
                .ReturnsAsync((Expression<Func<SubPortfolio, bool>> p) => _subPortfolios.Where(p.Compile()).ToList());
        }

        private SecurityBookingService BuildService() => new SecurityBookingService(
            _bookingRepo.Object,     // repo
            null!,                   // repoRequest
            null!,                   // activitylogService
            null!,                   // accountingEntry
            null!,                   // calculator
            _productRepo.Object,     // repoProduct
            null!,                   // bookingRequestService
            _txnRepo.Object,         // repoSecurityTransaction
            null!,                   // repoCouponSchedule
            null!,                   // repoCustomerPortfolio
            null!,                   // bondCalculationService
            null!,                   // discountCalculatorService
            null!,                   // env
            null!,                   // httpContextAccessor
            null!,                   // htppHelper
            null!,                   // loginService
            Mock.Of<ILogger<SecurityBookingService>>(),
            _subPortfolioRepo.Object, // repoSubPortfolio
            _mtmRepo.Object,          // repoMtmInstrument
            null!,                    // repoGLMapping
            null!,                    // repoSubAccount
            null!);                   // repoValuationEod

        private SubPortfolio AddSubPortfolio(string name)
        {
            var sp = new SubPortfolio
            {
                Id = Guid.NewGuid(),
                SubPortfolioName = name,
                PortfolioCategory = Portfolio_Type_Category.FVPL,
                SubPortfolioCurrency = "NGN",
                Status = SubPortfolioStatus.Active
            };
            _subPortfolios.Add(sp);
            return sp;
        }

        private SecurityBooking AddBooking(Guid subPortfolioId, BookingTransactionType type,
            decimal faceValue, decimal bookValue = 0m, decimal consideration = 0m, DateOnly? valueDate = null)
        {
            var b = new SecurityBooking
            {
                Id = Guid.NewGuid(),
                ProductId = Guid.NewGuid(),
                SecurityName = "FGN 2030",
                SubPortfolioId = subPortfolioId,
                Portfolio_Type_Category = Portfolio_Type_Category.FVPL,
                BookingTransactionType = type,
                SettlementStatus = SettlementStatus.Settled,
                FaceValue = faceValue,
                BookValue = bookValue,
                Consideration = consideration,
                ValueDate = valueDate ?? new DateOnly(2026, 9, 1),
                MaturityDate = new DateOnly(2030, 9, 5),
                Updated_At = DateTime.UtcNow
            };
            _bookings.Add(b);
            return b;
        }

        private async Task<List<SubPortfolioRow>> Rows(DateOnly? start = null, DateOnly? end = null)
            => (await BuildService().GetPortfolioDetail("FVPL", 1, 50, null, start, end, null!)).Data.SubPortfolios;

        [Fact]
        public async Task ShortFullyCovered_NoLong_SubPortfolioStillVisible_WithZeroBalancesAndRealizedPL()
        {
            // A fresh short is a Sell-typed booking; fully covered it sits at FaceValue 0 (a closed Sell).
            var sp = AddSubPortfolio("Short Book");
            var covered = AddBooking(sp.Id, BookingTransactionType.Sell, faceValue: 0m);
            _transactions.Add(new SecurityTransaction { SecurityBookingId = covered.Id, RealizedPL = 25_000m });

            var row = Assert.Single(await Rows());

            Assert.Equal(sp.Id, row.SubPortfolioId);
            Assert.Equal("Short Book", row.SubPortfolioName);
            Assert.Equal(0m, row.FaceValue.Total);
            Assert.Equal(0m, row.BookValue.Total);
            Assert.Equal(0m, row.MarketValue.Total);
            Assert.Equal(0, row.InstrumentsCount);
            Assert.Equal(25_000m, row.RealizedPL);   // the cover's realized result is still reported
        }

        [Fact]
        public async Task LongThenShort_CoveredToExactlyFlat_SubPortfolioStillVisible()
        {
            // Long that went short keeps its Buy-typed booking; covered to exactly flat it is all-zero.
            var sp = AddSubPortfolio("Flat Book");
            AddBooking(sp.Id, BookingTransactionType.Buy, faceValue: 0m, bookValue: 0m, consideration: 0m);

            var row = Assert.Single(await Rows());

            Assert.Equal(sp.Id, row.SubPortfolioId);
            Assert.Equal(0m, row.FaceValue.Total);
            Assert.Equal(0, row.InstrumentsCount);
        }

        [Fact]
        public async Task PartiallyCoveredShort_RowUnchanged()
        {
            var sp = AddSubPortfolio("Open Short");
            AddBooking(sp.Id, BookingTransactionType.Sell, faceValue: -2_000_000m);

            var row = Assert.Single(await Rows());

            Assert.Equal(-2_000_000m, row.FaceValue.Total);
            Assert.Equal(1, row.InstrumentsCount);
        }

        [Fact]
        public async Task LiveHolding_RowUnchanged_AndFlatSiblingAddsNothing()
        {
            // A live long plus a flat (covered) booking in the same sub-portfolio: one row, live balances only.
            var sp = AddSubPortfolio("Mixed");
            AddBooking(sp.Id, BookingTransactionType.Buy, faceValue: 5_000_000m, bookValue: 5_000_000m, consideration: 5_000_000m);
            AddBooking(sp.Id, BookingTransactionType.Sell, faceValue: 0m);

            var row = Assert.Single(await Rows());

            Assert.Equal(5_000_000m, row.FaceValue.Total);
            Assert.Equal(5_000_000m, row.BookValue.Total);
            Assert.Equal(1, row.InstrumentsCount);
        }

        [Fact]
        public async Task OperationalRowsOnly_DoNotCreateASubPortfolioRow()
        {
            var sp = AddSubPortfolio("Ops Only");
            AddBooking(sp.Id, BookingTransactionType.Settlement, faceValue: 1_000_000m);
            AddBooking(sp.Id, BookingTransactionType.ThirdParty, faceValue: 1_000_000m);
            AddBooking(sp.Id, BookingTransactionType.SoloTrade, faceValue: 1_000_000m);

            Assert.Empty(await Rows());
        }

        [Fact]
        public async Task CoveredShort_OutsideDateFilter_IsNotListed()
        {
            // Same ValueDate filter as the holdings: a covered short outside the chart range is not listed.
            var sp = AddSubPortfolio("Old Short");
            AddBooking(sp.Id, BookingTransactionType.Sell, faceValue: 0m, valueDate: new DateOnly(2026, 1, 15));

            Assert.Empty(await Rows(start: new DateOnly(2026, 6, 1)));
            Assert.Single(await Rows());
        }
    }
}
