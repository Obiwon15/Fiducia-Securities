using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Entities.MarkToMarket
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
        public bool IsActive { get; set; } = true;

        [NotMapped]
        public string InstrumentCode { get; set; }

        [NotMapped]
        public string Category { get; set; }

        [NotMapped]
        public DateTime? LastMtmDate { get; set; }

        [NotMapped]
        public decimal? CurrentPrice { get; set; }

        [NotMapped]
        public string Status { get; set; }
    }
}
