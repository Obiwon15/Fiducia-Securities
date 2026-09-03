using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;

namespace RetailCore_Securities_Management.Service.Features.SubPortfolioFeature.Models
{
    public class SubPortfolioDetailsModel
    {
        public Guid Id { get; set; }
        public string SubPortfolioName { get; set; }
        public string SubPortfolioCode { get; set; }
        public Portfolio_Type_Category PortfolioCategory { get; set; }
        public string SubPortfolioCurrency { get; set; }
        public SubPortfolioStatus Status { get; set; }
        public string Description { get; set; }
        public decimal FaceValue { get; set; }
        public decimal ProfitOrLossOnMTM { get; set; }
        public DateTime Created_At { get; set; }
        public DateTime Updated_At { get; set; }
        public string Created_By { get; set; }
        public bool HasHistoricalTrades { get; set; }
        public bool HasActivePositions { get; set; }
    }
}

