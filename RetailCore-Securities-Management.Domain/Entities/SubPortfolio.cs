using RetailCore_Securities_Management.Domain.Common;

namespace RetailCore_Securities_Management.Domain.Entities
{
    public class SubPortfolio : BaseEntity
    {
        public string Name { get; set; }
        public string Code { get; set; }
        public Portfolio_Type_Category Classification { get; set; }
        public string Currency { get; set; }
        public SubPortfolioStatus Status { get; set; }
        public string Description { get; set; }
    }

    public enum SubPortfolioStatus
    {
        Active = 0,
        Inactive = 1
    }
}

