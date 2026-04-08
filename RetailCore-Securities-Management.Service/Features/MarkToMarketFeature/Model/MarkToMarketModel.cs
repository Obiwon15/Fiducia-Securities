using RetailCore_Securities_Management.Domain.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.MarkToMarketFeature.Model
{
    public class MarkToMarketModel
    {
        public Guid? MarkToMarketRequestId { get; set; }
        public string InstrumentCode { get; set; }
        public string InstrumentName { get; set; }
        public DateOnly RevaluationDate { get; set; }
        #region Interest Bearing Instruments
        public decimal? PrevPrice { get; set; }
        public decimal? NewPrice { get; set; }
        #endregion

        #region Non Interest Bearing Instruments
        public decimal? PrevYield { get; set; }
        public decimal? ClosingRate { get; set; }
        public decimal? NewYield { get; set; }
        public decimal? NewRate { get; set; }
        #endregion
        public decimal MtmAdjustmentAmount { get; set; }
        public ProductType ProductType { get; set; }
    }

    public class MarkToMarketSecuritiesModel
    {
        public Guid? MarkToMarketRequestId { get; set; }
        public ProductType ProductType { get; set; }
        public bool IsDraft { get; set; }
        public string Comment { get; set; }
        public List<MarkToMarketModel> markToMarketModel { get; set; }
    }

    public class MtmValidationLineResult
    {
        public string InstrumentCode { get; set; }
        public string InstrumentName { get; set; }
        public bool Passed { get; set; }
        public List<string> Errors { get; set; } = new();
        public List<string> Warnings { get; set; } = new();
    }

    public class MtmValidationResult
    {
        public int TotalRecords { get; set; }
        public int PassedRecords { get; set; }
        public int FailedRecords { get; set; }
        public List<MtmValidationLineResult> Lines { get; set; } = new();
    }
}
