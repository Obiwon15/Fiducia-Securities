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
        public decimal? PreviousPrice { get; set; }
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
        public bool IsActive { get; set; } = true;
    }

    public class MarkToMarketSecuritiesModel
    {
        public Guid? MarkToMarketRequestId { get; set; }
        public Guid? BatchId { get; set; }
        public ProductType ProductType { get; set; }
        public bool IsDraft { get; set; }
        public string Comment { get; set; }
        public List<MarkToMarketModel> markToMarketModel { get; set; }
    }
}
