using RetailCore_Securities_Management.Domain.Entities.Booking;
using Xunit;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// FVPL PRD update — the "No weighted average applies to shorts" / "Weighted average applies only to
    /// the long portion" rules were STRUCK OUT. A short position now carries a weighted-average CLEAN SALE
    /// price (the mirror of the long moving weighted average), blended face-weighted across multiple shorts,
    /// while STILL never carrying premium/discount. These lock that behaviour into the position-update
    /// extensions in <see cref="PortFolioBalancing"/>.
    /// </summary>
    public class ShortSaleWeightedAverageTests
    {
        private static SecurityTransaction Tx(decimal face, decimal price, decimal consideration) => new()
        {
            FaceValue = face,
            Price = price,
            Consideration = consideration
        };

        [Fact]
        public void ShortSale_RecordsWeightedAverageAsCleanSalePrice_NotZero()
        {
            var bk = new SecurityBooking();                       // fresh position
            var tx = Tx(400_000m, 103m, 441_457.53m);            // sell 400k short at clean 103

            bk.porfolioUpdateForShortSale(tx);

            Assert.Equal(-400_000m, bk.FaceValue);               // net short
            Assert.Equal(103m, bk.WeightedAverage);              // short SALE price (clean) — was 0 before
            Assert.Equal(0m, bk.Premium);                        // shorts still carry no premium/discount
            Assert.Equal(0m, bk.Discount);
            // Clean carrying value (negative), NOT the dirty proceeds (-441,457.53): −400,000 × 103/100.
            Assert.Equal(-412_000m, bk.BookValue);
        }

        [Fact]
        public void ExtendShort_BlendsWeightedAverage_FaceWeighted()
        {
            // Existing short −1,000,000 @ WA 100, then sell 3,000,000 more @ 108.
            var bk = new SecurityBooking { FaceValue = -1_000_000m, Position = -1_000_000m, WeightedAverage = 100m };
            var tx = Tx(3_000_000m, 108m, 3_240_000m);

            bk.porfolioUpdateForExtendShort(tx);

            Assert.Equal(-4_000_000m, bk.FaceValue);             // −(1M + 3M)
            // (1M×100 + 3M×108) / 4M = (100M + 324M) / 4M = 106
            Assert.Equal(106m, bk.WeightedAverage);
            Assert.Equal(0m, bk.Premium);
            Assert.Equal(0m, bk.Discount);
            // Clean carrying value at the blended sale price: −4,000,000 × 106/100.
            Assert.Equal(-4_240_000m, bk.BookValue);
        }

        [Fact]
        public void CoverWhileStillShort_PreservesWeightedAverage()
        {
            // Short −5,000,000 @ WA 97, then a counter-party BUY of 2,000,000 covers part of it → still short −3M.
            var bk = new SecurityBooking { FaceValue = -5_000_000m, Position = -5_000_000m, WeightedAverage = 97m };
            var cover = new SecurityTransaction
            {
                FaceValue = 2_000_000m,
                Price = 95m,
                Consideration = 1_900_000m,
                BookingType = BookingType.CouterParty
            };

            bk.porfolioUpdateForBuy(cover);                      // routes through CalculateWeightedAveragePrice

            Assert.Equal(-3_000_000m, bk.FaceValue);             // still short
            Assert.Equal(97m, bk.WeightedAverage);               // a partial cover reduces qty, not the sale-price WA
            Assert.Equal(0m, bk.Premium);                        // the cover leg's discount must not pollute the short
            Assert.Equal(0m, bk.Discount);
            // Clean carrying value of the REMAINING short at the unchanged sale price: −3,000,000 × 97/100.
            // Was the polluted −3,100,000 (FaceValue + accumulated cover discount) before the fix.
            Assert.Equal(-2_910_000m, bk.BookValue);
        }

        /// <summary>
        /// porfolioUpdateForSell's full-close reset must fire on an EXACT close (FaceValue lands at
        /// precisely 0) and must NOT fire when a caller mistakenly hands it a transaction larger than the
        /// position it is closing (which pushes FaceValue negative — a crossing into short, not a close).
        /// A caller must split that crossing case itself (close leg + porfolioUpdateForShortSale for the
        /// excess — see SplitCloseThenShortSale_EstablishesCorrectShortState below); this locks in that
        /// porfolioUpdateForSell's own condition is the narrow == 0 gate, not <= 0.
        /// </summary>
        [Fact]
        public void Sell_ExactClose_StillZeroesEverything()
        {
            var bk = new SecurityBooking
            {
                FaceValue = 4_000_000m,
                Position = 4_000_000m,
                Premium = 50_000m,
                Consideration = 4_050_000m,
                WeightedAverage = 101.25m,
                Mtm_Adjustment_Amount = 12_000m,
                UnrealisedGainLoss = 12_000m,
            };
            var sell = new SecurityTransaction { FaceValue = 4_000_000m, Consideration = 4_050_000m };

            bk.porfolioUpdateForSell(sell);

            Assert.Equal(0m, bk.FaceValue);
            Assert.Equal(0m, bk.Premium);
            Assert.Equal(0m, bk.Discount);
            Assert.Equal(0m, bk.Discount_Premium);
            Assert.Equal(0m, bk.BookValue);
            Assert.Equal(0m, bk.WeightedAverage);
            Assert.Equal(0m, bk.Consideration);
            Assert.Equal(0m, bk.Mtm_Adjustment_Amount);
            Assert.Equal(0m, bk.UnrealisedGainLoss);
        }

        [Fact]
        public void Sell_TransactionLargerThanPosition_NoLongerSilentlyZeroesAsIfClosed()
        {
            // Holding 4,000,000 long; a caller bug hands porfolioUpdateForSell the WHOLE 10,000,000 sell
            // instead of splitting it first. Before the fix (FaceValue <= 0), this looked exactly like a
            // clean close: Consideration/WeightedAverage/BookValue all silently reset to 0, even though
            // FaceValue is now -6,000,000 — an open short whose real sale price and proceeds were just
            // discarded. After the fix (FaceValue == 0), a crossing no longer matches the close branch.
            var bk = new SecurityBooking
            {
                FaceValue = 4_000_000m,
                Position = 4_000_000m,
                WeightedAverage = 101.25m,
                Consideration = 4_050_000m,
            };
            var oversizedSell = new SecurityTransaction { FaceValue = 10_000_000m, Consideration = 10_125_000m };

            bk.porfolioUpdateForSell(oversizedSell);

            Assert.Equal(-6_000_000m, bk.FaceValue);             // the arithmetic itself is unaffected
            Assert.NotEqual(0m, bk.Consideration);                // NOT silently wiped like a clean close
            Assert.NotEqual(0m, bk.WeightedAverage);
        }

        [Fact]
        public void SplitCloseThenShortSale_EstablishesCorrectShortState()
        {
            // The CORRECT way to hand porfolioUpdateForSell a transaction that crosses from long into
            // short: split it first (mirrors SecurityBookingRequestService.ProcessSellTransaction's
            // SCENARIO 3, and BookDiscountInstrument's equivalent fix). Holding 4,000,000 long, selling
            // 10,000,000: a close leg of exactly 4,000,000 zeroes the long, then the 6,000,000 excess opens
            // a fresh short via porfolioUpdateForShortSale.
            var bk = new SecurityBooking
            {
                FaceValue = 4_000_000m,
                Position = 4_000_000m,
                WeightedAverage = 101.25m,
                Consideration = 4_050_000m,
            };

            bk.porfolioUpdateForSell(new SecurityTransaction { FaceValue = 4_000_000m });
            bk.porfolioUpdateForShortSale(new SecurityTransaction
            {
                FaceValue = 6_000_000m,
                Price = 103m,
                Consideration = 6_180_000m
            });

            Assert.Equal(-6_000_000m, bk.FaceValue);
            Assert.Equal(103m, bk.WeightedAverage);              // the short's own sale price, not wiped to 0
            Assert.Equal(-6_180_000m, bk.Consideration);          // the short's own proceeds
            Assert.Equal(0m, bk.Premium);
            Assert.Equal(0m, bk.Discount);
            // Clean carrying value of the new short: −6,000,000 × 103/100 (equals Consideration here only
            // because this test's proceeds carry no accrued interest).
            Assert.Equal(-6_180_000m, bk.BookValue);
        }
    }
}
