using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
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
        public readonly IMarkToMarketService _markToMarketService;

        public BulkUploadMtmService(IGenericRepository<SecurityBooking> repoBooking, IMarkToMarketService markToMarketService)
        {
            _repoBooking = repoBooking;
            _markToMarketService = markToMarketService;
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
            BulkMtmImportResponseModel response = new();
            List<string> errors = new List<string>();
            var validator = new ValidatorMtmBulkUpload();

            response.InstrumentName = item.InstrumentName;
            response.RevaluationDate = item.RevaluationDate;
            response.NewPrice = item.NewPrice;
            response.NewYield = item.NewYield;
            response.NewRate = item.NewRate;

            var validationErrors = validator.Validate(response);
            response.Errors = validationErrors;

            var checkBookingExist = (await _repoBooking.GetAllQueryable(x => x.SecurityName == item.InstrumentName)).FirstOrDefault();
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

            if (response.ProductType == ProductType.InterestBearing)
            {
                if (response.NewPrice is null)
                {
                    response.Errors.Add($"New Price is empty for interest bearing");
                }
            }
            else
            {
                if (response.NewRate is null || response.NewYield is null)
                {
                    response.Errors.Add($"These fields new rate or new yield is empty for non interest bearing");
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
