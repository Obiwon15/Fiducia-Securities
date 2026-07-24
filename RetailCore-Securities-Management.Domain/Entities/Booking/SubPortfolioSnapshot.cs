using RetailCore_Securities_Management.Domain.Common;

namespace RetailCore_Securities_Management.Domain.Entities.Booking
{
    /// <summary>
    /// Snapshot & Freeze Engine — sub-portfolio-level snapshot (PRD §11).
    /// One row per SubPortfolio per business date, aggregated from that date's
    /// PositionSnapshot rows.
    /// </summary>
    public class SubPortfolioSnapshot : BaseEntity
    {
        public Guid RunId { get; set; }
        public string BatchId { get; set; }
        public DateOnly BusinessDate { get; set; }
        public int SnapshotVersion { get; set; }

        public Guid SubPortfolioId { get; set; }
        public string SubPortfolioName { get; set; }
        public Portfolio_Type_Category ParentPortfolio { get; set; }
        public string Currency { get; set; }

        public decimal OpeningFaceValue { get; set; }
        public decimal ClosingFaceValue { get; set; }
        public decimal OpeningBookValue { get; set; }
        public decimal ClosingBookValue { get; set; }
        public decimal OpeningMarketValue { get; set; }
        public decimal ClosingMarketValue { get; set; }
        public decimal AccruedCoupon { get; set; }
        public decimal CouponReceivable { get; set; }
        public decimal CouponReceivedToday { get; set; }
        public decimal EirInterest { get; set; }
        public decimal PremiumAmortization { get; set; }
        public decimal OciBalance { get; set; }
        public decimal EclBalance { get; set; }
        public decimal WeightedAverageEIR { get; set; }
        public int PositionCount { get; set; }
    }
}
