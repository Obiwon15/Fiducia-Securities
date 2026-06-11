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
            return IsCsvFile(file)
                ? ReadBulkImportModelsFromCsv(stream)
                : ReadBulkImportModelsFromExcel(stream);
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
            var seenInstrumentName = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var item in model)
            {
                var nameKey = NormalizeBulkInstrumentName(item.ProductName);
                if (!string.IsNullOrEmpty(nameKey) && !seenInstrumentName.Add(nameKey))
                {
                    items.Add(DuplicateInstrumentRowResponse(item));
                    continue;
                }

                items.Add(await MapResponse(item, items));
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

        private static BulkMtmImportResponseModel DuplicateInstrumentRowResponse(BulkMtmImportModel item)
        {
            return new BulkMtmImportResponseModel
            {
                InstrumentName = item.ProductName,
                RevaluationDate = item.RevaluationDate,
                NewPrice = item.NewPrice,
                status = false,
                Errors = new List<string>
                {
                    "Duplicate instrument name."
                }
            };
        }

        private static string NormalizeBulkInstrumentName(string instrumentName) =>
            (instrumentName ?? string.Empty).Trim();

        private static string NormalizeInstrumentCode(string instrumentCode)
        {
            return (instrumentCode ?? string.Empty).Trim().ToUpperInvariant();
        }

        private async Task<BulkMtmImportResponseModel> MapResponse(BulkMtmImportModel item,
            List<BulkMtmImportResponseModel> processedItems)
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

            var product = await _repoProduct.GetBy(x => x.ProductName == item.ProductName || x.InstrumentName == item.ProductName);
            if (product is null)
            {
                response.Errors.Add("Instrument does not exist");
            }
            else
            {
                response.InstrumentCode = product.SecurityCode;
           //     response.InstrumentName = product.SecurityName ?? response.InstrumentName;
                if (product.State != ProductState.Active)
                    response.Errors.Add("Instrument is not active");

                var instrumentCode = NormalizeInstrumentCode(product.SecurityCode);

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

                //if (existingMtmRows.Any(x => x.RevaluationDate == item.RevaluationDate))
                //    response.Errors.Add("This instrument has already been updated today");

                //var duplicateUploadKey = $"{instrumentCode}:{item.RevaluationDate:yyyy-MM-dd}";
                //var hasDuplicateInUpload = processedItems.Any(x =>
                //    NormalizeInstrumentCode(x.InstrumentCode) == instrumentCode &&
                //    x.RevaluationDate == item.RevaluationDate);
                //if (hasDuplicateInUpload)
                //    response.Errors.Add("This instrument has already been updated today");

                var lastApprovedMtmDate = existingMtmRows
                    .Where(x => x.ApprovedOn.HasValue)
                    .Select(x => x.RevaluationDate)
                    .OrderByDescending(x => x)
                    .FirstOrDefault();

                if (lastApprovedMtmDate != default && item.RevaluationDate < lastApprovedMtmDate)
                    response.Errors.Add("Valuation date cannot be earlier than last approved MTM date");

                var bookings = (await _repoBooking
                    .GetAllQueryable(x => x.ProductId == product.Id)).FirstOrDefault(x => x.SecurityName == product.SecurityName);

                //var checkBookingExist = bookings.FirstOrDefault(x => x.SecurityName == item.InstrumentName || x.InstrumentName == item.InstrumentName);
                //var checkBookingExist = bookings.FirstOrDefault(x => x.SecurityName == product.SecurityName);

                if (bookings is null)
                {
                    response.IsActive = false;
                    response.ProductType = product.ProductType;
                    response.Errors.Add(BulkMtmImportResponseModel.NoActivePositionError);
                }
                else
                {
                    response.IsActive = true;
                    response.ProductType = bookings.ProductType;

                    if (response.ProductType != ProductType.InterestBearing)
                    {
                        if (response.ProductType != ProductType.NonInterestBearing)
                        {
                            response.Errors.Add($"Product type {response.ProductType} is invalid");
                        }
                    }

                    var anyEligibleCategory =
                        bookings.Portfolio_Type_Category == Portfolio_Type_Category.FVPL ||
                        bookings.Portfolio_Type_Category == Portfolio_Type_Category.FVOCI;

                    if (!anyEligibleCategory)
                        response.Errors.Add("Instrument category does not support MTM (FVPL/FVOCI only)");

                    if (item.RevaluationDate < bookings.TradeDate)
                        response.Errors.Add("Valuation date cannot be earlier than trade date");

                    if (item.RevaluationDate > bookings.MaturityDate)
                        response.Errors.Add("Instrument matured before valuation date");
                }

                // Booking checks
                //}

                //var allowFutureDate = string.Equals(
                //    Environment.GetEnvironmentVariable("MTM_ALLOW_FUTURE_DATE"),
                //    "true",
                //    StringComparison.OrdinalIgnoreCase);

                //if (!allowFutureDate && item.RevaluationDate > DateOnly.FromDateTime(DateTime.UtcNow))
                //    response.Errors.Add("Future valuation date is not allowed");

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

            var mtmList = await ToValidatedMtmModels(validationInput);

            var model = new MarkToMarketSecuritiesModel
            {
                ProductType = productType,
                IsDraft = false,
                markToMarketModel = mtmList,
                Comment = comment
            };

            var result = await _markToMarketService.UpdatePriceMTM(model, user);

            return result;
        }
    }
}
