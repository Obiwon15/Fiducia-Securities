using ValidationException = System.ComponentModel.DataAnnotations.ValidationException;
using System.Globalization;
using System.Text;
using CsvHelper;
using CsvHelper.Configuration;
using Ganss.Excel;
using Microsoft.AspNetCore.Http;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.MarkToMarketFeature.BulkUploadMtm.Function;
using RetailCore_Securities_Management.Service.Features.MarkToMarketFeature.BulkUploadMtm.Model;
using RetailCore_Securities_Management.Service.Features.MarkToMarketFeature.Model;

namespace RetailCore_Securities_Management.Service.Features.MarkToMarketFeature.BulkUploadMtm
{
    public class BulkUploadMtmService : IBulkUploadMtmService
    {
        private readonly IGenericRepository<SecurityBooking> _repoBooking;
        private readonly IGenericRepository<Product> _repoProduct;
        private readonly IGenericRepository<MarkToMarketInstrument> _repoMtm;
        public readonly IMarkToMarketService _markToMarketService;

        public BulkUploadMtmService(IGenericRepository<SecurityBooking> repoBooking, IMarkToMarketService markToMarketService, IGenericRepository<Product> repoProduct,
            IGenericRepository<MarkToMarketInstrument> repoMtm)
        {
            _repoBooking = repoBooking;
            _markToMarketService = markToMarketService;
            _repoProduct = repoProduct;
            _repoMtm = repoMtm;
        }

        public List<BulkMtmImportModel> GetBulkUploadTemplateData() 
        {
            return
            [
                new BulkMtmImportModel
                {
                    ProductName = "FGN-BONDS01172029",
                    NewPrice = 50m,
                    RevaluationDate = new DateOnly(2026, 4, 9)
                }
            ];
        }

        public byte[] GenerateBulkUploadTemplateExcel()
        {
            var template = GetBulkUploadTemplateData();
            using var stream = new MemoryStream();
            var excelMapper = new ExcelMapper();
            excelMapper.AddMapping<BulkMtmImportModel>("ValuationDate (MM/DD/YYYY)", x => x.RevaluationDate).CustomFormat = "mm/dd/yyyy";
            excelMapper.Save(stream, template, "MTMBulkUpload");
            return stream.ToArray();
        }

        public byte[] GenerateBulkUploadTemplateCsv()
        {
            var template = GetBulkUploadTemplateData();
            using var memoryStream = new MemoryStream();
            using var writer = new StreamWriter(memoryStream, Encoding.UTF8, leaveOpen: true);
            using var csv = new CsvWriter(writer, GetBulkUploadCsvConfiguration());
            csv.WriteRecords(template);
            writer.Flush();
            return memoryStream.ToArray();
        }

        public List<BulkMtmImportModel> ReadBulkImportModels(IFormFile file)
        {
            if (file == null || file.Length == 0)
                throw new ValidationException("No file uploaded.");

            using var stream = file.OpenReadStream();
            var records = IsCsvFile(file)
                ? ReadBulkImportModelsFromCsv(stream)
                : ReadBulkImportModelsFromExcel(stream);

            foreach (var record in records)
                record.ProductName = record.ProductName?.Trim();

            return records;
        }

        private static List<BulkMtmImportModel> ReadBulkImportModelsFromExcel(Stream stream)
        {
            var mapper = new ExcelMapper(stream);
            return mapper.Fetch<BulkMtmImportModel>().ToList();
        }

        private static List<BulkMtmImportModel> ReadBulkImportModelsFromCsv(Stream stream)
        {
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            using var csv = new CsvReader(reader, GetBulkUploadCsvConfiguration());
            return csv.GetRecords<BulkMtmImportModel>().ToList();
        }

        private static CsvConfiguration GetBulkUploadCsvConfiguration() =>
            new(CultureInfo.InvariantCulture)
            {
                HasHeaderRecord = true,
                MissingFieldFound = null,
                HeaderValidated = null
            };

