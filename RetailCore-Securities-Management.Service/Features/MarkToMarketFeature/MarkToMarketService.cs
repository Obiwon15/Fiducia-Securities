using Newtonsoft.Json.Linq;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using RetailCore_Securities_Management.Service.Features.BookingFeature;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Service.Features.MarkToMarketFeature.Model;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using System.ComponentModel.DataAnnotations;
using RetailCore_Securities_Management.Service.Features.DiscountCalculationFeature.cs;
using Securities.Functions.Features.Discounts;
using Securities.Functions.Features.Bonds;
using RetailCore_Securities_Management.Service.Features.ProductFeature.Models;
using RetailCore_Securities_Management.Service.Features.ProductFeature;
using RetailCore_Securities_Management.Service.Util;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;

namespace RetailCore_Securities_Management.Service.Features.MarkToMarketFeature
{
    public class MarkToMarketService : IMarkToMarketService
    {
        private readonly IGenericRepository<SecurityBooking> _repoBooking;
        private readonly IGenericRepository<MarkToMarketInstrument> _repo;
        private readonly IGenericRepository<MarkToMarketRequest> _repoRequest;
        private readonly IGenericRepository<Product> _repoProduct;
        private readonly ISecurityActivityLogService _activitylogService;
        private readonly IBondCalculationService _calculator;
        private readonly IDiscountCalculatorService _discountCalc;
        public MarkToMarketService(IGenericRepository<SecurityBooking> repoBooking, IGenericRepository<MarkToMarketInstrument> repo, IGenericRepository<MarkToMarketRequest> repoRequest,
            IGenericRepository<Product> repoProduct, ISecurityActivityLogService activitylogService,
            IBondCalculationService calculator, IDiscountCalculatorService discountCalc)
        {
            _repoBooking = repoBooking;
            _repo = repo;
            _repoRequest = repoRequest;
            _repoProduct = repoProduct;
            _activitylogService = activitylogService;
            _calculator = calculator;
            _discountCalc = discountCalc;
        }

        public async Task<AppResponse<Guid>> UpdatePriceMTM(MarkToMarketSecuritiesModel model, AppUser user)
        {
            if (model.IsDraft)
            {
                var draftresult = await SaveDraftRequest(null, model, RequestType.Create, "MTM_Adjustment", user);

                return new AppResponse<Guid>(draftresult.data.Id, draftresult.message, null);
            }
            var result = await SaveRequest(model, RequestType.Create, "Purchase", user);

            return new AppResponse<Guid>(result.data.Id, result.message, null);
        }

        public async Task<AppResponse<List<MarkToMarketInstrument>>> SimulateMtmSecurities(List<MarkToMarketModel> model)
        {
            var mtmInstrumentRecords = new List<MarkToMarketInstrument>();
            foreach (var item in model)
            {
                var bookingRecord = (await _repoBooking.GetAllQueryable(x => x.SecurityName == item.InstrumentName)).FirstOrDefault();
                var product = await _repoProduct.GetByIdAsync(bookingRecord.ProductId);
                decimal newConsideration = BondsCalculator.CalcBondsTotalConsideration(bookingRecord.Position, item.NewPrice.Value, product.CouponRate.Value, 
                    item.RevaluationDate, product.MaturityDate, (int)product.CouponFrequency, 
                    (int)product.CountBasis);
                var mtmInstrument = new MarkToMarketInstrument
                {
                    InstrumentName = item.InstrumentName,
                    RevaluationDate = item.RevaluationDate,
                    PreviousPrice = bookingRecord.Price,
                    NewPrice = item.NewPrice,
                    ClosingRate = bookingRecord.DiscountRate,
                    PreviousYield = bookingRecord.Yield,
                    NewYield = item.NewYield,
                    PreviousRate = bookingRecord.DiscountRate,
                    NewRate = item.NewRate,
                    MtmAdjustmentAmount = item.ProductType == ProductType.InterestBearing ? 
                        BondsCalculator.MtmAdjtAmtLongBuy(newConsideration, bookingRecord.Consideration) :
                        DiscountsCalculator.CalculateMtmAdjustmentAmt_EOD(item.NewPrice.Value, bookingRecord.Price, bookingRecord.Position),
                    GainOrLossAmount = item.ProductType == ProductType.InterestBearing ?
                        BondsCalculator.MtmAdjtAmtLongBuy(newConsideration, bookingRecord.Consideration) :
                        DiscountsCalculator.CalculateMtmAdjustmentAmt_EOD(item.NewPrice.Value, bookingRecord.Price, bookingRecord.Position),
                    ProductType = item.ProductType
                };
                mtmInstrumentRecords.Add(mtmInstrument);
            }
            return new AppResponse<List<MarkToMarketInstrument>>(mtmInstrumentRecords, "MTM records", null);
        }

