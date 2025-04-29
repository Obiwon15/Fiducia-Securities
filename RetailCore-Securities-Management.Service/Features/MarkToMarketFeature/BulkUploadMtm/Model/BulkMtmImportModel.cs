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
        [Column("InstrumentName")]
        public string InstrumentName { get; set; }

        [Column("RevaluationDate")]
        public DateOnly? RevaluationDate { get; set; }

        #region Interest Bearing Instruments

        //[Column("PreviousPrice")]
        //public decimal? PreviousPrice { get; set; }

        [Column("NewPrice")]
        public decimal? NewPrice { get; set; }

        #endregion

        #region Non Interest Bearing Instruments

        //[Column("ClosingRate")]
        //public decimal? ClosingRate { get; set; }

        //[Column("PreviousYield")]
        //public decimal? PreviousYield { get; set; }

        [Column("NewYield")]
        public decimal? NewYield { get; set; }

        //[Column("PreviousRate")]
        //public decimal? PreviousRate { get; set; }

        [Column("NewRate")]
        public decimal? NewRate { get; set; }

        #endregion

        [Column("ProductType")]
        public string ProductType { get; set; }
    }

    public class BulkMtmImportResponseModel : BulkMtmImportModel
    {
        public bool status { get; set; } = true;
        public List<string> Errors { get; set; } = new();
        public Guid Id { get; set; } = Guid.NewGuid();
    }
}
