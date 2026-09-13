using System;
using Moq;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model;
using Xunit;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// Verifies v1/Calculate/all-bond-calc (BondCalculationService.AllBondCalc) computes the last/next coupon
    /// dates and accrued interest correctly for EVERY coupon frequency — Annual(1), SemiAnnual(2), Monthly(3),
    /// Quarterly(4). Fixture: maturity 2026-12-31, value date 2026-09-10, 10% coupon, Actual/365. Coupons fall
    /// on the maturity day-of-month (31, clamped for short months) stepping back by the period. Accrued interest
    /// (per 100 par) = 100 × 0.10 × accruedDays / 365, where accruedDays = value date − last coupon.
    ///
    /// The user's sample request returned accruedInterest = 0 ONLY because it carried no couponRate (the AI leg
    /// is guarded on CouponRate != null). With a coupon rate, every frequency accrues — proven below.
    /// </summary>
    public class AllBondCalcFrequencyTests
    {
        private static readonly DateOnly Value = new(2026, 9, 10);
        private static readonly DateOnly Maturity = new(2026, 12, 31);

        private static CalcInvestmentBondResponse Calc(SecurityPurchaseIntervals interval)
        {
            var svc = new BondCalculationService(Mock.Of<IGenericRepository<Product>>());
            return svc.AllBondCalc(new CalcInvestmentBondModel
            {
                ValueDate = Value,
                MaturityDate = Maturity,
                Interval = interval,
                CouponRate = 10m,
                CleanPrice = 100m,
                FaceValue = 10_000_000m,
                DayCountBasis = CountBasis.Actual_365
            }).Data;
        }

        [Theory]
        // interval, last coupon, next coupon, accruedDays, expected AI per-100 (10 × days/365)
        [InlineData(SecurityPurchaseIntervals.Annually,     2025, 12, 31, 2026, 12, 31, 253, 6.93)]
        [InlineData(SecurityPurchaseIntervals.SemiAnnually, 2026,  6, 30, 2026, 12, 31,  72, 1.97)]
        [InlineData(SecurityPurchaseIntervals.Quaterly,     2026,  6, 30, 2026,  9, 30,  72, 1.97)]
        [InlineData(SecurityPurchaseIntervals.Monthly,      2026,  8, 31, 2026,  9, 30,  10, 0.27)]
        public void AllBondCalc_EachFrequency_CorrectCouponDatesAndAccruedInterest(
            SecurityPurchaseIntervals interval,
            int lcY, int lcM, int lcD, int ncY, int ncM, int ncD,
            int accruedDays, double expectedAi)
        {
            var r = Calc(interval);

            Assert.Equal(new DateOnly(lcY, lcM, lcD), r.LastCouponDate);
            Assert.Equal(new DateOnly(ncY, ncM, ncD), r.NextCouponDate);

            // Accrued interest must be non-zero for every frequency and match the day-count (per-100 par).
            Assert.True(r.AccruedInterest > 0m, $"AccruedInterest was {r.AccruedInterest} for {interval}");
            Assert.Equal((decimal)expectedAi, r.AccruedInterest, 2);

            // Sanity: AI ≈ 100 × 0.10 × accruedDays / 365, and DirtyPrice = CleanPrice + AI.
            var expectedByDayCount = Math.Round(100m * 0.10m * accruedDays / 365m, 2);
            Assert.Equal(expectedByDayCount, r.AccruedInterest, 2);
            Assert.Equal(Math.Round(100m + r.AccruedInterest, 2), r.DirtyPrice, 2);
        }

        [Fact]
        public void AllBondCalc_NoCouponRate_AccruedInterestIsZero_ByDesign()
        {
            // Reproduces the user's sample: interval provided, no couponRate → AI leg is skipped (guarded).
            var svc = new BondCalculationService(Mock.Of<IGenericRepository<Product>>());
            var r = svc.AllBondCalc(new CalcInvestmentBondModel
            {
                ValueDate = Value,
                MaturityDate = Maturity,
                Interval = SecurityPurchaseIntervals.Monthly
            }).Data;

            // Coupon dates still resolve; AI is 0 only because there is no rate to accrue.
            Assert.Equal(new DateOnly(2026, 8, 31), r.LastCouponDate);
            Assert.Equal(new DateOnly(2026, 9, 30), r.NextCouponDate);
            Assert.Equal(0m, r.AccruedInterest);
        }
    }
}
