using RetailCore_Securities_Management.Domain.Common;

namespace RetailCore_Securities_Management.Domain.Models
{
    /// <summary>
    /// Three-level Weighted Average Yield (WAY) summary appended to the
    /// interest-bearing instruments response.
    ///
    /// Formula (all levels):  WAY = Σ(Weight × Yield) / ΣWeight
    ///   Weight = BookValue
    ///   Yield  = CouponRate (instrument-level EIR)
    /// </summary>
    public class WaySummary
    {
        /// <summary>
        /// Level 1 — One entry per sub-portfolio.
        /// WAY = Σ(InstrumentBookValue × CouponRate) / ΣInstrumentBookValue
        /// </summary>
        public List<SubPortfolioWay> SubPortfolios { get; set; } = new();

        /// <summary>
        /// Level 2 — One entry per accounting portfolio category (HTM, FVOCI, FVPL).
        /// WAY = Σ(SubPortfolioBV × SubPortfolioWAY) / ΣSubPortfolioBV
        /// </summary>
        public List<PortfolioWay> Portfolios { get; set; } = new();

        /// <summary>
        /// Level 3 — Enterprise-wide WAY across all portfolio categories.
        /// WAY = Σ(PortfolioBV × PortfolioWAY) / ΣPortfolioBV
        /// </summary>
        public decimal EnterpriseWay { get; set; }

        /// <summary>Total book value across all portfolios (denominator of Level 3).</summary>
        public decimal EnterpriseTotalBookValue { get; set; }
    }

    /// <summary>Level 1 — WAY for a single sub-portfolio.</summary>
    public class SubPortfolioWay
    {
        public string SubPortfolioId { get; set; }
        public string SubPortfolioName { get; set; }
        public Portfolio_Type_Category PortfolioCategory { get; set; }

        /// <summary>Sum of BookValue for all instruments in this sub-portfolio (CouponRate > 0).</summary>
        public decimal TotalBookValue { get; set; }

        /// <summary>
        /// Weighted Average Yield for this sub-portfolio.
        /// = Σ(InstrumentBV × CouponRate) / ΣInstrumentBV
        /// Expressed as a percentage (e.g. 11.33 means 11.33%).
        /// </summary>
        public decimal WeightedAverageYield { get; set; }
    }

    /// <summary>Level 2 — WAY for a single portfolio category.</summary>
    public class PortfolioWay
    {
        public Portfolio_Type_Category Category { get; set; }

        /// <summary>Sum of TotalBookValue across all sub-portfolios in this category.</summary>
        public decimal TotalBookValue { get; set; }

        /// <summary>
        /// Weighted Average Yield for this portfolio category.
        /// = Σ(SubPortfolioBV × SubPortfolioWAY) / ΣSubPortfolioBV
        /// Expressed as a percentage.
        /// </summary>
        public decimal WeightedAverageYield { get; set; }
    }
}
