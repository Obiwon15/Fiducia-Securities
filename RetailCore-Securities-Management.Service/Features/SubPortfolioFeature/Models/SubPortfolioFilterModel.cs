using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;

namespace RetailCore_Securities_Management.Service.Features.SubPortfolioFeature.Models
{
    public class SubPortfolioFilterModel : BaseFilter
    {
        public Portfolio_Type_Category? Classification { get; set; }
        public string Currency { get; set; }
        public SubPortfolioStatus? Status { get; set; }
        public string Code { get; set; }
        public string Name { get; set; }
    }
}

