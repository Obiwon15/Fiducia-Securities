using CsvHelper.Configuration.Attributes;
using CsvHelper.TypeConversion;
using Ganss.Excel;
using RetailCore_Securities_Management.Domain.Entities;

namespace RetailCore_Securities_Management.Service.Features.MarkToMarketFeature.BulkUploadMtm.Model
{
    public class BulkMtmImportModel
    {
        [Column("ProductCode")]
        [Name("ProductCode")]
        public string ProductName { get; set; }

        [Column("ValuationDate (MM/DD/YYYY)")]
        [Name("ValuationDate (MM/DD/YYYY)")]
        [Format("MM/dd/yyyy")]
        [TypeConverter(typeof(BulkMtmValuationDateConverter))]
        public DateOnly RevaluationDate { get; set; }

        [Column("NewPrice")]
        [Name("NewPrice")]
        public decimal? NewPrice { get; set; }
    }

    public class BulkMtmImportResponseModel
    {
        public const string NoActivePositionError =
            "No active position - Price will be stored but excluded from valuation";

        public const string DuplicateValuationDateError =
            "Duplicate valuation date is not allowed for the same instrument";

        public const string FutureValuationDateError =
            "Future valuation date is not allowed";

        public const string BackdatedValuationDateError =
            "Backdated valuation date is not allowed";

        public string InstrumentName { get; set; }
        public string InstrumentCode { get; set; }
        public ProductType ProductType { get; set; }
        public bool IsActive { get; set; } = true;
        public bool status { get; set; } = true;
        public decimal? NewPrice { get; set; }
        public List<string> Errors { get; set; } = new();
        public DateOnly RevaluationDate { get; set; }
        public Guid Id { get; set; } = Guid.NewGuid();

        public decimal? PreviousPrice { get; set; }
        public decimal? PreviousYield { get; set; }
        public decimal? PreviousRate { get; set; }

        public static bool HasBlockingErrors(IEnumerable<string> errors) =>
            errors?.Any(e => !string.Equals(e, NoActivePositionError, StringComparison.Ordinal)) == true;
    }
}
