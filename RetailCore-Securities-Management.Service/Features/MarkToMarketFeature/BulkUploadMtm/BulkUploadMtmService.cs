using DocumentFormat.OpenXml.Wordprocessing;
using NPOI.SS.Formula.Functions;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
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
        public readonly IMarkToMarketService _markToMarketService;

        public BulkUploadMtmService(IGenericRepository<SecurityBooking> repoBooking, IMarkToMarketService markToMarketService, IGenericRepository<Product> repoProduct)
        {
            _repoBooking = repoBooking;
            _markToMarketService = markToMarketService;
            _repoProduct = repoProduct;
        }
        public async Task<List<BulkMtmImportResponseModel>> Validate(List<BulkMtmImportModel> model)
        {
            List<BulkMtmImportResponseModel> items = new();
            foreach (var item in model)
            {
                items.Add(await MapResponse(item));
            }
            return items;
        }

        private async Task<BulkMtmImportResponseModel> MapResponse(BulkMtmImportModel item)
        {
            var response = new BulkMtmImportResponseModel
            {
                InstrumentName = item.InstrumentName,
                RevaluationDate = item.RevaluationDate,
                NewPrice = item.NewPrice,
                NewYield = item.NewYield,
                NewRate = item.NewRate,
                Errors = new List<string>()
            };

            var validator = new ValidatorMtmBulkUpload();
            response.Errors.AddRange(validator.Validate(response));

            var product = await _repoProduct.GetBy(x => x.SecurityName == item.InstrumentName || x.InstrumentName == item.InstrumentName);
            if (product is null)
            {
                response.Errors.Add("Instrument does not exist");
                response.status = false;
                return response;
            }

            if (product.State != ProductState.Active)
                response.Errors.Add("Instrument is not active");

            var bookings = (await _repoBooking
                .GetAllQueryable(x => x.ProductId == product.Id)).ToList();

            var checkBookingExist = bookings.FirstOrDefault(x => x.SecurityName == item.InstrumentName || x.InstrumentName == item.InstrumentName);
            if (checkBookingExist is null)
            {
                response.Errors.Add($"Instrument name {response.InstrumentName} does not exist in bookings");
            }
            else
            {
                response.PreviousPrice = checkBookingExist.Price;
                response.PreviousYield = checkBookingExist.Yield;
                response.PreviousRate = checkBookingExist.DiscountRate;
            }

            response.ProductType = checkBookingExist.ProductType;

            if (response.ProductType != ProductType.InterestBearing)
            {
                if (response.ProductType != ProductType.NonInterestBearing)
                {
                    response.Errors.Add($"Product type {response.ProductType} is invalid");
                }
            }

            // Booking checks
            var activePositionBooking = bookings.FirstOrDefault(x => Math.Abs(x.Position) > 0m);

            var anyEligibleCategory = bookings.Any(x =>
                x.Portfolio_Type_Category == Portfolio_Type_Category.FVPL ||
                x.Portfolio_Type_Category == Portfolio_Type_Category.FVOCI);

            if (!anyEligibleCategory)
                response.Errors.Add("Instrument category does not support MTM (FVPL/FVOCI only)");

            if (activePositionBooking is null)
                response.Errors.Add("No active position");

            var basisBooking = activePositionBooking ?? bookings.FirstOrDefault();

            if (basisBooking != null)
            {
                if (item.RevaluationDate < basisBooking.TradeDate)
                    response.Errors.Add("Valuation date cannot be earlier than trade date");

                if (item.RevaluationDate > basisBooking.MaturityDate)
                    response.Errors.Add("Instrument matured before valuation date");
            }

            var allowFutureDate = string.Equals(
                Environment.GetEnvironmentVariable("MTM_ALLOW_FUTURE_DATE"),
                "true",
                StringComparison.OrdinalIgnoreCase);

            if (!allowFutureDate && item.RevaluationDate > DateOnly.FromDateTime(DateTime.UtcNow))
                response.Errors.Add("Future valuation date is not allowed");

            if (response.ProductType == ProductType.InterestBearing)
            {
                if (!response.NewPrice.HasValue)
                {
                    response.Errors.Add("New Price is empty for interest bearing");
                }
                else if (item.NewPrice <= 0)
                {
                    response.Errors.Add("New price must be greater than zero");
                }
            }
            else
            {
                if (!response.NewRate.HasValue || !response.NewYield.HasValue)
                {
                    response.Errors.Add("hese fields new rate or new yield is empty for non interest bearin");
                }
                else if (response.NewRate <= 0 || response.NewYield <= 0)
                {
                    response.Errors.Add("New rate and yield must be greater than zero");
                }
            }

            response.status = response.Errors.Count > 0 ? false : true;

            return response;
        }

        public async Task<AppResponse<Guid>> AddMtmBulkUpload(List<BulkMtmImportResponseModel> request, ProductType productType, AppUser user, string comment)
        {
            var mtmList = new List<MarkToMarketModel>();
            foreach (var item in request)
            {
                var mtmRecord = new MarkToMarketModel
                {
                    InstrumentName = item.InstrumentName,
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
