using Moq;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.SubPortfolioFeature;
using RetailCore_Securities_Management.Service.Features.SubPortfolioFeature.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using Xunit;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// The sub-portfolio list / details / by-classification endpoints show FaceValue computed live
    /// from the sub-portfolio's bookings (same rule as the sub-portfolio drill-down), not the stored
    /// SubPortfolio.TotalFaceValue that only EOD jobs write — so a trade shows straight away.
    /// </summary>
    public class SubPortfolioLiveFaceValueTests
    {
        private readonly Mock<IGenericRepository<SubPortfolio>> _subPortfolioRepo = new();
        private readonly Mock<IGenericRepository<SecurityBooking>> _bookingRepo = new();

        private readonly List<SubPortfolio> _subPortfolios = new();
        private readonly List<SecurityBooking> _bookings = new();

        private readonly SubPortfolioService _service;

        public SubPortfolioLiveFaceValueTests()
        {
            _subPortfolioRepo
                .Setup(r => r.GetAllQueryable(
                    It.IsAny<Expression<Func<SubPortfolio, bool>>>(),
                    It.IsAny<Func<IQueryable<SubPortfolio>, IOrderedQueryable<SubPortfolio>>>(),
                    It.IsAny<Expression<Func<SubPortfolio, object>>[]>()))
                .ReturnsAsync((Expression<Func<SubPortfolio, bool>> p, object _, object __) =>
                    _subPortfolios.AsQueryable().Where(p));
            _subPortfolioRepo
                .Setup(r => r.GetByIdAsync(It.IsAny<Guid>()))
                .ReturnsAsync((Guid id) => _subPortfolios.FirstOrDefault(s => s.Id == id));

            _bookingRepo
                .Setup(r => r.GetAllQueryable(
                    It.IsAny<Expression<Func<SecurityBooking, bool>>>(),
                    It.IsAny<Func<IQueryable<SecurityBooking>, IOrderedQueryable<SecurityBooking>>>(),
                    It.IsAny<Expression<Func<SecurityBooking, object>>[]>()))
                .ReturnsAsync((Expression<Func<SecurityBooking, bool>> p, object _, object __) =>
                    _bookings.AsQueryable().Where(p));

            _service = new SubPortfolioService(
                _subPortfolioRepo.Object,
                _bookingRepo.Object,
                Mock.Of<IGenericRepository<Product>>(),
                Mock.Of<ISecurityActivityLogService>(),
                Mock.Of<IPortfolioActivityLogService>(),
                Mock.Of<ISubPortfolioRequestService>());
        }

        private SubPortfolio AddSubPortfolio(decimal storedTotalFaceValue = 0m, string code = "SP-A")
        {
            var sp = new SubPortfolio
            {
                Id = Guid.NewGuid(),
                SubPortfolioName = code,
                SubPortfolioCode = code,
                PortfolioCategory = Portfolio_Type_Category.FVOCI,
                SubPortfolioCurrency = "NGN",
                Status = SubPortfolioStatus.Active,
                TotalFaceValue = storedTotalFaceValue, // stale EOD value
                Updated_At = DateTime.UtcNow
            };
            _subPortfolios.Add(sp);
            return sp;
        }

        private SecurityBooking AddBooking(Guid subPortfolioId, decimal faceValue,
            BookingTransactionType type = BookingTransactionType.Buy,
            SettlementStatus status = SettlementStatus.Settled, decimal unsettledFaceValue = 0m)
        {
            var b = new SecurityBooking
            {
                Id = Guid.NewGuid(),
                SubPortfolioId = subPortfolioId,
                BookingTransactionType = type,
                SettlementStatus = status,
                FaceValue = faceValue,
                BookValue = faceValue,
                UnsettledFaceValue = unsettledFaceValue
            };
            _bookings.Add(b);
            return b;
        }

        [Fact]
        public async Task Details_FaceValue_IsLiveFromBookings_NotStoredEodTotal()
        {
            var sp = AddSubPortfolio(storedTotalFaceValue: 10_000_000m);     // EOD figure before today's trade
            var booking = AddBooking(sp.Id, faceValue: 10_000_000m);
            booking.FaceValue += 5_000_000m;                                  // trade approved during the day

            var result = await _service.GetSubPortfolioById(sp.Id);

            Assert.Equal(15_000_000m, result.Data.FaceValue);
        }

        [Fact]
        public async Task FaceValue_CountsPositionBookingsOnly_SameRuleAsDrilldown()
        {
            var sp = AddSubPortfolio();
            AddBooking(sp.Id, 4_000_000m);                                                  // long position
            AddBooking(sp.Id, -1_000_000m, BookingTransactionType.Sell);                    // open short
            AddBooking(sp.Id, 0m, BookingTransactionType.Sell);                             // closed Sell — excluded
            AddBooking(sp.Id, 9_000_000m, BookingTransactionType.Settlement);               // operational — excluded
            AddBooking(sp.Id, 9_000_000m, BookingTransactionType.ThirdParty);               // operational — excluded
            AddBooking(sp.Id, 2_000_000m, status: SettlementStatus.Settled, unsettledFaceValue: 500_000m); // settled + pending lot

            var result = await _service.GetSubPortfolioById(sp.Id);

            // 4,000,000 − 1,000,000 + (2,000,000 settled + 500,000 pending)
            Assert.Equal(5_500_000m, result.Data.FaceValue);
        }

        [Fact]
        public async Task FaceValue_WhollyUnsettledFutureTrade_CountsAsPending()
        {
            var sp = AddSubPortfolio();
            AddBooking(sp.Id, 3_000_000m, status: SettlementStatus.UnSettled);

            var result = await _service.GetSubPortfolioById(sp.Id);

            Assert.Equal(3_000_000m, result.Data.FaceValue);
        }

        [Fact]
        public async Task FaceValue_NoBookings_IsZero_EvenIfStoredTotalIsNot()
        {
            var sp = AddSubPortfolio(storedTotalFaceValue: 7_000_000m);

            var result = await _service.GetSubPortfolioById(sp.Id);

            Assert.Equal(0m, result.Data.FaceValue);
        }

        [Fact]
        public async Task List_FaceValue_IsLivePerSubPortfolio()
        {
            var a = AddSubPortfolio(storedTotalFaceValue: 1m, code: "SP-A");
            var b = AddSubPortfolio(storedTotalFaceValue: 1m, code: "SP-B");
            AddBooking(a.Id, 6_000_000m);
            AddBooking(b.Id, 2_500_000m);
            AddBooking(b.Id, 500_000m);

            var result = await _service.GetSubPortfolios(new SubPortfolioFilterModel { Page = 1, Page_Size = 10 });

            var rows = result.Data.Data.Results.ToDictionary(r => r.SubPortfolioCode, r => r.FaceValue);
            Assert.Equal(6_000_000m, rows["SP-A"]);
            Assert.Equal(3_000_000m, rows["SP-B"]);
        }

        [Fact]
        public async Task ByClassification_FaceValue_IsLive()
        {
            var sp = AddSubPortfolio(storedTotalFaceValue: 1m);
            AddBooking(sp.Id, 8_000_000m);

            var result = await _service.GetSubPortfoliosByClassification(Portfolio_Type_Category.FVOCI);

            Assert.Equal(8_000_000m, Assert.Single(result.Data).FaceValue);
        }
    }
}
