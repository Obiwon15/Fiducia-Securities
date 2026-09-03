using RetailCore_Securities_Management.Domain.Models;

namespace RetailCore_Securities_Management.Service.Features.SubPortfolioFeature.Models
{
    public class SubPortfolioListResponse
    {
        public PagedResponse<List<SubPortfolioDetailsModel>> Data { get; set; }
        public Dictionary<string, int> Summary { get; set; }
    }
}
