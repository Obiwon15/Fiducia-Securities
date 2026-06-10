using System.Globalization;
using CsvHelper;
using CsvHelper.Configuration;
using CsvHelper.TypeConversion;

namespace RetailCore_Securities_Management.Service.Features.MarkToMarketFeature.BulkUploadMtm.Model
{
    public class BulkMtmValuationDateConverter : DefaultTypeConverter
    {
        private static readonly string[] AcceptedFormats =
        [
            "MM-dd-yyyy",
            "M-d-yyyy",
            "MM/dd/yyyy",
            "M/d/yyyy",
            "yyyy-MM-dd"
        ];

        public override object ConvertFromString(string text, IReaderRow row, MemberMapData memberMapData)
        {
            if (string.IsNullOrWhiteSpace(text))
                return default(DateOnly);

            var trimmed = text.Trim();
            if (DateOnly.TryParseExact(trimmed, AcceptedFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                return date;

            if (DateOnly.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
                return date;

            throw new TypeConverterException(
                this,
                memberMapData,
                text,
                row.Context,
                $"Valuation date '{text}' is invalid. Use MM-DD-YYYY format.");
        }

        public override string ConvertToString(object value, IWriterRow row, MemberMapData memberMapData)
        {
            return value is DateOnly date
                ? date.ToString("MM-dd-yyyy", CultureInfo.InvariantCulture)
                : string.Empty;
        }
    }
}