        private static bool IsCsvFile(IFormFile file)
        {
            var extension = Path.GetExtension(file.FileName)?.ToLowerInvariant();
            if (extension == ".csv")
                return true;
            if (extension is ".xlsx" or ".xls")
                return false;

            var contentType = file.ContentType?.ToLowerInvariant();
            if (contentType == "text/csv")
                return true;
            if (contentType is "application/vnd.ms-excel" or "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")
                return false;

            return false;
        }

        public async Task<List<BulkMtmImportResponseModel>> Validate(List<BulkMtmImportModel> model)
        {
            List<BulkMtmImportResponseModel> items = new();
            var seenInstrumentValuationDates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var item in model)
            {
                var uploadKey = BuildUploadInstrumentDateKey(item.ProductName, item.RevaluationDate);
                if (!string.IsNullOrEmpty(uploadKey) && !seenInstrumentValuationDates.Add(uploadKey))
                {
                    items.Add(DuplicateValuationDateRowResponse(item));
                    continue;
                }

                items.Add(await MapResponse(item));
            }

            return items;
        }

        public async Task<List<BulkMtmImportResponseModel>> ValidateForSubmit(List<BulkMtmImportModel> model)
        {
            var validationResult = await Validate(model);
            var invalid = validationResult
                .Where(x => !x.status || BulkMtmImportResponseModel.HasBlockingErrors(x.Errors))
                .ToList();
            if (invalid.Count > 0)
                throw new ValidationException(
                    "Submission contains rows that failed validation; fix or remove them before submitting.");

            return validationResult;
        }

        public async Task<List<MarkToMarketModel>> ToValidatedMtmModels(List<BulkMtmImportModel> model)
        {
            var validationResult = await ValidateForSubmit(model);
            return await MapToMtmModels(validationResult);
        }

        private async Task<List<MarkToMarketModel>> MapToMtmModels(List<BulkMtmImportResponseModel> validationResult)
        {
            var mtmList = new List<MarkToMarketModel>();

            foreach (var item in validationResult)
            {
                var product = await _repoProduct.GetBy(x =>
                    x.SecurityName == item.InstrumentName || x.InstrumentName == item.InstrumentName);

                mtmList.Add(new MarkToMarketModel
                {
                    InstrumentName = product?.SecurityName ?? item.InstrumentName,
                    InstrumentCode = product?.SecurityCode ?? item.InstrumentCode,
                    RevaluationDate = item.RevaluationDate,
                    NewPrice = item.NewPrice,
                    MtmAdjustmentAmount = 0,
                    ProductType = item.ProductType,
                    IsActive = item.IsActive,
                });
            }

            return mtmList;
        }

        private static BulkMtmImportResponseModel DuplicateValuationDateRowResponse(BulkMtmImportModel item)
        {
            return new BulkMtmImportResponseModel
            {
                InstrumentName = item.ProductName,
                RevaluationDate = item.RevaluationDate,
                NewPrice = item.NewPrice,
                status = false,
                Errors = new List<string>
                {
                    BulkMtmImportResponseModel.DuplicateValuationDateError
                }
            };
        }

        private static string NormalizeBulkInstrumentName(string instrumentName) =>
            (instrumentName ?? string.Empty).Trim();

        private static string BuildUploadInstrumentDateKey(string instrumentName, DateOnly revaluationDate)
        {
            var nameKey = NormalizeBulkInstrumentName(instrumentName);
            if (string.IsNullOrEmpty(nameKey) || revaluationDate == default)
                return string.Empty;

            return $"{nameKey}|{revaluationDate:yyyy-MM-dd}";
        }

