using RetailCore_Securities_Management.Domain.Common;

namespace RetailCore_Securities_Management.Domain.Entities
{
    public class SubPortfolio : BaseEntity
    {
        public string SubPortfolioName { get; set; }
        public string SubPortfolioCode { get; set; }
        public Portfolio_Type_Category PortfolioCategory { get; set; }
        public string SubPortfolioCurrency { get; set; }
        public SubPortfolioStatus Status { get; set; }
        public string Description { get; set; }

        // ── Aggregation fields (rolled up from SecurityBookings) ──
        public decimal TotalFaceValue { get; set; }
        public decimal TotalBookValue { get; set; }
        public decimal TotalPremium { get; set; }
        public decimal TotalDiscount { get; set; }
        public decimal SubPortfolioEIR { get; set; }
        public DateTime? LastAggregatedAt { get; set; }

        // ── Valuation roll-up fields (written by Valuation Engine after each EOD run) ──
        public decimal TotalFairValue { get; set; }
        public decimal TotalUnrealisedGainLoss { get; set; }

        /// <summary>
        /// Populated by OCI Recycling, not by the Valuation Engine.
        /// Included here so a single migration covers all three roll-up fields.
        /// </summary>
        public decimal TotalRealisedGainLoss { get; set; }
    }

    public enum SubPortfolioStatus
    {
        Active = 0,
        Inactive = 1
    }
}

