using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;

namespace RetailCore_Securities_Management.Service.Features.SubPortfolioFeature.Models
{
    public class ApproveRejectRequestModel
    {
        public string Action { get; set; } // "approve" or "reject"
        public string Reason { get; set; } = string.Empty;
    }
}

