using Securities.Functions.Features.Bonds;
using System;
using Xunit;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// Accrued-interest day-count coverage, with the focus on MONTHLY frequency — which
    /// Excel.FinancialFunctions (AccrInt/CoupPCD) cannot represent (it only supports 1/2/4), so before the
    /// fix every monthly-coupon bond silently returned accrued interest = 0. Values are per-100 par
    /// (AccrInt's scale); the trade amount is this × FaceValue / 100.
    /// </summary>
    public class BondsCalculatorAccruedInterestTests
    {
        // 1 day after the last coupon (issue/last coupon on the 5th); coupon day-of-month = maturity.Day = 5.
        private static readonly DateOnly Settle = new(2026, 9, 6);
        private static readonly DateOnly Maturity = new(2029, 9, 5);

        // frequency = 3 (SecurityPurchaseIntervals.Monthly). Mapped Excel basis: 1=Actual/Actual,
        // 2=Actual/360, 3=Actual/365, 4=30/360. Expected per-100 accrued for 1 day.
        [Theory]
        [InlineData(2, 0.15, 0.041667)] // Actual/360:  100 × 0.15 × 1/360   → ×10M/100 = 4,166.67
        [InlineData(3, 0.12, 0.032877)] // Actual/365:  100 × 0.12 × 1/365   → 3,287.67
        //[InlineData(1, 0.12, 0.032877)] // Actual/Actual (2026 non-leap → /365)
        [InlineData(1, 0.12, 0.033333)] // Actual/Actual: 100 × 0.12/12 × 1/30 (5-Sep → 5-Oct period)
        [InlineData(4, 0.16, 0.044444)] // 30/360:      100 × 0.16 × 1/360   → 4,444.44
        public void MonthlyAccruedInterest_PerHundred_MatchesDayCountBasis(int basis, double rate, double expectedPer100)
        {
            var accrued = BondsCalculator.AccruedInterestCalc(Settle, Maturity, (decimal)rate, frequency: 3, basis: basis);
            Assert.Equal((decimal)expectedPer100, accrued, 4);
        }

        [Fact]
        public void MonthlyCoupon_ReturnsNonZero()
        {
            // Regression guard: was silently 0 before the fix (AccrInt threw on the invalid Monthly frequency).
            var accrued = BondsCalculator.AccruedInterestCalc(Settle, Maturity, 0.15m, frequency: 3, basis: 2);
            Assert.True(accrued > 0m);
        }

        // ── Monthly Actual/Actual: one monthly coupon × days since last coupon / actual days in the period ──
        // Coupon day-of-month = maturity.Day = 31, clamped for short months, so periods are
        // Jan31→Feb28 (28), Jan31→Feb29 (29, leap), Aug31→Sep30 (30), Sep30→Oct31 (31).
        private static readonly DateOnly Maturity31 = new(2029, 12, 31);
        private const int ActualActual = 1;
        private const int MonthlyFrequency = 3;

        private static decimal MonthlyActAct(DateOnly settle, decimal rate)
            => BondsCalculator.AccruedInterestCalc(settle, Maturity31, rate, MonthlyFrequency, ActualActual);

        [Theory]
        // settlement,  days since last coupon, actual days in coupon period
        [InlineData(2026,  2, 14, 14, 28)] // 28-day February: 31-Jan → 28-Feb-2026
        [InlineData(2028,  2, 14, 14, 29)] // 29-day leap-year February: 31-Jan → 29-Feb-2028
        [InlineData(2026,  9, 15, 15, 30)] // 30-day month: 31-Aug → 30-Sep-2026
        [InlineData(2026, 10, 15, 15, 31)] // 31-day month: 30-Sep → 31-Oct-2026
        public void MonthlyActualActual_UsesActualDaysInCouponPeriod(int y, int m, int d, int daysSinceLast, int daysInPeriod)
        {
            var accrued = MonthlyActAct(new DateOnly(y, m, d), 0.12m);

            // 100 × (0.12 / 12) × daysSinceLast / daysInPeriod — per-100 par
            Assert.Equal(100m * (0.12m / 12m) * daysSinceLast / daysInPeriod, accrued, 10);
        }

        [Fact]
        public void MonthlyActualActual_SameDaysAccrueDifferentlyInDifferentLengthMonths()
        {
            // 14 days into a 28-day February is half a coupon; 14 days into a 31-day month is less.
            Assert.Equal(0.5m, MonthlyActAct(new DateOnly(2026, 2, 14), 0.12m), 10);
            Assert.True(MonthlyActAct(new DateOnly(2026, 10, 14), 0.12m) < 0.5m);
        }

        [Fact]
        public void MonthlyActualActual_SettlementOnCouponDate_IsZero_NewPeriodStarts()
        {
            // On a coupon date the previous coupon is that date (Excel COUPPCD convention), so the
            // full coupon belongs to the period just ended and nothing has accrued in the new one.
            Assert.Equal(0m, MonthlyActAct(new DateOnly(2026, 9, 30), 0.14m));
            Assert.Equal(0m, MonthlyActAct(new DateOnly(2026, 10, 31), 0.14m));
        }

        [Fact]
        public void MonthlyActualActual_AccruesToExactlyOneCouponOverTheFullPeriod()
        {
            // 30-Sep → 31-Oct (31 days). The day before the next coupon is 30/31 of the coupon, and one
            // more day (the whole 31-day period) completes exactly one monthly coupon of 100 × 0.14 / 12.
            var fullCoupon = 100m * 0.14m / 12m;
            var dayBefore = MonthlyActAct(new DateOnly(2026, 10, 30), 0.14m);
            var oneDay = MonthlyActAct(new DateOnly(2026, 10, 1), 0.14m);

            Assert.Equal(fullCoupon * 30m / 31m, dayBefore, 10);
            Assert.Equal(fullCoupon / 31m, oneDay, 10);
            Assert.Equal(fullCoupon, dayBefore + oneDay, 10);
        }

        [Fact]
        public void MonthlyActualActual_DayAfterCouponDate_AccruesOneDay()
        {
            // 1-Oct-2026: one day into the 30-Sep → 31-Oct period.
            Assert.Equal(100m * (0.14m / 12m) * 1m / 31m, MonthlyActAct(new DateOnly(2026, 10, 1), 0.14m), 10);
        }

        [Fact]
        public void SupportedFrequency_StillComputes_SemiAnnual()
        {
            // Semi-annual (2) still routes through Financial.AccrInt — must remain ~1 day of accrual at 15%.
            var accrued = BondsCalculator.AccruedInterestCalc(Settle, Maturity, 0.15m, frequency: 2, basis: 3);
            Assert.InRange(accrued, 0.03m, 0.05m);
        }
    }
}
