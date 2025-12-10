using System;

namespace RetailCore_Securities_Management.Service.Features.SubPortfolioFeature.Models
{
    public class DeactivateSubPortfolioModel
    {
        public Guid SubPortfolioId { get; set; }
        public string Reason { get; set; }
        public bool SaveAsDraft { get; set; } = false;
    }
}

