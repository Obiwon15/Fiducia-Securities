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
        [InlineData(1, 0.12, 0.032877)] // Actual/Actual (2026 non-leap → /365)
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

        [Fact]
        public void SupportedFrequency_StillComputes_SemiAnnual()
        {
            // Semi-annual (2) still routes through Financial.AccrInt — must remain ~1 day of accrual at 15%.
            var accrued = BondsCalculator.AccruedInterestCalc(Settle, Maturity, 0.15m, frequency: 2, basis: 3);
            Assert.InRange(accrued, 0.03m, 0.05m);
        }
    }
}
