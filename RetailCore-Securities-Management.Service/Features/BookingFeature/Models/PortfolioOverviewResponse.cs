namespace RetailCore_Securities_Management.Service.Features.BookingFeature.Models
{
    /// <summary>
    /// Top-level response returned by GET v1/booking/overview.
    /// Drives the full Bank Position / Bank Wide Data / Holdings Allocation /
    /// Trading Activity / Portfolio Summary dashboard screen.
    /// </summary>
    public class PortfolioOverviewResponse
    {
        public DateTime AsOfDate { get; set; }

        /// <summary>Three per-portfolio cards (FVPL, FVOCI, HTM).</summary>
        public List<PortfolioCardData> BankPosition { get; set; } = new();

        public BankWideData BankWideData { get; set; } = new();

        public HoldingsAllocationData HoldingsAllocation { get; set; } = new();

        public TradingActivityData TradingActivity { get; set; } = new();

        /// <summary>Per-portfolio row in the Portfolio Summary table.</summary>
        public List<PortfolioSummaryRow> PortfolioSummary { get; set; } = new();
        /// <summary>Daily MTM P&amp;L totals for the bank-wide line chart (date-filterable).</summary>
        public List<PLMovementPoint> PLMovementOverTime { get; set; } = new();

        /// <summary>Net OCI movement for FVOCI holdings within the filter period.</summary>
        public decimal OciMovement { get; set; }
    }

    // ── Portfolio cards ──────────────────────────────────────────────────────

    public class PortfolioCardData
    {
        public string Category { get; set; }           // "FVPL" | "FVOCI" | "HTM"
        public decimal BookValue { get; set; }
        public decimal MarketValue { get; set; }

        /// <summary>
        /// Unrealized P&amp;L for FVPL / HTM, Unrealized OCI for FVOCI.
        /// Derived from the sum of Mtm_Adjustment_Amount.
        /// </summary>
        public decimal UnrealizedPLOrOCI { get; set; }

        public decimal AccruedInterest { get; set; }
        public int SubPortfolioCount { get; set; }
        public int InstrumentCount { get; set; }
    }

    // ── Bank-wide aggregates ─────────────────────────────────────────────────

    public class BankWideData
    {
        public decimal TotalMarketValue { get; set; }
        public decimal TotalBookValue { get; set; }
        public decimal TotalFaceValue { get; set; }
        /// <summary>Bank-wide weighted-average cost (clean price per 100 face): ΣBookValue / ΣFaceValue × 100, over long holdings.</summary>
        public decimal WeightedAverageCost { get; set; }
        public decimal SettledBookValue { get; set; }
        public decimal UnsettledBookValue { get; set; }
        public decimal SettledMarketValue { get; set; }
        public decimal UnsettledMarketValue { get; set; }
        public int UnsettledTradesCount { get; set; }

        /// <summary>Sum of Mtm_Adjustment_Amount for FVPL + HTM holdings.</summary>
        public decimal TotalUnrealizedPL { get; set; }

        /// <summary>Sum of Mtm_Adjustment_Amount for FVOCI holdings.</summary>
        public decimal TotalUnrealizedOCI { get; set; }

        /// <summary>
        /// YTD realized P&amp;L — computed from sell-type bookings as
        /// Σ(Consideration − carrying amount sold).
        /// </summary>
        public decimal TotalRealizedPL { get; set; }

        public decimal TotalAccruedInterest { get; set; }
    }

    // ── Holdings allocation pie ───────────────────────────────────────────────

    public class HoldingsAllocationData
    {
        public decimal TotalValue { get; set; }
        public decimal InterestBearingValue { get; set; }
        public decimal DiscountInstrumentValue { get; set; }
        public decimal InterestBearingPercentage { get; set; }
        public decimal DiscountInstrumentPercentage { get; set; }
    }

    // ── Trading activity pie ─────────────────────────────────────────────────

    public class TradingActivityData
    {
        public decimal TotalValue { get; set; }
        public decimal PurchaseValue { get; set; }
        public decimal SaleValue { get; set; }
        public decimal PurchasePercentage { get; set; }
        public decimal SalePercentage { get; set; }
    }

    // ── Portfolio Summary table ───────────────────────────────────────────────

    public class SutValue
    {
        public decimal Settled { get; set; }
        public decimal Unsettled { get; set; }
        public decimal Total { get; set; }
    }

    public class PortfolioSummaryRow
    {
        public string Portfolio { get; set; }     // "FVPL" | "FVOCI" | "HTM"
        public SutValue FaceValue { get; set; }   // S / U / T
        public SutValue BookValue { get; set; }   // S / U / T
        public SutValue MarketValue { get; set; } // S / U / T

        /// <summary>Unrealized P&amp;L (FVPL/HTM) or OCI (FVOCI). Null if N/A.</summary>
        public decimal? UnrealizedPLOrOCI { get; set; }

        /// <summary>Realized P&amp;L from sell transactions. Null when not applicable (HTM N/A).</summary>
        public decimal? RealizedPL { get; set; }

        public decimal AccruedInterest { get; set; }

        /// <summary>
        /// Weighted average EIR across all holdings in this portfolio category.
        /// WAY = Σ(BookValue × PortfolioEIR) / ΣBookValue
        /// </summary>
        public decimal AvgEIRWeighted { get; set; }
        /// <summary>
        /// Weighted-average cost (clean price per 100 face) across this portfolio's holdings.
        /// WAC = Σ(BookValue) / Σ(FaceValue) × 100, over long holdings.
        /// </summary>
        public decimal WeightedAverageCost { get; set; }
        public int SubPortfolioCount { get; set; }
        public int InstrumentCount { get; set; }
    }
}
