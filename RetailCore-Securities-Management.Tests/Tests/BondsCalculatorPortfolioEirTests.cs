using Securities.Functions.Features.Bonds;
using System;
using Xunit;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// SEC-287: a premium position revalued close to maturity can legitimately solve to a
    /// non-positive yield (remaining coupons no longer cover the premium paid) — that's correct
    /// bond math, not an error. Before the fix, ComputePortfolioEir let Financial.Price throw its
    /// own uncaught "yld must be more than 0" exception for such a yield, which callers didn't
    /// expect (SecurityBookingRequestService's Buy-approval path only caught
    /// InvalidOperationException, so the raw exception crashed the whole trade). Now
    /// ComputePortfolioEir throws InvalidOperationException itself before ever calling
    /// Financial.Price, matching the PV-tolerance-failure exception both existing callers already
    /// handle as "EIR not persisted this time" rather than a hard failure.
    /// </summary>
    public class BondsCalculatorPortfolioEirTests
    {
        private static readonly DateOnly Maturity = new(2026, 12, 31);

        [Fact]
        public void PremiumPosition_ValuedNearMaturity_ThrowsInvalidOperationException_NotRawLibraryException()
        {
            // 1yr FGN bond, 12% semi-annual coupon, Act/Act, bought at a 5% premium (BookValue =
            // FaceValue * 1.05), revalued a month before maturity — reproduces the reported
            // negative-yield scenario from the real ExcelFinancialFunctions library.
            var faceValue = 10_000_000m;
            var bookValue = faceValue * 1.05m;
            var valuationDate = new DateOnly(2026, 12, 1);

            var ex = Assert.Throws<InvalidOperationException>(() =>
                BondsCalculator.ComputePortfolioEir(bookValue, faceValue, couponRate: 12m,
                    valuationDate, Maturity, interval: 2, countBasis: 1));

            Assert.Contains("Portfolio EIR validation failed", ex.Message);
        }

        [Fact]
        public void PremiumPosition_ValuedAtIssue_ReturnsPositiveEir()
        {
            // Same instrument and premium, but valued at issue with the full year still ahead —
            // the premium is recoverable from a full year of coupons, so yield stays positive.
            var faceValue = 10_000_000m;
            var bookValue = faceValue * 1.05m;
            var valuationDate = new DateOnly(2026, 1, 1);

            var eir = BondsCalculator.ComputePortfolioEir(bookValue, faceValue, couponRate: 12m,
                valuationDate, Maturity, interval: 2, countBasis: 1);

            Assert.True(eir > 0m);
        }

        [Fact]
        public void AtParPosition_EirCloseToButNotExactlyCouponRate()
        {
            // Unlike period-based YIELD, XIRR (actual-date discounting) has no "at-par EIR equals the
            // coupon rate exactly" identity — the result depends on the real calendar length of the
            // first coupon period plus any accrued interest folded into the dirty carrying amount, not
            // an idealized equal period count. Independently cross-checked via manual XIRR solve on the
            // same schedule (COUPNCDCalc: next coupons 2026-06-30 then 2026-12-31 off a 2025-12-31 last
            // coupon; dirty anchor ≈10,003,315 including ~1 day of accrued interest) — expect ≈12.36%,
            // close to but not equal to the 12% coupon.
            var faceValue = 10_000_000m;
            var valuationDate = new DateOnly(2026, 1, 1);

            var eir = BondsCalculator.ComputePortfolioEir(faceValue, faceValue, couponRate: 12m,
                valuationDate, Maturity, interval: 2, countBasis: 1);

            Assert.Equal(0.1236m, eir, 4);
        }

        [Fact]
        public void MatchesExcelWorkedExample_CorrectedEirCalculation_Trade1()
        {
            // Sourced directly from Corrected_EIR_Calculation_1.xlsx, sheet "EIR Validation": a
            // 14.5% semi-annual FGN Savings Bond, face 10,000,000, bought at clean price 102, last
            // coupon 2026-09-22, settled one day later (2026-09-23, so ~1 day of accrued interest into
            // the new coupon period), maturing 2030-09-22, Act/Act. Expected EIR (XIRR on the dirty
            // carrying amount) ≈ 14.30256% (workbook cell 'EIR Validation'!B10).
            var faceValue = 10_000_000m;
            var cleanValue = faceValue * 102m / 100m; // 10,200,000 — clean BookValue, the function derives dirty internally
            var valuationDate = new DateOnly(2026, 9, 23);
            var maturityDate = new DateOnly(2030, 9, 22);

            var eir = BondsCalculator.ComputePortfolioEir(cleanValue, faceValue, couponRate: 14.5m,
                valuationDate, maturityDate, interval: 2, countBasis: 1);

            Assert.Equal(0.143026m, eir, 4);
        }

        [Fact]
        public void Monthly_EirAndYield_UseTwelveCouponsPerYear_MatchingExcelValidationTrade()
        {
            // "EIR Monthly Validation" sheet, the Buy on 28-Sep-2026: 14% MONTHLY FGN bond, face
            // 1,000,000, clean 103 (book 1,030,000), maturing 31-Dec-2028, Actual/Actual.
            //
            // A monthly bond pays 12 coupons/year. Using the Monthly ENUM value (3) as the coupon divisor
            // overstated each monthly coupon 4× and solved the EIR to ~73% (the UI showed 0.73% only
            // because of the separate ×100 display bug); Financial.Yield with that same enum-3 produced a
            // 3-coupons/year yield (~12.44%). With the fix the economically-correct monthly figures
            // (post-settlement coupons only, per IFRS 9) are:
            //   EIR   ≈ 13.18%   XIRR of the dirty carrying amount vs remaining monthly coupons + principal
            //   Yield ≈ 12.44%   nominal annual convertible monthly = 12 × [(1 + EIR_trade)^(1/12) − 1]
            var valuation = new DateOnly(2026, 9, 28);
            var maturity = new DateOnly(2028, 12, 31);
            const int monthly = 3;   // SecurityPurchaseIntervals.Monthly — enum value 3, NOT coupons/year
            const int actAct = 1;

            var eir = BondsCalculator.ComputePortfolioEir(
                bookValue: 1_030_000m, totalFace: 1_000_000m, couponRate: 14m,
                valuation, maturity, interval: monthly, countBasis: actAct);
            Assert.Equal(0.1318m, eir, 4);
            Assert.True(eir < 0.20m, $"EIR {eir:P4} still looks like the ÷3 coupon bug (was ~73%)");

            var yieldFraction = BondsCalculator.YieldRate(
                cleanPrice: 103m, couponRate: 14m, valuation, maturity, interval: monthly, countBasis: actAct);
            Assert.Equal(0.1244m, yieldFraction, 4);
        }
    }
}
