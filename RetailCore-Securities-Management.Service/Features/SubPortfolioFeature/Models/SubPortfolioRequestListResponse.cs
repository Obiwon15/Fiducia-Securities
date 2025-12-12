using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using System.Collections.Generic;

namespace RetailCore_Securities_Management.Service.Features.SubPortfolioFeature.Models
{
    public class SubPortfolioRequestListResponse
    {
        public PagedResponse<IReadOnlyList<SubPortfolioRequest>> Data { get; set; }
        public Dictionary<string, int> Summary { get; set; }
    }
}