        public async Task<AppResponse<bool>> ApproveRequest(Guid requestId, AppUser user)
        {
            var record = await _repoRequest.GetByIdAsync(requestId);

            if (record is null)
                throw new ValidationException("Request not found");

            if (record.RequestStatus == RequestStatus.Draft)
                throw new ValidationException("You cannot approve a request in draft");

            if (record.RequestStatus == RequestStatus.Approved || record.RequestStatus == RequestStatus.InIssue)
                throw new ValidationException($"This request is {record.RequestStatus.ToString()}");

            var oldRecordValue = record;

            MarkToMarketMapper.RequestApprovalMapping(user, record);
            record.Updated_At = DateTime.UtcNow;

            switch (record.RequestType)
            {
                case RequestType.Create:
                    await ApproveMTMCreation(record, user);
                    break;
                case RequestType.Modify:
                    //await ApproveModification(record, user);
                    break;
            }

            return new AppResponse<bool>(true, $"Booking {record.RequestType.ToString()} approved", null);
        }

        public async Task<AppResponse<bool>> RejectRequest(Guid requestId, AppUser user, RejectRequestModel model)
        {
            var rejectrecord = await _repoRequest.GetByIdAsync(requestId);

            if (rejectrecord is null)
                throw new ValidationException("Request not found");

            if (rejectrecord.RequestStatus == RequestStatus.Draft)
                throw new ValidationException("You cannot approve a request in draft");

            if (rejectrecord.RequestStatus == RequestStatus.Approved || rejectrecord.RequestStatus == RequestStatus.InIssue)
                throw new ValidationException($"This request has already been {Approvemsg(rejectrecord.RequestStatus)}");

            var oldRejectRecord = rejectrecord;

            var rejectmsg = "";
            var routemsg = "";

            rejectrecord.RecentlyUpdatedMeta = model.RecentlyUpdatedMeta;
            rejectrecord.RecentlyUpdated = true;
            rejectrecord.RequestStatus = RequestStatus.InIssue;
            rejectrecord.Approved_By_Id = user.UserId;
            rejectrecord.Approved_By = user.FullName;
            rejectrecord.Approved_By_Branch_Id = user.Branch;
            rejectrecord.LastComment = "";
            rejectrecord.Updated_At = DateTime.UtcNow;
            rejectrecord.Reason = model.Reason;

            if (model?.RouteTo?.UserId != null)
            {
                rejectrecord.InitiatorId = model.RouteTo.UserId.Value;
                rejectrecord.InitiatorName = model.RouteTo.FullName ?? "";
                rejectrecord.Updated_At = DateTime.UtcNow;
                routemsg = $"and routed to {model.RouteTo.FullName}";
            }

            if (rejectrecord.RequestType == RequestType.Create)
                rejectmsg = $"Security booking creation rejected by {user.FullName} {routemsg}";

            if (rejectrecord.RequestType == RequestType.Modify)
                rejectmsg = $"Security booking modification rejected by {user.FullName} {routemsg}";

            rejectrecord.LastComment = rejectmsg;
            await _repoRequest.UpdateAsync(rejectrecord);
            return new AppResponse<bool>(true, $"Security booking {rejectrecord.RequestType.ToString()} rejected", null);
        }

