using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;

namespace RetailCore_Securities_Management.Service.Features.SubPortfolioFeature.Models
{
    public class SubPortfolioFilterModel : BaseFilter
    {
        public Portfolio_Type_Category? PortfolioCategory { get; set; }
        public string SubPortfolioCurrency { get; set; }
        public SubPortfolioStatus? Status { get; set; }
        public string SubPortfolioCode { get; set; }
        public string SubPortfolioName { get; set; }
    }
}

