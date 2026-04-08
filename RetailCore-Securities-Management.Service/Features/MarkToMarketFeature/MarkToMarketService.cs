using DocumentFormat.OpenXml.InkML;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json.Linq;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature;
using RetailCore_Securities_Management.Service.Features.DiscountCalculationFeature.cs;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using RetailCore_Securities_Management.Service.Features.MarkToMarketFeature.Model;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;
using RetailCore_Securities_Management.Service.Util;
using Securities.Functions.Features.Bonds;
using Securities.Functions.Features.Discounts;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics.Metrics;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.MarkToMarketFeature
{
    public class MarkToMarketService : IMarkToMarketService
    {
        private readonly IGenericRepository<SecurityBooking> _repoBooking;
        private readonly IGenericRepository<MarkToMarketInstrument> _repo;
        private readonly IGenericRepository<MarkToMarketRequest> _repoRequest;
        private readonly IGenericRepository<Product> _repoProduct;
        private readonly IGenericRepository<PortfolioCategory> _repoPortfolioCategory;
        private readonly ISecurityActivityLogService _activitylogService;
        private readonly IBondCalculationService _calculator;
        private readonly IDiscountCalculatorService _discountCalc;
        private readonly IJournalPostService _journalPostService;
        private readonly ILogger<MarkToMarketService> _logger;
        public MarkToMarketService(IGenericRepository<SecurityBooking> repoBooking, IGenericRepository<MarkToMarketInstrument> repo, IGenericRepository<MarkToMarketRequest> repoRequest,
            IGenericRepository<Product> repoProduct, IGenericRepository<PortfolioCategory> repoPortfolioCategory, ISecurityActivityLogService activitylogService,
            IBondCalculationService calculator, IDiscountCalculatorService discountCalc, IJournalPostService journalPostService, ILogger<MarkToMarketService> logger)
        {
            _repoBooking = repoBooking;
            _repo = repo;
            _repoRequest = repoRequest;
            _repoProduct = repoProduct;
            _repoPortfolioCategory = repoPortfolioCategory;
            _activitylogService = activitylogService;
            _calculator = calculator;
            _discountCalc = discountCalc;
            _journalPostService = journalPostService;
            _logger = logger;
        }

        public async Task<AppResponse<Guid>> UpdatePriceMTM(MarkToMarketSecuritiesModel model, AppUser user)
        {
            if (model.IsDraft)
            {
                var draftresult = await SaveDraftRequest(null, model, RequestType.Create, "MTM_Adjustment", user);

                return new AppResponse<Guid>(draftresult.data.Id, draftresult.message, null);
            }

            var validationResult = await RunValidation(model);
            if (validationResult.Data.FailedRecords > 0)
                throw new ValidationException($"Validation failed for {validationResult.Data.FailedRecords} record(s). Run validation and fix the failed rows before submission.");

            var result = await SaveRequest(model, RequestType.Create, "Purchase", user);

            return new AppResponse<Guid>(result.data.Id, result.message, null);
        }

        public async Task<AppResponse<MtmValidationResult>> RunValidation(MarkToMarketSecuritiesModel model)
        {
            var result = new MtmValidationResult();
            if (model?.markToMarketModel == null || model.markToMarketModel.Count == 0)
            {
                result.TotalRecords = 0;
                result.FailedRecords = 1;
                result.Lines.Add(new MtmValidationLineResult
                {
                    Passed = false,
                    Errors = new List<string> { "No records supplied for validation" }
                });
                return new AppResponse<MtmValidationResult>(result, "Validation completed");
            }

            var duplicateInBatch = model.markToMarketModel
                .GroupBy(x => new { Instrument = (x.InstrumentCode ?? x.InstrumentName ?? string.Empty).Trim(), x.RevaluationDate })
                .Where(g => !string.IsNullOrWhiteSpace(g.Key.Instrument) && g.Count() > 1)
                .Select(g => $"{g.Key.Instrument}::{g.Key.RevaluationDate:yyyy-MM-dd}")
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var item in model.markToMarketModel)
            {
                var line = new MtmValidationLineResult
                {
                    InstrumentCode = item.InstrumentCode,
                    InstrumentName = item.InstrumentName
                };

                var product = await ResolveProduct(item);
                if (product is null)
                {
                    line.Errors.Add("Instrument does not exist");
                    line.Passed = false;
                    result.Lines.Add(line);
                    continue;
                }

                line.InstrumentCode = product.SecurityCode;
                line.InstrumentName = product.SecurityName;

                if (product.State != ProductState.Active)
                    line.Errors.Add("Instrument is not active");

                var bookings = (await _repoBooking.GetAllQueryable(x => x.ProductId == product.Id)).ToList();
                var activePositionBooking = bookings.FirstOrDefault(x => Math.Abs(x.Position) > 0m);
                var anyEligibleCategory = bookings.Any(x => x.Portfolio_Type_Category == Portfolio_Type_Category.FVPL || x.Portfolio_Type_Category == Portfolio_Type_Category.FVOCI);
                if (!anyEligibleCategory)
                    line.Errors.Add("Instrument category does not support MTM (FVPL/FVOCI only)");

                if (activePositionBooking is null)
                    line.Warnings.Add("No active position - price will be stored but excluded from valuation");

                var basisBooking = activePositionBooking ?? bookings.FirstOrDefault();
                if (basisBooking != null)
                {
                    if (item.RevaluationDate < basisBooking.TradeDate)
                        line.Errors.Add("Valuation date cannot be earlier than instrument trade date");
                    if (item.RevaluationDate > basisBooking.MaturityDate)
                        line.Errors.Add("Instrument matured before valuation date");
                }

                var allowFutureDate = string.Equals(Environment.GetEnvironmentVariable("MTM_ALLOW_FUTURE_DATE"), "true", StringComparison.OrdinalIgnoreCase);
                if (!allowFutureDate && item.RevaluationDate > DateOnly.FromDateTime(DateTime.UtcNow))
                    line.Errors.Add("Future valuation date is not allowed");

                var latestApprovedDate = (await _repo.GetAllQueryable(x => x.InstrumentName == product.SecurityName))
                    .OrderByDescending(x => x.RevaluationDate)
                    .Select(x => (DateOnly?)x.RevaluationDate)
                    .FirstOrDefault();
                if (latestApprovedDate.HasValue && item.RevaluationDate < latestApprovedDate.Value)
                    line.Errors.Add($"Valuation date cannot be earlier than last approved MTM date ({latestApprovedDate.Value:yyyy-MM-dd})");

                var duplicateApprovedDate = (await _repo.GetAllQueryable(x => x.InstrumentName == product.SecurityName && x.RevaluationDate == item.RevaluationDate)).Any();
                if (duplicateApprovedDate)
                    line.Errors.Add("Duplicate valuation date already exists for instrument");

                var batchKey = $"{(item.InstrumentCode ?? item.InstrumentName ?? string.Empty).Trim()}::{item.RevaluationDate:yyyy-MM-dd}";
                if (duplicateInBatch.Contains(batchKey))
                    line.Errors.Add("Duplicate instrument and valuation date within batch");

                if (model.ProductType == ProductType.InterestBearing)
                {
                    if (!item.NewPrice.HasValue)
                        line.Errors.Add("New price is required");
                    else if (item.NewPrice.Value <= 0)
                        line.Errors.Add("New price must be greater than zero");
                }
                else
                {
                    if (!item.NewRate.HasValue || !item.NewYield.HasValue)
                        line.Errors.Add("New rate and new yield are required");
                    else if (item.NewRate.Value <= 0 || item.NewYield.Value <= 0)
                        line.Errors.Add("New rate and new yield must be greater than zero");
                }

                line.Passed = line.Errors.Count == 0;
                result.Lines.Add(line);
            }

            result.TotalRecords = result.Lines.Count;
            result.PassedRecords = result.Lines.Count(x => x.Passed);
            result.FailedRecords = result.Lines.Count(x => !x.Passed);
            return new AppResponse<MtmValidationResult>(result, "Validation completed");
        }

        public async Task<AppResponse<List<MarkToMarketInstrument>>> SimulateMtmSecurities(List<MarkToMarketModel> model)
        {
            var mtmInstrumentRecords = new List<MarkToMarketInstrument>();
            foreach (var item in model)
            {
                var bookingRecord = (await _repoBooking.GetAllQueryable(x => x.SecurityName == item.InstrumentName)).FirstOrDefault();
                var product = await _repoProduct.GetByIdAsync(bookingRecord.ProductId);
                //decimal newConsideration = BondsCalculator.CalcBondsTotalConsideration(bookingRecord.Position, item.NewPrice.Value, product.CouponRate.Value, 
                //    item.RevaluationDate, product.MaturityDate, (int)product.CouponFrequency, 
                //    (int)product.CountBasis);
                // Calculate MTM Adjustment per FVPL requirement: Fair Value = Face Value × (Market Price / 100)
                // MTM Adjustment = New Fair Value - Previous Fair Value = Face Value × (New Price - Previous Price) / 100
                   // mtmAdjustmentAmount = BondsCalculator.MtmAdjtAmtLongBuy(newConsideration, bookingRecord.Consideration);
                decimal mtmAdjustmentAmount = 0;
                if (item.ProductType == ProductType.InterestBearing)
                {
                    var bookValue = bookingRecord.FaceValue + bookingRecord.Premium - bookingRecord.Discount;

                    // Calculate Fair Value = Face Value × (Market Price / 100)
                    var fairValue = bookingRecord.FaceValue * (item.NewPrice.Value / 100m);

                    // Calculate FV Difference = Fair Value - Book Value
                    mtmAdjustmentAmount = fairValue - bookValue;
                }
                else
                    mtmAdjustmentAmount = DiscountsCalculator.CalculateMtmAdjustmentAmt_EOD(
                        item.NewPrice.Value, bookingRecord.Price, bookingRecord.Position);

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
                    MtmAdjustmentAmount = mtmAdjustmentAmount,
                    GainOrLossAmount = mtmAdjustmentAmount,
                    ProductType = item.ProductType
                };
                mtmInstrumentRecords.Add(mtmInstrument);
            }
            return new AppResponse<List<MarkToMarketInstrument>>(mtmInstrumentRecords, "MTM records", null);
        }

        public async Task<AppResponse<bool>> ApproveRequest(Guid requestId, AppUser user, string token = null)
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
                    await ApproveMTMCreation(record, user, token);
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

        private async Task ApproveMTMCreation(MarkToMarketRequest request, AppUser user, string token = null)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var model = JsonSerializer.Deserialize<MarkToMarketSecuritiesModel>(request.MetaInfo, options);

            foreach (var item in model.markToMarketModel)
            {
                //var bookingRecord = (await _repoBooking.GetAllQueryable(x => x.SecurityName == item.InstrumentName)).FirstOrDefault();
                //var productRepo = await _repoProduct.GetByIdAsync(bookingRecord.ProductId);

                var productRepo = await ResolveProduct(item);
                if (productRepo is null)
                    continue;

                var bookingRecord = (await _repoBooking.GetAllQueryable(x => x.ProductId == productRepo.Id))
                    .OrderByDescending(x => Math.Abs(x.Position))
                    .FirstOrDefault();
               // decimal newConsideration = BondsCalculator.CalcBondsTotalConsideration(bookingRecord.Position, item.NewPrice.Value, productRepo.CouponRate.Value, item.RevaluationDate, productRepo.MaturityDate, (int)productRepo.CouponFrequency, (int)productRepo.CountBasis);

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
                product.PreviousPrice = bookingRecord?.Price;
                product.NewPrice = item.NewPrice;
                product.ClosingRate = bookingRecord?.DiscountRate;
                product.PreviousYield = bookingRecord?.Yield;
                product.NewYield = item.NewYield;
                product.PreviousRate = bookingRecord?.DiscountRate;
                product.NewRate = item.NewRate;
                // Calculate MTM Adjustment per FVPL requirement: Fair Value = Face Value × (Market Price / 100)
                // MTM Adjustment = New Fair Value - Previous Fair Value = Face Value × (New Price - Previous Price) / 100
                //product.MtmAdjustmentAmount = item.ProductType == ProductType.InterestBearing ? 
                //    BondsCalculator.MtmAdjtAmtLongBuy(newConsideration, bookingRecord.BookValue) : 
                //    DiscountsCalculator.CalculateMtmAdjustmentAmt_EOD(item.NewPrice.Value, bookingRecord.Price, bookingRecord.Position);
                if (item.ProductType == ProductType.InterestBearing && bookingRecord is not null)
                {
                    var bookValue = bookingRecord.FaceValue + bookingRecord.Premium - bookingRecord.Discount;

                    // Calculate Fair Value = Face Value × (Market Price / 100)
                    var fairValue = bookingRecord.FaceValue * (item.NewPrice.Value / 100m);

                    // Calculate FV Difference = Fair Value - Book Value
                    product.MtmAdjustmentAmount = fairValue - bookValue;
                }
                else
                {
                    product.MtmAdjustmentAmount = bookingRecord is null
                        ? 0m
                        : DiscountsCalculator.CalculateMtmAdjustmentAmt_EOD(item.NewPrice.Value, bookingRecord.Price, bookingRecord.Position);
                }
                product.GainOrLossAmount = item.MtmAdjustmentAmount;
                product.ProductType = item.ProductType;
                product.MarkToMarketRequestId = request.Id;

                await _repo.AddAsync(product);

                // Calculate the change in MTM adjustment
                if (bookingRecord is null)
                    continue;

                var mtmAdjustmentChange = product.MtmAdjustmentAmount - bookingRecord.Mtm_Adjustment_Amount;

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

                // Update MTM adjustment amount in booking
                bookingRecord.Mtm_Adjustment_Amount = product.MtmAdjustmentAmount;
                bookingRecord.Updated_At = DateTime.UtcNow;

                if (Math.Abs(mtmAdjustmentChange) >= 0.01m)
                {
                    await PostMtmJournalEntries(bookingRecord, productRepo, product, mtmAdjustmentChange, user, token);
                }
                
                await _repoBooking.UpdateAsync(bookingRecord);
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

        private async Task<(bool status, string message, MarkToMarketRequest data)> SaveRequest(MarkToMarketSecuritiesModel model, RequestType requestType, string actiontype, AppUser user, string token = null)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            MarkToMarketRequest request = await GetOrCreateBookingRequest(model);

            foreach (var item in model.markToMarketModel)
            {
                var product = await ResolveProduct(item);
                if (product is not null)
                {
                    item.InstrumentName = product.SecurityName;
                    item.InstrumentCode = product.SecurityCode;
                }

                var booking = product is null
                    ? null
                    : (await _repoBooking.GetAllQueryable(x => x.ProductId == product.Id))
                        .OrderByDescending(x => Math.Abs(x.Position))
                        .FirstOrDefault();

                item.PrevPrice = booking?.Price;
                item.PrevYield = booking?.Yield;
                item.ClosingRate = booking?.DiscountRate;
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
                await ApproveRequest(request.Id, user, token);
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

        private async Task<Product> ResolveProduct(MarkToMarketModel item)
        {
            if (!string.IsNullOrWhiteSpace(item.InstrumentCode))
            {
                var code = item.InstrumentCode.Trim();
                var byCode = await _repoProduct.GetBy(x => x.SecurityCode == code);
                if (byCode is not null)
                    return byCode;
            }

            if (!string.IsNullOrWhiteSpace(item.InstrumentName))
            {
                var name = item.InstrumentName.Trim();
                var byName = await _repoProduct.GetBy(x => x.SecurityName == name || x.InstrumentName == name);
                if (byName is not null)
                    return byName;
            }

            return null;
        }

        private static string Approvemsg(RequestStatus status)
        {
            if (status == RequestStatus.InIssue)
                return "Rejected";
            if (status == RequestStatus.Approved)
                return "Approved";

            return "";
        }

        private async Task PostMtmJournalEntries(SecurityBooking booking, Product product, MarkToMarketInstrument mtmInstrument, 
            decimal mtmAdjustmentChange, AppUser user, string token)
        {
            try
            {
                var sanitizedValue = product.InstrumentName.Replace(" ", "_");
                if (!Enum.TryParse<Security_Category>(sanitizedValue, out var securityCategory))
                {
                    return;
                }

                var portfolioCategories = await _repoPortfolioCategory.GetAsync(c =>
                    c.Category == booking.Portfolio_Type_Category &&
                    c.Sub_Category == securityCategory &&
                    !c.Deleted);

                var portfolioCategory = portfolioCategories.FirstOrDefault();
                if (portfolioCategory == null)
                {
                    return;
                }

                var journal = new JournalPostModel
                {
                    requestId = Guid.NewGuid().ToString(),
                    currencyCode = booking.Currency ?? "NGN",
                    reconciliationRemarks = $"MTM adjustment for {product.InstrumentName} - {booking.Portfolio_Type_Category}",
                    transactionCategory = TransactionCategory.SI,
                    transactionSubSource = TransactionSubSource.WithinBankTransfer,
                    valueDate = DateOnly.FromDateTime(DateTime.UtcNow),
                    ChannelId = "MTM_001"
                };

                // According to documentation:
                // If FV Difference > 0 (unrealised gain):
                //   Dr Investment Securities – FV Adjustment
                //   Cr Fair Value Gain (P&L)
                // If FV Difference < 0 (unrealised loss):
                //   Dr Fair Value Loss (P&L)
                //   Cr Investment Securities – FV Adjustment

                var absAmount = Math.Abs(mtmAdjustmentChange);

                if (mtmAdjustmentChange > 0)
                {
                    // Unrealised gain
                    journal.AddDebitEntry(new Debitentry
                    {
                        debitAccountNumber = portfolioCategory.Mtm_Adjustment_Account,
                        debitAmount = absAmount,
                        debitNarration = $"Fair Value Adjustment - Gain for {product.InstrumentName}"
                    });

                    journal.AddCreditEntry(new Creditentry
                    {
                        creditAccountNumber = portfolioCategory.PorLAccount,
                        creditAmount = absAmount,
                        creditNarration = $"Fair Value Gain (P&L) for {product.InstrumentName}"
                    });
                }
                else
                {
                    // Unrealised loss
                    journal.AddDebitEntry(new Debitentry
                    {
                        debitAccountNumber = portfolioCategory.PorLAccount,
                        debitAmount = absAmount,
                        debitNarration = $"Fair Value Loss (P&L) for {product.InstrumentName}"
                    });

                    journal.AddCreditEntry(new Creditentry
                    {
                        creditAccountNumber = portfolioCategory.Mtm_Adjustment_Account,
                        creditAmount = absAmount,
                        creditNarration = $"Fair Value Adjustment - Loss for {product.InstrumentName}"
                    });
                }

                // Set journal defaults
                journal.approvedBy = user.FullName;
                journal.postedBy = user.FullName;
                journal.InitiatedBy = user.FullName;
                journal.InitiatedByBranchCode = user.BranchCode ?? Guid.Empty.ToString();
                journal.PostedByBranchCode = journal.InitiatedByBranchCode;
                journal.ApprovedByBranchCode = journal.InitiatedByBranchCode;

                var result = await _journalPostService.PostJournal(journal, user, token);

                if (!result.IsSuccess)
                {
                    throw new ValidationException($"MTM journal posting failed - Instrument: {product.InstrumentName}: {result.ErrorMessage}");
                }
            }
            catch (Exception ex)
            {
                throw new ValidationException($"Error posting MTM journal entries - Instrument: {product.InstrumentName}: {ex.Message}");
            }
        }
    }
}
