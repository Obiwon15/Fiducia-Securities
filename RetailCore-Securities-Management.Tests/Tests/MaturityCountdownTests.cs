using System;
using System.Globalization;
using RetailCore_Securities_Management.Service.Features.BookingFeature;
using Xunit;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// Unit tests for the maturity-countdown label (SecurityBookingService.FormatTenor). The formula is
    /// calendar-accurate: whole years are counted with AddYears (leap-year aware) rather than days/365 —
    /// so an exact N-year tenor never shows a spurious "+1 Day" from leap days, and the day/year units are
    /// singular/plural correctly.
    /// </summary>
    public class MaturityCountdownTests
    {
        private static DateTime D(string iso) => DateTime.ParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture);

        [Theory]
        // Matured / boundary
        [InlineData("2026-09-17", "2026-09-16", "Matured")]        // already past
        [InlineData("2026-09-17", "2026-09-17", "Matured")]        // matures today
        // Sub-year (singular vs plural days)
        [InlineData("2026-09-17", "2026-09-18", "1 Day")]
        [InlineData("2026-09-17", "2026-11-01", "45 Days")]
        // Exact whole years — leap-year aware. days/365 would have shown "N Years 1 Days" for these.
        [InlineData("2026-09-17", "2027-09-17", "1 Year")]         // 365 days, no leap in span
        [InlineData("2026-09-17", "2028-09-17", "2 Years")]        // 731 days incl. 2028-02-29 -> still exactly 2 years
        [InlineData("2024-01-01", "2028-01-01", "4 Years")]        // 1461 days spanning 2024 & 2028 leaps -> exactly 4 years
        // Years + remainder (singular vs plural)
        [InlineData("2026-09-17", "2028-09-22", "2 Years 5 Days")]
        [InlineData("2026-09-17", "2027-09-18", "1 Year 1 Day")]
        // Feb-29 maturity: AddYears from/to a leap day clamps to Feb 28
        [InlineData("2028-02-29", "2029-02-28", "1 Year")]
        public void FormatTenor_IsCalendarAccurate(string today, string maturity, string expected)
        {
            Assert.Equal(expected, SecurityBookingService.FormatTenor(D(today), D(maturity)));
        }

        [Fact]
        public void FormatTenor_DateOnlyOverload_UsesTodayUtc_AndIsLeapYearAccurate()
        {
            // A maturity exactly 3 calendar years ahead of "today" (UTC) must read "3 Years" no matter when
            // the test runs or which leap years fall in between — the DateOnly overload sources UtcNow.Date.
            var maturity = DateOnly.FromDateTime(DateTime.UtcNow.Date).AddYears(3);
            Assert.Equal("3 Years", SecurityBookingService.FormatTenor(maturity));
        }
    }
}
