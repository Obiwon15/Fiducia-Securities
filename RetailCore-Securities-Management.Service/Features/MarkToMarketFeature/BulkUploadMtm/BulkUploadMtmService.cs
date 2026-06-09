using System.ComponentModel.DataAnnotations;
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
                    InstrumentName = "FGN-BONDS01172029",
                    NewPrice = 50m,
                    MarketPrice = 50m,
                    RevaluationDate = new DateOnly(2026, 4, 9),
                    ProductType = ProductType.InterestBearing
                }
            ];
        }

        public async Task<List<BulkMtmImportResponseModel>> Validate(List<BulkMtmImportModel> model)
        {
            List<BulkMtmImportResponseModel> items = new();
            var seenInstrumentName = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var item in model)
            {
                var nameKey = NormalizeBulkInstrumentName(item.InstrumentName);
                if (!string.IsNullOrEmpty(nameKey) && !seenInstrumentName.Add(nameKey))
                {
                    items.Add(DuplicateInstrumentRowResponse(item));
                    continue;
                }

                items.Add(await MapResponse(item, items));
            }

            return items;
        }

        private static BulkMtmImportResponseModel DuplicateInstrumentRowResponse(BulkMtmImportModel item)
        {
            return new BulkMtmImportResponseModel
            {
                InstrumentCode = item.InstrumentCode,
                InstrumentName = item.InstrumentName,
                RevaluationDate = item.RevaluationDate,
                MarketPrice = item.MarketPrice ?? item.NewPrice,
                NewPrice = item.NewPrice ?? item.MarketPrice,
                NewYield = item.NewYield,
                NewRate = item.NewRate,
                ProductType = item.ProductType,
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
                InstrumentCode = item.InstrumentCode,
                InstrumentName = item.InstrumentName,
                RevaluationDate = item.RevaluationDate,
                MarketPrice = item.MarketPrice ?? item.NewPrice,
                NewPrice = item.NewPrice ?? item.MarketPrice,
                NewYield = item.NewYield,
                NewRate = item.NewRate,
                Errors = new List<string>()
            };

            var validator = new ValidatorMtmBulkUpload();
            response.Errors.AddRange(validator.Validate(response));

            const decimal maxPrice = 100_000_000_000m;
            const decimal maxYieldRate = 100_000_000_000m;
            var rowPrice = response.NewPrice ?? response.MarketPrice;
            if (rowPrice.HasValue && Math.Abs(rowPrice.Value) > maxPrice)
                response.Errors.Add($"Market price must not exceed {maxPrice:N0}.");
            if (response.NewYield.HasValue && Math.Abs(response.NewYield.Value) > maxYieldRate)
                response.Errors.Add($"New yield must not exceed {maxYieldRate:N0}.");
            if (response.NewRate.HasValue && Math.Abs(response.NewRate.Value) > maxYieldRate)
                response.Errors.Add($"New rate must not exceed {maxYieldRate:N0}.");

            var product = await _repoProduct.GetBy(x => x.ProductName == item.InstrumentName || x.InstrumentName == item.InstrumentName);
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
                    response.Errors.Add($"Instrument name {response.InstrumentName} does not exist in bookings");
                }
                else
                {
                    response.ProductType = bookings.ProductType;

                    if (response.ProductType != ProductType.InterestBearing)
                    {
                        if (response.ProductType != ProductType.NonInterestBearing)
                        {
                            response.Errors.Add($"Product type {response.ProductType} is invalid");
                        }
                    }

                    var activePositionBooking = Math.Abs(bookings.Position);

                    var anyEligibleCategory =
                        bookings.Portfolio_Type_Category == Portfolio_Type_Category.FVPL ||
                        bookings.Portfolio_Type_Category == Portfolio_Type_Category.FVOCI;

                    if (!anyEligibleCategory)
                        response.Errors.Add("Instrument category does not support MTM (FVPL/FVOCI only)");

                    if (activePositionBooking <= 0)
                    {
                        response.Errors.Add("No active position — Price will be stored but excluded from valuation");
                    }

                    //var basisBooking = activePositionBooking ?? bookings.FirstOrDefault();

                    //if (basisBooking != null)
                    //{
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

                if (response.ProductType == ProductType.InterestBearing)
                {
                    if (!response.NewPrice.HasValue)
                    {
                        response.Errors.Add("Market Price is empty for interest bearing");
                    }
                    else if (response.NewPrice <= 0)
                    {
                        response.Errors.Add("Market Price must be greater than zero");
                    }
                }
                else
                {
                    if (!response.NewRate.HasValue || !response.NewYield.HasValue)
                    {
                        response.Errors.Add("These fields new rate or new yield is empty for non interest bearing");
                    }
                    else if (response.NewRate <= 0 || response.NewYield <= 0)
                    {
                        response.Errors.Add("New rate and yield must be greater than zero");
                    }
                }
            }

            response.status = response.Errors.Count > 0 ? false : true;

            return response;
        }

        public async Task<AppResponse<Guid>> AddMtmBulkUpload(List<BulkMtmImportResponseModel> request, ProductType productType, AppUser user, string comment)
        {
            var invalid = request.Where(x => x.status == false || (x.Errors?.Count ?? 0) > 0).ToList();
            if (invalid.Count > 0)
                throw new ValidationException(
                    "Bulk upload contains rows that failed validation; fix or remove them before submitting.");

            var mtmList = new List<MarkToMarketModel>();
            foreach (var item in request)
            {
                var product = await _repoProduct.GetBy(x => x.SecurityName == item.InstrumentName || x.InstrumentName == item.InstrumentName);
                var mtmRecord = new MarkToMarketModel
                {
                    InstrumentName = product?.SecurityName ?? item.InstrumentName,
                    InstrumentCode = product?.SecurityCode,
                    RevaluationDate = item.RevaluationDate,
                    NewPrice = item.NewPrice,
                    NewRate = item.NewRate,
                    NewYield = item.NewYield,
                    MtmAdjustmentAmount = 0,
                    ProductType = item.ProductType,
                };
                mtmList.Add(mtmRecord);
            }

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
