using CsvHelper;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using System.Globalization;

namespace RetailCore_Securities_Management.Service.Util
{
    /// <summary>
    /// Generic CSV export helper: serializes any row type via CsvHelper (correct quoting/escaping,
    /// unlike a hand-built string) and writes it to wwwroot/downloads, returning a downloadable URL.
    /// Reuses the existing convention set by SecurityBookngService.Queries.cs's CsvExporter/DownloadAsCsv
    /// path, generalized so new report endpoints don't need their own hardcoded serializer.
    /// </summary>
    public static class CsvFileExporter
    {
        public static string ToCsv<T>(IEnumerable<T> items)
        {
            using var writer = new StringWriter();
            using var csv = new CsvWriter(writer, CultureInfo.InvariantCulture);
            csv.WriteRecords(items);
            return writer.ToString();
        }

        /// <summary>
        /// Serializes <paramref name="items"/> to CSV, writes it to wwwroot/downloads/{fileNamePrefix}_{timestamp}.csv,
        /// and returns the absolute download URL built from the current request's host/scheme.
        /// </summary>
        public static string WriteAndGetUrl<T>(
            IEnumerable<T> items,
            string fileNamePrefix,
            IWebHostEnvironment env,
            IHttpContextAccessor httpContextAccessor)
        {
            var csv = ToCsv(items);

            var fileName = $"{fileNamePrefix}_{DateTime.UtcNow:yyyyMMdd_HHmmss}.csv";
            var filePath = Path.Combine(env.WebRootPath, "downloads", fileName);

            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
            File.WriteAllText(filePath, csv);

            var baseUrl = httpContextAccessor.HttpContext?.Request?.Host.Value;
            var scheme = httpContextAccessor.HttpContext?.Request?.Scheme;
            return $"{scheme}://{baseUrl}/downloads/{fileName}";
        }
    }
}
