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

        // Monthly Actual/Actual worked example: 14% coupon, ₦1,000,000 face, clean 103,
        // settlement 24-Sep-2026, last coupon 31-Aug-2026, next 30-Sep-2026 (30-day period).
        // AI per 100 = 100 × (0.14 / 12) × 24 / 30 = 0.9333333333; AI = ₦9,333.33; dirty = 103.9333333333.
        private static CalcInvestmentBondResponse MonthlyActActSeptember(bool isSystem)
        {
            var svc = new BondCalculationService(Mock.Of<IGenericRepository<Product>>());
            return svc.AllBondCalc(new CalcInvestmentBondModel
            {
                ValueDate = new DateOnly(2026, 9, 24),
                MaturityDate = new DateOnly(2029, 8, 31),
                Interval = SecurityPurchaseIntervals.Monthly,
                CouponRate = 14m,
                CleanPrice = 103m,
                FaceValue = 1_000_000m,
                DayCountBasis = CountBasis.Actual_Actual
            }, isSystem).Data;
        }

        [Fact]
        public void AllBondCalc_MonthlyActualActual_September2026Example_FullPrecision()
        {
            var r = MonthlyActActSeptember(isSystem: true);

            Assert.Equal(new DateOnly(2026, 8, 31), r.LastCouponDate);
            Assert.Equal(new DateOnly(2026, 9, 30), r.NextCouponDate);
            Assert.Equal(0.9333333333m, r.AccruedInterest, 10);        // per 100
            Assert.Equal(103.9333333333m, r.DirtyPrice, 10);
            Assert.Equal(9_333.33m, Math.Round(r.CouponReceivable, 2)); // ₦ accrued on ₦1,000,000
            Assert.Equal(1_039_333.33m, Math.Round(r.BondConsideration, 2));
            // Monthly yield: Excel.FinancialFunctions.Yield can't do monthly, so YieldRate returns the
            // nominal annual yield convertible monthly, from the trade's own XIRR — not the old enum-3
            // (3 coupons/year) figure. r.YieldRate is a percentage (fraction ×100). ≈ 12.75% here.
            Assert.Equal(12.7534m, r.YieldRate, 3);
        }

        [Fact]
        public void AllBondCalc_MonthlyActualActual_September2026Example_ApiRounding()
        {
            var r = MonthlyActActSeptember(isSystem: false);

            Assert.Equal(0.93m, r.AccruedInterest);
            Assert.Equal(103.93m, r.DirtyPrice);
            Assert.Equal(9_333.33m, r.CouponReceivable);
            Assert.Equal(1_039_333.33m, r.BondConsideration);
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
