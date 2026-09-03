using RetailCore_Securities_Management.Domain.Common;

namespace RetailCore_Securities_Management.Domain.Entities.Booking
{
    /// <summary>
    /// Snapshot & Freeze Engine — portfolio-level snapshot (PRD §10).
    /// One row per Portfolio_Type_Category (FVPL/FVOCI/HTM) per business date, aggregated
    /// from that date's PositionSnapshot rows.
    /// </summary>
    public class PortfolioSnapshot : BaseEntity
    {
        public Guid RunId { get; set; }
        public string BatchId { get; set; }
        public DateOnly BusinessDate { get; set; }
        public int SnapshotVersion { get; set; }

        public Portfolio_Type_Category Portfolio { get; set; }
        public string Currency { get; set; }

        public decimal OpeningFaceValue { get; set; }
        public decimal ClosingFaceValue { get; set; }
        public decimal OpeningBookValue { get; set; }
        public decimal ClosingBookValue { get; set; }
        public decimal OpeningMarketValue { get; set; }
        public decimal ClosingMarketValue { get; set; }
        public decimal TotalAccruedCoupon { get; set; }
        public decimal TotalCouponReceivable { get; set; }
        public decimal TotalCouponReceivedToday { get; set; }
        public decimal TotalEirInterest { get; set; }
        public decimal TotalPremiumAmortized { get; set; }
        public decimal TotalFairValueGainLoss { get; set; }
        public decimal TotalOciBalance { get; set; }
        public decimal TotalEclBalance { get; set; }
        public int TotalPositions { get; set; }
        public decimal WeightedAverageEIR { get; set; }
    }
}
