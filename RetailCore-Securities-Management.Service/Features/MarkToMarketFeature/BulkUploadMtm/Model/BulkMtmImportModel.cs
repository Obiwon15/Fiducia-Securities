using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using RetailCore_Securities_Management.Domain.Entities;

namespace RetailCore_Securities_Management.Service.Features.MarkToMarketFeature.BulkUploadMtm.Model
{
    public class BulkMtmImportModel
    {
        [Column("InstrumentCode")]
        public string InstrumentCode { get; set; }

        [Column("InstrumentName")]
        public string InstrumentName { get; set; }

        [Column("RevaluationDate")]
        public DateOnly RevaluationDate { get; set; }

        #region Interest Bearing Instruments

        [Column("NewPrice")]
        public decimal? NewPrice { get; set; }

        [Column("MarketPrice")]
        public decimal? MarketPrice { get; set; }

        #endregion

        #region Non Interest Bearing Instruments

        [Column("NewYield")]
        public decimal? NewYield { get; set; }

        [Column("NewRate")]
        public decimal? NewRate { get; set; }

        #endregion

        public ProductType ProductType { get; set; }
    }

    public class BulkMtmImportResponseModel : BulkMtmImportModel
    {
        public bool status { get; set; } = true;
        public List<string> Errors { get; set; } = new();
        public Guid Id { get; set; } = Guid.NewGuid();

        public decimal? PreviousPrice { get; set; }
        public decimal? PreviousYield { get; set; }
        public decimal? PreviousRate { get; set; }
    }
}