        private async Task<BulkMtmImportResponseModel> MapResponse(BulkMtmImportModel item)
        {
            var response = new BulkMtmImportResponseModel
            {
                InstrumentName = item.ProductName,
                RevaluationDate = item.RevaluationDate,
                NewPrice = item.NewPrice,
                Errors = new List<string>()
            };

            var validator = new ValidatorMtmBulkUpload();
            response.Errors.AddRange(validator.Validate(response));

            const decimal maxPrice = 100_000_000_000m;
            if (response.NewPrice.HasValue && Math.Abs(response.NewPrice.Value) > maxPrice)
                response.Errors.Add($"New price must not exceed {maxPrice:N0}.");

            // Only today or a future date is allowed — backdating is the only date restriction here.
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            if (item.RevaluationDate != default && item.RevaluationDate < today)
                response.Errors.Add(BulkMtmImportResponseModel.BackdatedValuationDateError);

            var product = await _repoProduct.GetBy(x => x.SecurityName == item.ProductName || x.InstrumentName == item.ProductName);
            if (product is null)
            {
                response.Errors.Add("Instrument does not exist");
            }
            else
            {
                response.InstrumentCode = product.SecurityCode;
           //   response.InstrumentName = product.SecurityName ?? response.InstrumentName;
                if (product.State != ProductState.Active)
                    response.Errors.Add("Instrument is not active");

                var existingMtmRows = await _repoMtm.GetAsync(x =>
                    !x.Deleted &&
                    (x.InstrumentName == product.SecurityName || x.InstrumentName == product.InstrumentName));

                if (product.ProductType == ProductType.InterestBearing)
                {
                    var latestIbMtm = existingMtmRows
                        .Where(x => x.ProductType == ProductType.InterestBearing)
                        .OrderByDescending(x => x.RevaluationDate)
                        .ThenByDescending(x => x.Updated_At)
                        .ThenByDescending(x => x.Id)
                        .FirstOrDefault();
                    if (latestIbMtm != null)
                        response.PreviousPrice = latestIbMtm.PreviousPrice;
                }
                else if (product.ProductType == ProductType.NonInterestBearing)
                {
                    var latestNibMtm = existingMtmRows
                        .Where(x => x.ProductType == ProductType.NonInterestBearing)
                        .OrderByDescending(x => x.RevaluationDate)
                        .ThenByDescending(x => x.Updated_At)
                        .ThenByDescending(x => x.Id)
                        .FirstOrDefault();
                    if (latestNibMtm != null)
                    {
                        response.PreviousYield = latestNibMtm.NewYield ?? latestNibMtm.PreviousYield;
                        response.PreviousRate = latestNibMtm.NewRate ?? latestNibMtm.PreviousRate;
                    }
                }

                if (existingMtmRows.Any(x => x.RevaluationDate == item.RevaluationDate))
                    response.Errors.Add(BulkMtmImportResponseModel.DuplicateValuationDateError);

                var lastApprovedMtmDate = existingMtmRows
                    .Where(x => x.ApprovedOn.HasValue)
                    .Select(x => x.RevaluationDate)
                    .OrderByDescending(x => x)
                    .FirstOrDefault();

                if (lastApprovedMtmDate != default && item.RevaluationDate < lastApprovedMtmDate)
                    response.Errors.Add("Valuation date cannot be earlier than last approved MTM date");

                //var bookings = (await _repoBooking
                //    .GetAllQueryable(x => x.ProductId == product.Id)).FirstOrDefault(x => x.SecurityName == product.SecurityName);

                var productBookings = (await _repoBooking
                    .GetAllQueryable(x => x.ProductId == product.Id))
                    .Where(x => x.SecurityName == product.SecurityName)
                    .ToList();

                //var checkBookingExist = bookings.FirstOrDefault(x => x.SecurityName == item.InstrumentName || x.InstrumentName == item.InstrumentName);
                //var checkBookingExist = bookings.FirstOrDefault(x => x.SecurityName == product.SecurityName);

                // Prefer an FVPL/FVOCI holding — those are the ones MTM will actually value. The
                // previous code took a single FirstOrDefault booking and checked ITS category, so an
                // instrument ALSO held in HTM could hand back the HTM booking and be wrongly rejected
                // as "does not support MTM" even though eligible FVPL/FVOCI holdings exist and need the price.
                var eligibleBookings = productBookings
                    .Where(x => x.Portfolio_Type_Category == Portfolio_Type_Category.FVPL ||
                                x.Portfolio_Type_Category == Portfolio_Type_Category.FVOCI)
                    .ToList();
                var representative = eligibleBookings.FirstOrDefault() ?? productBookings.FirstOrDefault();

                //if (bookings is null)
                if (representative is null)
                {
                    response.IsActive = false;
                    response.ProductType = product.ProductType;
                    response.Errors.Add(BulkMtmImportResponseModel.NoActivePositionError);
                }
                else
                {
                    response.IsActive = true;
                    //response.ProductType = bookings.ProductType;
                    response.ProductType = representative.ProductType;

                    if (response.ProductType != ProductType.InterestBearing)
                    {
                        if (response.ProductType != ProductType.NonInterestBearing)
                        {
                            response.Errors.Add($"Product type {response.ProductType} is invalid");
                        }
                    }

                    //var anyEligibleCategory =
                    //    bookings.Portfolio_Type_Category == Portfolio_Type_Category.FVPL ||
                    //    bookings.Portfolio_Type_Category == Portfolio_Type_Category.FVOCI;

                    //if (!anyEligibleCategory)

                    // Eligible if ANY holding of this instrument is FVPL/FVOCI (not just the first one).
                    if (!eligibleBookings.Any())
                        response.Errors.Add("Instrument category does not support MTM (FVPL/FVOCI only)");

                    //if (item.RevaluationDate < bookings.TradeDate)

                    // Validate the revaluation date against the ELIGIBLE holdings (the ones MTM values):
                    // on/after the earliest eligible trade date and on/before maturity.
                    var checkBookings = eligibleBookings.Any() ? eligibleBookings : productBookings;
                    if (item.RevaluationDate < checkBookings.Min(x => x.TradeDate))
                        response.Errors.Add("Valuation date cannot be earlier than trade date");

                    //if (item.RevaluationDate > bookings.MaturityDate)
                    if (item.RevaluationDate > checkBookings.Max(x => x.MaturityDate))
                        response.Errors.Add("Instrument matured before valuation date");
                }

            }

            response.status = !BulkMtmImportResponseModel.HasBlockingErrors(response.Errors);

            return response;
        }