        private async Task ApproveMTMCreation(MarkToMarketRequest request, AppUser user)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var model = JsonSerializer.Deserialize<MarkToMarketSecuritiesModel>(request.MetaInfo, options);

            foreach (var item in model.markToMarketModel)
            {
                var bookingRecord = (await _repoBooking.GetAllQueryable(x => x.SecurityName == item.InstrumentName)).FirstOrDefault();
                var productRepo = await _repoProduct.GetByIdAsync(bookingRecord.ProductId);
                decimal newConsideration = BondsCalculator.CalcBondsTotalConsideration(bookingRecord.Position, item.NewPrice.Value, productRepo.CouponRate.Value, item.RevaluationDate, productRepo.MaturityDate, (int)productRepo.CouponFrequency, (int)productRepo.CountBasis);

                var instrument = new MarkToMarketInstrument();
                var product = MarkToMarketMapper.MapToBooking(instrument, item, bookingRecord);
                var description = $"Mtm instrument added and approved for {product.InstrumentName} by {user.FullName}";

                product.Created_By = request.Created_By;
                product.Created_By_Id = request.Created_By_Id;
                product.Created_By_Branch = request.Created_By_Branch;
                product.Created_By_BranchName = request.Created_By_BranchName;

                product.MarkToMarketRequestId = request.Id;
                product.ApprovedOn = DateTime.UtcNow;
                product.Approved_By = user.FullName;
                product.Approved_By_Id = user.UserId;
                product.Approved_By_Branch_Id = user.BranchCode;

                product.InstrumentName = item.InstrumentName;
                product.RevaluationDate = item.RevaluationDate;
                product.PreviousPrice = bookingRecord.Price;
                product.NewPrice = item.NewPrice;
                product.ClosingRate = bookingRecord.DiscountRate;
                product.PreviousYield = bookingRecord.Yield;
                product.NewYield = item.NewYield;
                product.PreviousRate = bookingRecord.DiscountRate;
                product.NewRate = item.NewRate;
                product.MtmAdjustmentAmount = item.ProductType == ProductType.InterestBearing ?
                    BondsCalculator.MtmAdjtAmtLongBuy(newConsideration, bookingRecord.Consideration) :
                    DiscountsCalculator.CalculateMtmAdjustmentAmt_EOD(item.NewPrice.Value, bookingRecord.Price, bookingRecord.Position);
                product.GainOrLossAmount = item.MtmAdjustmentAmount;
                product.ProductType = item.ProductType;
                product.MarkToMarketRequestId = request.Id;

                await _repo.AddAsync(product);

                if (product.ProductType == ProductType.InterestBearing)
                {
                    var calc = _calculator.AllBondCalc(new()
                    {
                        CleanPrice = product.NewPrice,
                        FaceValue = bookingRecord.Position,
                        CouponRate = productRepo.CouponRate,
                        Interval = productRepo.CouponFrequency,
                        ValueDate = product.RevaluationDate,
                        MaturityDate = productRepo.MaturityDate,

                    }).Data;

                    bookingRecord.Price = product.NewPrice.Value;
                    bookingRecord.ValueDate = product.RevaluationDate;
                    bookingRecord.AccruedInterest = calc.AccruedInterest;
                    bookingRecord.DirtyPrice = calc.DirtyPrice;
                    bookingRecord.Yield = calc.YieldRate;
                    bookingRecord.Consideration = calc.BondConsideration;
                }
                else
                {
                    var calc = _discountCalc.AllTreasuryBillCalculation(new()
                    {
                        FaceValue = bookingRecord.Position,
                        DiscountInstrumentType = DiscountInstrubmentType.NIGPN,
                        Basis = productRepo.CountBasis,
                        DiscountRate = product.NewRate.Value,
                        ValueDate = product.RevaluationDate,
                        MaturityDate = productRepo.MaturityDate,

                    }).Data;

                    bookingRecord.DiscountRate = item.NewRate;
                    bookingRecord.Yield = item.NewYield.Value;
                    bookingRecord.ValueDate = product.RevaluationDate;
                    bookingRecord.AccruedInterest = calc.AccruedInterest;
                    bookingRecord.DirtyPrice = calc.DirtyPrice;
                    bookingRecord.Consideration = calc.TotalConsideration;
                }
                bookingRecord.Updated_At = DateTime.UtcNow;
            }

