using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Moq;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.BookingFeature;
using Xunit;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// Valuation-history tab renders one row per business day in [start, end], but must never render rows
    /// before the instrument exists. A brand-new booking (value date today) queried over a 6-month window
    /// previously back-filled ~130 "No price updated" rows at the current book value; the effective start
    /// is now clamped to the booking's value date.
    /// </summary>
    public class ValuationHistoryTests
    {
        private readonly Mock<IGenericRepository<SecurityBooking>> _bookingRepo = new();
        private readonly Mock<IGenericRepository<MarkToMarketInstrument>> _mtmRepo = new();

        private SecurityBooking _booking;
        private readonly List<MarkToMarketInstrument> _mtm = new();

        public ValuationHistoryTests()
        {
            _bookingRepo.Setup(r => r.GetBy(It.IsAny<Expression<Func<SecurityBooking, bool>>>()))
                .ReturnsAsync(() => _booking);
            _mtmRepo.Setup(r => r.GetAsync(It.IsAny<Expression<Func<MarkToMarketInstrument, bool>>>()))
                .ReturnsAsync((Expression<Func<MarkToMarketInstrument, bool>> pred) => _mtm.Where(pred.Compile()).ToList());
        }

        private SecurityBookingService BuildService() => new SecurityBookingService(
            _bookingRepo.Object, null!, null!, null!, null!, null!, null!, null!, null!, null!,
            null!, null!, null!, null!, null!, null!, Mock.Of<ILogger<SecurityBookingService>>(),
            null!, _mtmRepo.Object, null!, null!, null!); // …, repoGLMapping, repoSubAccount, repoValuationEod

        private static int BusinessDays(DateOnly from, DateOnly to)
        {
            int n = 0;
            for (var d = from; d <= to; d = d.AddDays(1))
                if (d.DayOfWeek != DayOfWeek.Saturday && d.DayOfWeek != DayOfWeek.Sunday) n++;
            return n;
        }

        [Fact]
        public async Task NewInstrument_DoesNotBackfillBeforeValueDate()
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            _booking = new SecurityBooking
            {
                Id = Guid.NewGuid(), SecurityName = "FGN NEW", ValueDate = today,
                FaceValue = 10_000_000m, BookValue = 10_000_000m,
            };

            // Caller requests a 6-month window ending today (as the reported bug did).
            var resp = await BuildService().GetInstrumentValuationHistory(
                _booking.Id, page: 1, pageSize: 10, start: today.AddMonths(-6), end: today, user: null!);

            // Only business days from the value date (today) onward — at most 1 row, never ~130.
            Assert.True(resp.Data.TotalCount <= 1, $"Expected <=1 row for a same-day booking, got {resp.Data.TotalCount}");
            Assert.All(resp.Data.Records, r => Assert.True(r.Date >= today));
        }

        [Fact]
        public async Task RendersBusinessDaysFromValueDate_NotTheRequestedEarlierStart()
        {
            var end = new DateOnly(2026, 9, 17);
            var value = new DateOnly(2026, 9, 14);   // a few days before end
            _booking = new SecurityBooking
            {
                Id = Guid.NewGuid(), SecurityName = "FGN OLD", ValueDate = value,
                FaceValue = 10_000_000m, BookValue = 10_000_000m,
            };

            var resp = await BuildService().GetInstrumentValuationHistory(
                _booking.Id, page: 1, pageSize: 10, start: new DateOnly(2026, 3, 17), end: end, user: null!);

            // Clamped to the value date, not the requested March start.
            Assert.Equal(BusinessDays(value, end), resp.Data.TotalCount);
            Assert.All(resp.Data.Records, r => Assert.True(r.Date >= value && r.Date <= end));
        }

        [Fact]
        public async Task PricedRow_UnrealizedPLOrOCI_IsFairValueVsCostBasis_NotStoredMtmAdjustment()
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            _booking = new SecurityBooking
            {
                Id = Guid.NewGuid(), SecurityName = "COMMUNICATIONS BOND", ValueDate = today,
                FaceValue = 30_000_000m, Discount = 1_200_000m, Premium = 0m, BookValue = 28_800_000m,
            };
            // A stale/wrong stored MtmAdjustmentAmount on the price record itself must not leak into
            // the row — the same reported-bug scenario as InstrumentDetailTests' card test.
            _mtm.Add(new MarkToMarketInstrument
            {
                InstrumentName = "COMMUNICATIONS BOND", RevaluationDate = today, NewPrice = 110m,
                MtmAdjustmentAmount = 999m
            });

            var resp = await BuildService().GetInstrumentValuationHistory(
                _booking.Id, page: 1, pageSize: 10, start: today, end: today, user: null!);

            var row = Assert.Single(resp.Data.Records);
            Assert.Equal(33_000_000m, row.MarketValue);
            Assert.Equal(4_200_000m, row.UnrealizedPLOrOCI);
        }

        [Fact]
        public async Task UnpricedRow_ForwardFillsLastKnownPrice_UnaffectedByLaterLiveBookValueChanges()
        {
            var day1 = new DateOnly(2026, 9, 22);
            var day2 = new DateOnly(2026, 9, 23); // no price uploaded this day
            _booking = new SecurityBooking
            {
                Id = Guid.NewGuid(), SecurityName = "ACCESS BANK BOND", ValueDate = day1,
                FaceValue = 35_500_000m, Premium = 0m, Discount = 0m, BookValue = 35_500_000m,
            };
            _mtm.Add(new MarkToMarketInstrument
            {
                InstrumentName = "ACCESS BANK BOND", RevaluationDate = day1, NewPrice = 106m
            });

            var first = await BuildService().GetInstrumentValuationHistory(
                _booking.Id, page: 1, pageSize: 10, start: day1, end: day2, user: null!);
            var firstUnpriced = first.Data.Records.Single(r => r.Date == day2);

            // Simulate a later EOD run resetting the booking's live BookValue — the day2 row (already
            // in the past) must not silently change value on a reload, which is the exact bug reported
            // (the same "No price updated" row showed two different Market Values across two screenshots).
            _booking.BookValue = 99_000_000m;

            var second = await BuildService().GetInstrumentValuationHistory(
                _booking.Id, page: 1, pageSize: 10, start: day1, end: day2, user: null!);
            var secondUnpriced = second.Data.Records.Single(r => r.Date == day2);

            Assert.Equal(37_630_000m, firstUnpriced.MarketValue); // 35,500,000 * 106 / 100, forward-filled
            Assert.Equal(2_130_000m, firstUnpriced.UnrealizedPLOrOCI);
            Assert.Equal(firstUnpriced.MarketValue, secondUnpriced.MarketValue);
            Assert.Equal(firstUnpriced.UnrealizedPLOrOCI, secondUnpriced.UnrealizedPLOrOCI);
        }

        [Fact]
        public async Task UnpricedRow_BeforeAnyMtmPriceExists_ShowsCostBasisWithZeroPnl()
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            _booking = new SecurityBooking
            {
                Id = Guid.NewGuid(), SecurityName = "NEW BOND", ValueDate = today,
                FaceValue = 10_000_000m, Premium = 200_000m, Discount = 0m,
                BookValue = 999_999m, // deliberately different from cost basis, proves it's not read here
            };

            var resp = await BuildService().GetInstrumentValuationHistory(
                _booking.Id, page: 1, pageSize: 10, start: today, end: today, user: null!);

            var row = Assert.Single(resp.Data.Records);
            Assert.Equal(10_200_000m, row.MarketValue);
            Assert.Equal(0m, row.UnrealizedPLOrOCI);
        }
    }
}