        public async Task<AppResponse<Guid>> AddMtmBulkUpload(List<BulkMtmImportResponseModel> request, ProductType productType, AppUser user, string comment)
        {
            var validationInput = request.Select(x => new BulkMtmImportModel
            {
                ProductName = x.InstrumentName,
                RevaluationDate = x.RevaluationDate,
                NewPrice = x.NewPrice
            }).ToList();

            var validationResult = await Validate(validationInput);
            var validRows = validationResult.Where(IsSubmittable).ToList();
            var skippedRows = validationResult.Where(x => !IsSubmittable(x)).ToList();

            if (validRows.Count == 0)
                return new AppResponse<Guid>($"No rows were submitted. {DescribeSkippedRows(skippedRows)}");

            var model = new MarkToMarketSecuritiesModel
            {
                ProductType = productType,
                IsDraft = false,
                markToMarketModel = await MapToMtmModels(validRows),
                Comment = comment
            };

            var result = await _markToMarketService.UpdatePriceMTM(model, user);

            if (skippedRows.Count > 0)
                result.Message = $"{result.Message} {DescribeSkippedRows(skippedRows)}".Trim();

            return result;
        }

        private static bool IsSubmittable(BulkMtmImportResponseModel row) =>
            row.status && !BulkMtmImportResponseModel.HasBlockingErrors(row.Errors);

        private static string DescribeSkippedRows(IEnumerable<BulkMtmImportResponseModel> skippedRows) =>
            $"{skippedRows.Count()} row(s) skipped due to validation errors: " +
            string.Join("; ", skippedRows.Select(r =>
                $"{r.InstrumentName} ({r.RevaluationDate:yyyy-MM-dd}): {string.Join(", ", r.Errors)}"));
    }
}
