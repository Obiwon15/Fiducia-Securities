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
        public void AtParPosition_ReturnsEirEqualToCouponRate()
        {
            // Regression guard for the happy path: BookValue == FaceValue means the effective
            // clean price is exactly 100 (par), so yield should equal the coupon rate.
            var faceValue = 10_000_000m;
            var valuationDate = new DateOnly(2026, 1, 1);

            var eir = BondsCalculator.ComputePortfolioEir(faceValue, faceValue, couponRate: 12m,
                valuationDate, Maturity, interval: 2, countBasis: 1);

            Assert.Equal(0.12m, eir, 4);
        }
    }
}
