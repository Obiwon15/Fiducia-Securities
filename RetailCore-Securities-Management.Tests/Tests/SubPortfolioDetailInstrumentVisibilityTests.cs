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
    /// GET v1/booking/subportfolio/{id} (SecurityBookingService.GetSubPortfolioDetail) — Instruments table.
    /// Same fix as PortfolioDetailSubPortfolioVisibilityTests, one level down: an instrument gets a row
    /// when it has trade history in this sub-portfolio, not only while it holds a live position — a short
    /// fully covered with no long created must stay visible (zero balances, the cover's realized P&amp;L),
    /// otherwise it silently disappears from the Instruments table with no way to drill into its Trades /
    /// Position / Instrument-detail tabs.
    /// </summary>
    public class SubPortfolioDetailInstrumentVisibilityTests
    {
        private readonly Mock<IGenericRepository<SecurityBooking>> _bookingRepo = new();
        private readonly Mock<IGenericRepository<SecurityTransaction>> _txnRepo = new();
        private readonly Mock<IGenericRepository<Product>> _productRepo = new();
        private readonly Mock<IGenericRepository<MarkToMarketInstrument>> _mtmRepo = new();
        private readonly Mock<IGenericRepository<SubPortfolio>> _subPortfolioRepo = new();

        private readonly Guid _subPortfolioId = Guid.NewGuid();
        private readonly List<SecurityBooking> _bookings = new();
        private readonly List<SecurityTransaction> _transactions = new();
        private readonly List<MarkToMarketInstrument> _mtm = new();

        public SubPortfolioDetailInstrumentVisibilityTests()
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
                .ReturnsAsync((Expression<Func<MarkToMarketInstrument, bool>> p) => _mtm.Where(p.Compile()).ToList());

            _subPortfolioRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SubPortfolio, bool>>>()))
                .ReturnsAsync(new List<SubPortfolio>
                {
                    new SubPortfolio
                    {
                        Id = _subPortfolioId,
                        SubPortfolioName = "Short 2",
                        PortfolioCategory = Portfolio_Type_Category.FVPL,
                        SubPortfolioCurrency = "NGN",
                        Status = SubPortfolioStatus.Active
                    }
                });
        }

        private SecurityBookingService BuildService() => new SecurityBookingService(
            _bookingRepo.Object,      // repo
            null!,                    // repoRequest
            null!,                    // activitylogService
            null!,                    // accountingEntry
            null!,                    // calculator
            _productRepo.Object,      // repoProduct
            null!,                    // bookingRequestService
            _txnRepo.Object,          // repoSecurityTransaction
            null!,                    // repoCouponSchedule
            null!,                    // repoCustomerPortfolio
            null!,                    // bondCalculationService
            null!,                    // discountCalculatorService
            null!,                    // env
            null!,                    // httpContextAccessor
            null!,                    // htppHelper
            null!,                    // loginService
            Mock.Of<ILogger<SecurityBookingService>>(),
            _subPortfolioRepo.Object, // repoSubPortfolio
            _mtmRepo.Object,          // repoMtmInstrument
            null!,                    // repoGLMapping
            null!,                    // repoSubAccount
            null!);                   // repoValuationEod

        private SecurityBooking AddBooking(Guid productId, BookingTransactionType type,
            decimal faceValue, decimal bookValue = 0m, decimal consideration = 0m, DateOnly? valueDate = null)
        {
            var b = new SecurityBooking
            {
                Id = Guid.NewGuid(),
                ProductId = productId,
                SecurityName = "FGN 2030",
                SubPortfolioId = _subPortfolioId,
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

        private async Task<List<InstrumentRow>> Rows(DateOnly? start = null, DateOnly? end = null)
            => (await BuildService().GetSubPortfolioDetail(_subPortfolioId, 1, 50, null, start, end, null!)).Data.Instruments;

        [Fact]
        public async Task ShortFullyCovered_NoLong_InstrumentStillVisible_WithZeroBalancesAndRealizedPL()
        {
            // A fresh short is a Sell-typed booking; fully covered it sits at FaceValue 0 (a closed Sell).
            var productId = Guid.NewGuid();
            var covered = AddBooking(productId, BookingTransactionType.Sell, faceValue: 0m);
            _transactions.Add(new SecurityTransaction { SecurityBookingId = covered.Id, RealizedPL = 25_000m });

            var row = Assert.Single(await Rows());

            Assert.Equal(0m, row.FaceValue.Total);
            Assert.Equal(0m, row.BookValue.Total);
            Assert.Equal(0m, row.MarketValue.Total);
            Assert.Equal(25_000m, row.RealizedPL);   // the cover's realized result is still reported
        }

        [Fact]
        public async Task LongThenShort_CoveredToExactlyFlat_InstrumentStillVisible()
        {
            // Long that went short keeps its Buy-typed booking; covered to exactly flat it is all-zero.
            var productId = Guid.NewGuid();
            AddBooking(productId, BookingTransactionType.Buy, faceValue: 0m, bookValue: 0m, consideration: 0m);

            var row = Assert.Single(await Rows());

            Assert.Equal(0m, row.FaceValue.Total);
        }

        [Fact]
        public async Task PartiallyCoveredShort_RowUnchanged()
        {
            var productId = Guid.NewGuid();
            AddBooking(productId, BookingTransactionType.Sell, faceValue: -2_000_000m);

            var row = Assert.Single(await Rows());

            Assert.Equal(-2_000_000m, row.FaceValue.Total);
        }

        [Fact]
        public async Task LiveHolding_RowUnchanged_AndFlatSiblingAddsNothingExtra()
        {
            // A live long plus a flat (fully-closed) booking for the SAME instrument: one row, live balances only.
            var productId = Guid.NewGuid();
            AddBooking(productId, BookingTransactionType.Buy, faceValue: 5_000_000m, bookValue: 5_000_000m, consideration: 5_000_000m);
            AddBooking(productId, BookingTransactionType.Sell, faceValue: 0m);

            var row = Assert.Single(await Rows());

            Assert.Equal(5_000_000m, row.FaceValue.Total);
            Assert.Equal(5_000_000m, row.BookValue.Total);
        }

        [Fact]
        public async Task OperationalRowsOnly_DoNotCreateAnInstrumentRow()
        {
            var productId = Guid.NewGuid();
            AddBooking(productId, BookingTransactionType.Settlement, faceValue: 1_000_000m);
            AddBooking(productId, BookingTransactionType.ThirdParty, faceValue: 1_000_000m);
            AddBooking(productId, BookingTransactionType.SoloTrade, faceValue: 1_000_000m);

            Assert.Empty(await Rows());
        }

        [Fact]
        public async Task CoveredShort_OutsideDateFilter_IsNotListed()
        {
            // Same ValueDate filter as the holdings: a covered short outside the chart range is not listed.
            var productId = Guid.NewGuid();
            AddBooking(productId, BookingTransactionType.Sell, faceValue: 0m, valueDate: new DateOnly(2026, 1, 15));

            Assert.Empty(await Rows(start: new DateOnly(2026, 6, 1)));
            Assert.Single(await Rows());
        }

        [Fact]
        public async Task TotalMarketValue_UsesQuotedPrice_NoFvplDoubleCount()
        {
            // Reproduces FGN-BONDS12312028-00000112: FVPL 10,000,000 bought at 102 (cost 10,200,000),
            // MTM'd to 104. The Valuation engine reset BookValue to fair value 10,400,000 and
            // Mtm_Adjustment holds the day's movement 200,298.31. Market value must be the fair value
            // 10,400,000 (FaceValue × 104/100), NOT BookValue + Mtm = 10,600,298.31 (the double-count).
            var productId = Guid.NewGuid();
            var b = AddBooking(productId, BookingTransactionType.Buy, faceValue: 10_000_000m, bookValue: 10_400_000m);
            b.Mtm_Adjustment_Amount = 200_298.31m;
            _mtm.Add(new MarkToMarketInstrument
            {
                InstrumentName = b.SecurityName, RevaluationDate = new DateOnly(2026, 9, 28), NewPrice = 104m
            });

            var resp = await BuildService().GetSubPortfolioDetail(_subPortfolioId, 1, 50, null, null, null, null!);

            Assert.Equal(10_400_000m, resp.Data.TotalMarketValue);   // fair value, not 10,600,298.31
            Assert.Equal(10_400_000m, resp.Data.TotalBookValue);     // FVPL book = fair value after MTM
            Assert.Equal(200_298.31m, resp.Data.UnrealizedPLOrOCI);  // unchanged by this fix
            var row = Assert.Single(resp.Data.Instruments);
            Assert.Equal(10_400_000m, row.MarketValue.Total);
        }
    }
}
