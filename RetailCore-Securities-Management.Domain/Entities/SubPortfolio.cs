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
    }

    public enum SubPortfolioStatus
    {
        Active = 0,
        Inactive = 1
    }
}

