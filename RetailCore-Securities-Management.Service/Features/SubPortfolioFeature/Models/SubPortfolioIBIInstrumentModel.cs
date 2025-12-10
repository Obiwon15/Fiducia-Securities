using System;

namespace RetailCore_Securities_Management.Service.Features.SubPortfolioFeature.Models
{
    public class SubPortfolioIBIInstrumentModel
    {
        public string InstrumentName { get; set; }
        public Guid InstrumentId { get; set; }
        public decimal FaceValue { get; set; }
        public decimal SettledBookValue { get; set; }
        public decimal UnsettledBookValue { get; set; }
        public decimal TotalBookValue { get; set; }
        public decimal WeightedAveragePrice { get; set; }
        public decimal WeightedAverageDirtyPrice { get; set; }
    }
}