            request.RequestStatus = RequestStatus.Approved;

            await _repoRequest.UpdateAsync(request);
        }

        private async Task<(bool status, string message, MarkToMarketRequest data)> SaveDraftRequest(Guid? mtmInstrumentId, MarkToMarketSecuritiesModel model, RequestType requestType, string actiontype, AppUser user)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

            MarkToMarketRequest request = await GetOrCreateBookingRequest(model);
            MarkToMarketMapper.RequestMapping(model, requestType, actiontype, user, options, request);

            if (model.MarkToMarketRequestId is null)
                await _repoRequest.AddAsync(request);
            else
                await _repoRequest.UpdateAsync(request);

            return (true, "Request saved as draft", request);
        }

        private async Task<MarkToMarketRequest> GetOrCreateBookingRequest(MarkToMarketSecuritiesModel model)
        {
            MarkToMarketRequest request = null;
            if (model.MarkToMarketRequestId is null)
            {
                request = new MarkToMarketRequest();
            }
            else
            {
                request = await _repoRequest.GetByIdAsync(model.MarkToMarketRequestId.Value);
                if (request is null)
                    throw new ValidationException("Request not found");
            }
            return request;
        }

        private async Task<(bool status, string message, MarkToMarketRequest data)> SaveRequest(MarkToMarketSecuritiesModel model, RequestType requestType, string actiontype, AppUser user)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            MarkToMarketRequest request = await GetOrCreateBookingRequest(model);

            foreach (var item in model.markToMarketModel)
            {
                var booking = (await _repoBooking.GetAllQueryable(x => x.SecurityName == item.InstrumentName)).FirstOrDefault();

                item.PrevPrice = booking.Price;
                item.PrevYield = booking.Yield;
                item.ClosingRate = booking.DiscountRate;
            }

            MarkToMarketMapper.RequestMapping(model, requestType, actiontype, user, options, request);
            request.RequestStatus = RequestStatus.InReview;
            var description = "";

            //MarkToMarketInstrument booking = new();
            //booking.MapToBooking(model, );

            if (request.Id == Guid.Empty)
                await _repoRequest.AddAsync(request);
            else
                await _repoRequest.UpdateAsync(request);

            description = $"{model.markToMarketModel.Count()} MTM instruments {actiontype} submitted for approval by {user.FullName}";

            if (user.Is_Super.ToLower() == "true")
            {
                await ApproveRequest(request.Id, user);
            }
            else
            {
                request.MetaInfo = JsonSerializer.Serialize<MarkToMarketSecuritiesModel>(model, options);
                request.RequestStatus = RequestStatus.InReview;

                description = $"MTM creation request submitted by {user.FullName} at {DateTime.UtcNow.ToString()}";
                await _activitylogService.AddLog(new() { Description = description, SecurityBookingId = null, SecurityBookingRequestId = request.Id });
            }

            return (true, "Request saved", request);
        }

        public async Task<PagedResponse<IReadOnlyList<MarkToMarketInstrument>>> GetMtmSecurities(MarkToMarketFilter filter)
        {
            var records = await _repo.GetAllQueryable(x => x.ProductType == filter.ProductType, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            if (!string.IsNullOrEmpty(filter.Search))
            {
                records = records.Where(c => c.InstrumentName.ToLower().Contains(filter.Search.ToLower()));
            }

            if (filter.Start_Date is not null)
                records = records.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

            if (filter.End_Date is not null)
                records = records.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());

            var count = records.Count();

            var pagedResult = records.Paginate(filter.Page, filter.Page_Size);

            return new PagedResponse<IReadOnlyList<MarkToMarketInstrument>>("Success", pagedResult.ToList(), count, filter.Page, filter.Page_Size);
        }

        public async Task<AppResponse<object>> GetStats(string filterBy, ProductType? productType, AppUser user)
        {
            var records = await _repo.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            if (productType != null)
                records = records.Where(c => c.ProductType == productType);

            records = GenericFilters<MarkToMarketInstrument>
                   .ApplyOwnerFilter(filterBy, user, records);


            var anaytics = new Dictionary<string, int>();
            anaytics.Add("All", records.Count());

            return new AppResponse<object>(anaytics, "Stats");
        }

        public async Task<PagedResponse<IReadOnlyList<MarkToMarketRequest>>> GetMtmRequests(MarkToMarketFilter filter)
        {
            var records = await _repoRequest.GetAllQueryable(x => x.ProductType == filter.ProductType, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            //if (!string.IsNullOrEmpty(filter.Search))
            //{
            //    records = records.Where(c => c..ToLower().Contains(filter.Search.ToLower()));
            //}

            if (filter.Start_Date is not null)
                records = records.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

            if (filter.End_Date is not null)
                records = records.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());

            var count = records.Count();

            var pagedResult = records.Paginate(filter.Page, filter.Page_Size);

            return new PagedResponse<IReadOnlyList<MarkToMarketRequest>>("Success", pagedResult.ToList(), count, filter.Page, filter.Page_Size);
        }

        public async Task<AppResponse<MarkToMarketRequest>> GetMtmRequest(Guid requestId)
        {
            var record = await _repoRequest.GetByIdAsync(requestId);
            return new AppResponse<MarkToMarketRequest>(record, $"Booking {record.RequestType.ToString()} approved", null);
        }

        public async Task<AppResponse<object>> RequestStats(string filterBy, ProductType? productType, AppUser user)
        {
            var records = await _repoRequest.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            if (productType != null)
                records = records.Where(c => c.ProductType == productType);

            records = GenericFilters<MarkToMarketRequest>
                 .ApplyOwnerFilter(filterBy, user, records);

            var anaytics = new Dictionary<string, int>();
            anaytics.Add("All", records.Count());
            anaytics.Add("P", records.Count(c => c.RequestStatus == RequestStatus.InReview));
            anaytics.Add("D", records.Count(c => c.RequestStatus == RequestStatus.Draft));
            anaytics.Add("A", records.Count(c => c.RequestStatus == RequestStatus.Approved));
            anaytics.Add("R", records.Count(c => c.RequestStatus == RequestStatus.InIssue));

            return new AppResponse<object>(anaytics, "Stats");
        }

        public async Task<AppResponse<bool>> Delete(Guid requestId, AppUser user)
        {
            var record = await _repoRequest.GetByIdAsync(requestId);
            if (record is null)
                throw new ValidationException("Request with id not found");

            if (record.RequestStatus == RequestStatus.Approved)
                throw new ValidationException("You can't delete a request that has been approved");

            record.Deleted = true;
            record.Deleted_At = DateTime.UtcNow;
            record.Deleted_By_Id = user.UserId;

            await _repoRequest.UpdateAsync(record);
            return new AppResponse<bool>(true, "Request has been deleted", null);
        }

        private static string Approvemsg(RequestStatus status)
        {
            if (status == RequestStatus.InIssue)
                return "Rejected";
            if (status == RequestStatus.Approved)
                return "Approved";

            return "";
        }
    }
}
