using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static Securities_Revaluation_Job.Utilitites.Enums;

namespace Securities_Revaluation_Job.Data
{
    public class MarkToMarketInstrument : BaseEntity
    {
        public Guid MarkToMarketRequestId { get; set; }
        public string InstrumentName { get; set; }
        public DateOnly RevaluationDate { get; set; }


        #region Interest Bearing Instruments
        public decimal? PreviousPrice { get; set; }
        public decimal? NewPrice { get; set; }
        #endregion


        #region Non Interest Bearing Instruments
        public decimal? ClosingRate { get; set; }
        public decimal? PreviousYield { get; set; }
        public decimal? NewYield { get; set; }
        public decimal? PreviousRate { get; set; }
        public decimal? NewRate { get; set; }
        #endregion


        public decimal MtmAdjustmentAmount { get; set; }
        public decimal? GainOrLossAmount { get; set; }
        public ProductType ProductType { get; set; }
        public bool IsValidated { get; set; } = false;
    }

    public class MarketDataSnapshot
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid InstrumentId { get; set; }
        public string InstrumentName { get; set; }
        public DateOnly EffectiveDate { get; set; }
        public decimal? LatestPrice { get; set; }
        public decimal? Yield { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }


    public class MarkToMarketValuationDto
    {
        public string InstrumentName { get; set; } = string.Empty;
        public decimal LatestPrice { get; set; }
        public decimal Yield { get; set; }
        public DateTime EffectiveDate { get; set; }
    }

    public class MarkToMarketSnapshot
    {
        public Guid InstrumentId { get; set; }
        public string InstrumentName { get; set; }
        public DateOnly EffectiveDate { get; set; }
        public decimal? LatestPrice { get; set; }
        public decimal? Yield { get; set; }
    }
}
