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
    /// Accrued interest / coupon receivable must be computed on the day-count basis CONFIGURED for the
    /// product. The bug: the booking and accounting-entry call sites built the calc model without
    /// DayCountBasis, so AllBondCalc silently defaulted to Actual/Actual regardless of the product's
    /// configuration. These tests pin the per-basis behaviour so a caller that drops the basis is caught.
    /// </summary>
    public class DayCountBasisAccruedInterestTests
    {
        private static readonly BondCalculationService Svc =
            new(new Mock<IGenericRepository<Product>>().Object);

        // Semi-annual bond; value date is 30 days after the 2026-01-31 coupon. For a semi-annual instrument
        // the Actual/365, Actual/360 and Actual/Actual conventions all diverge, so the basis MUST matter.
        private static CalcInvestmentBondModel Model(CountBasis basis) => new()
        {
            FaceValue = 10_000_000m,
            CleanPrice = 100m,
            CouponRate = 12m,
            Interval = SecurityPurchaseIntervals.SemiAnnually,
            ValueDate = new DateOnly(2026, 3, 2),
            MaturityDate = new DateOnly(2028, 1, 31),
            DayCountBasis = basis,
        };

        private static CalcInvestmentBondResponse Calc(CountBasis basis) =>
            Svc.AllBondCalc(Model(basis), isSystem: true).Data;

        [Fact]
        public void Actual365_AccruesOn365Denominator()
        {
            var calc = Calc(CountBasis.Actual_365);

            // AI per 100 = couponRate% × daysAccrued / 365 = 12 × 30 / 365
            Assert.Equal(0.986301m, Math.Round(calc.AccruedInterest, 6));
            // Coupon receivable (₦) scales by face: 0.00986301369863 × 10,000,000
            Assert.Equal(98_630.14m, Math.Round(calc.CouponReceivable, 2));
        }

        [Fact]
        public void Actual360_AccruesOn360Denominator()
        {
            var calc = Calc(CountBasis.Actual_360);

            // AI per 100 = 12 × 30 / 360 = 1.0
            Assert.Equal(1.000000m, Math.Round(calc.AccruedInterest, 6));
        }

        [Fact]
        public void ConfiguredBasisChangesAccruedInterest_NotAlwaysActualActual()
        {
            var act365 = Calc(CountBasis.Actual_365).AccruedInterest;
            var actActual = Calc(CountBasis.Actual_Actual).AccruedInterest;
            var act360 = Calc(CountBasis.Actual_360).AccruedInterest;

            // Three conventions → three different accrued-interest figures for a semi-annual bond, proving the
            // configured basis is actually used (and that silently defaulting to Actual/Actual is wrong).
            Assert.NotEqual(actActual, act365);
            Assert.NotEqual(act360, act365);
            Assert.NotEqual(actActual, act360);
        }

        // The reported /v1/Calculate/all-bond-calc scenario: semi-annual FGN bond, product configured
        // Actual/365, value 2026-09-17, maturity 2028-12-31 (79 days accrued in the 2026-06-30 → 2026-12-31
        // period). The endpoint reads DayCountBasis FROM THE BODY, so if the frontend sends it the calc uses
        // it; if it is omitted it defaults to Actual/Actual (the behaviour we agreed to keep).
        private static CalcInvestmentBondModel ReportedTradeModel(CountBasis? basis) => new()
        {
            FaceValue = 10_000_000m,
            CleanPrice = 100m,
            CouponRate = 12m,
            Interval = SecurityPurchaseIntervals.SemiAnnually,
            ValueDate = new DateOnly(2026, 9, 17),
            MaturityDate = new DateOnly(2028, 12, 31),
            DayCountBasis = basis,
        };

        [Theory]
        // Every configured basis maps to a distinct accrued-interest figure (per 100 par) for the reported
        // trade — 79 actual days accrued (2026-06-30 → 2026-09-17) in a 184-day actual coupon period.
        [InlineData(CountBasis.Actual_Actual, 2.576087)] // 6 × 79 / 184  (matches the reported dev response)
        [InlineData(CountBasis.Actual_365, 2.597260)]    // 12 × 79 / 365
        [InlineData(CountBasis.Actual_360, 2.633333)]    // 12 × 79 / 360
        [InlineData(CountBasis.Thirty_360, 2.566667)]    // 30/360: 12 × 77 / 360
        public void ReportedTrade_AccruedInterest_MatchesConfiguredBasis(CountBasis basis, double expectedPer100)
        {
            var calc = Svc.AllBondCalc(ReportedTradeModel(basis), isSystem: true).Data;
            Assert.Equal(expectedPer100, (double)calc.AccruedInterest, 6);
        }

        [Fact]
        public void ReportedTrade_OmittedBasis_DefaultsToActualActual()
        {
            var omitted = Svc.AllBondCalc(ReportedTradeModel(null), isSystem: true).Data;
            var actualActual = Svc.AllBondCalc(ReportedTradeModel(CountBasis.Actual_Actual), isSystem: true).Data;

            // No basis in the payload → Actual/Actual (the reported dev behaviour, kept by design).
            Assert.Equal(actualActual.AccruedInterest, omitted.AccruedInterest);
            Assert.Equal(2.576087m, Math.Round(omitted.AccruedInterest, 6));
        }
    }
}
