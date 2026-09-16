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
            Assert.Equal(0m, bk.BookValue);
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
        }
    }
}
