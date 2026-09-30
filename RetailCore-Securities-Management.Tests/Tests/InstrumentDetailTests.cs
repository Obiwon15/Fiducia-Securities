using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Moq;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.BookingFeature;
using Xunit;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// The Instrument Detail card's "Unrealized P&amp;L/OCI" must equal fair value vs. cost basis
    /// (FaceValue + Premium - Discount) for a long position, matching the Valuation History tab's
    /// per-day figures. It previously read booking.Mtm_Adjustment_Amount directly, which — per the
    /// EOD Fair Value Valuation PRD (§7.1/§9) — only ever holds the LAST valuation run's single-day
    /// movement for FVPL (carrying amount resets to fair value every cycle), so the card drifted away
    /// from the table the more EOD cycles ran since the position was opened.
    /// </summary>
    public class InstrumentDetailTests
    {
        private readonly Mock<IGenericRepository<SecurityBooking>> _bookingRepo = new();
        private readonly Mock<IGenericRepository<Product>> _productRepo = new();
        private readonly Mock<IGenericRepository<CouponSchedule>> _couponRepo = new();
        private readonly Mock<IGenericRepository<SecurityTransaction>> _transactionRepo = new();
        private readonly Mock<IGenericRepository<MarkToMarketInstrument>> _mtmRepo = new();

        private SecurityBooking _booking;
        private readonly List<Product> _products = new();
        private readonly List<CouponSchedule> _coupons = new();
        private readonly List<SecurityTransaction> _transactions = new();
        private readonly List<MarkToMarketInstrument> _mtm = new();

        public InstrumentDetailTests()
        {
            _bookingRepo.Setup(r => r.GetBy(It.IsAny<Expression<Func<SecurityBooking, bool>>>()))
                .ReturnsAsync(() => _booking);
            _productRepo.Setup(r => r.GetAsync(It.IsAny<Expression<Func<Product, bool>>>()))
                .ReturnsAsync((Expression<Func<Product, bool>> pred) => _products.Where(pred.Compile()).ToList());
            _couponRepo.Setup(r => r.GetAsync(It.IsAny<Expression<Func<CouponSchedule, bool>>>()))
                .ReturnsAsync((Expression<Func<CouponSchedule, bool>> pred) => _coupons.Where(pred.Compile()).ToList());
            _transactionRepo.Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityTransaction, bool>>>()))
                .ReturnsAsync((Expression<Func<SecurityTransaction, bool>> pred) => _transactions.Where(pred.Compile()).ToList());
            _mtmRepo.Setup(r => r.GetAsync(It.IsAny<Expression<Func<MarkToMarketInstrument, bool>>>()))
                .ReturnsAsync((Expression<Func<MarkToMarketInstrument, bool>> pred) => _mtm.Where(pred.Compile()).ToList());
        }

        private SecurityBookingService BuildService() => new SecurityBookingService(
            _bookingRepo.Object, null!, null!, null!, null!, _productRepo.Object, null!,
            _transactionRepo.Object, _couponRepo.Object, null!, null!, null!, null!, null!, null!,
            null!, Mock.Of<ILogger<SecurityBookingService>>(), null!, _mtmRepo.Object, null!, null!, null!);

        [Fact]
        public async Task Card_UnrealizedPLOrOCI_IsFairValueVsCostBasis_NotStaleStoredMtmAdjustment()
        {
            // Same scenario as the reported bug: 30,000,000 bought at 96 (cost basis 28,800,000),
            // MTM'd to 110 (fair value 33,000,000) -> true unrealized gain is 4,200,000. Deliberately
            // seed a WRONG, stale Mtm_Adjustment_Amount (as a prior EOD cycle's single-day delta would
            // leave behind) to prove the card no longer reads it.
            var productId = Guid.NewGuid();
            _booking = new SecurityBooking
            {
                Id = Guid.NewGuid(),
                ProductId = productId,
                SecurityName = "COMMUNICATIONS BOND",
                FaceValue = 30_000_000m,
                Discount = 1_200_000m,
                Premium = 0m,
                BookValue = 28_800_000m,
                Mtm_Adjustment_Amount = 4_198_183.66m,
                Price = 110m
            };
            _products.Add(new Product { Id = productId, SecurityName = "COMMUNICATIONS BOND" });
            _mtm.Add(new MarkToMarketInstrument
            {
                InstrumentName = "COMMUNICATIONS BOND",
                RevaluationDate = DateOnly.FromDateTime(DateTime.Today),
                NewPrice = 110m
            });

            var resp = await BuildService().GetInstrumentDetail(_booking.Id, user: null!);

            Assert.Equal(4_200_000m, resp.Data.UnrealizedPLOrOCI);
            Assert.Equal(33_000_000m, resp.Data.MarketValue);
        }

        [Fact]
        public async Task Card_ShortPosition_StillUsesStoredMtmAdjustment()
        {
            // Shorts are excluded from the cost-basis formula (EOD PRD §7.2 defines short P&L as a
            // fair-value delta, not vs. cost basis) - Mtm_Adjustment_Amount is the correct source here.
            var productId = Guid.NewGuid();
            _booking = new SecurityBooking
            {
                Id = Guid.NewGuid(),
                ProductId = productId,
                SecurityName = "SHORT BOND",
                FaceValue = -10_000_000m,
                Mtm_Adjustment_Amount = -30_000m,
                Price = 103m
            };
            _products.Add(new Product { Id = productId, SecurityName = "SHORT BOND" });
            _mtm.Add(new MarkToMarketInstrument
            {
                InstrumentName = "SHORT BOND",
                RevaluationDate = DateOnly.FromDateTime(DateTime.Today),
                NewPrice = 103m
            });

            var resp = await BuildService().GetInstrumentDetail(_booking.Id, user: null!);

            Assert.Equal(-30_000m, resp.Data.UnrealizedPLOrOCI);
        }

        [Fact]
        public async Task Card_NoMtmPriceYet_FallsBackToStoredMtmAdjustment()
        {
            var productId = Guid.NewGuid();
            _booking = new SecurityBooking
            {
                Id = Guid.NewGuid(),
                ProductId = productId,
                SecurityName = "UNPRICED BOND",
                FaceValue = 5_000_000m,
                BookValue = 5_000_000m,
                Mtm_Adjustment_Amount = 0m
            };
            _products.Add(new Product { Id = productId, SecurityName = "UNPRICED BOND" });

            var resp = await BuildService().GetInstrumentDetail(_booking.Id, user: null!);

            Assert.Equal(0m, resp.Data.UnrealizedPLOrOCI);
        }
    }
}
