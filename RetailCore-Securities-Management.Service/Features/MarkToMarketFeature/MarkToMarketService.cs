using DocumentFormat.OpenXml.InkML;
using Microsoft.EntityFrameworkCore;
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
        private readonly IGenericRepository<MarketDataSnapshot> _repoMarketDataSnapshot;
        private readonly IGenericRepository<PortfolioCategory> _repoPortfolioCategory;
        private readonly ISecurityActivityLogService _activitylogService;
        private readonly IBondCalculationService _calculator;
        private readonly IDiscountCalculatorService _discountCalc;
        private readonly IJournalPostService _journalPostService;
        private readonly ILogger<MarkToMarketService> _logger;
        public MarkToMarketService(IGenericRepository<SecurityBooking> repoBooking, IGenericRepository<MarkToMarketInstrument> repo, IGenericRepository<MarkToMarketRequest> repoRequest,
            IGenericRepository<Product> repoProduct, IGenericRepository<MarketDataSnapshot> repoMarketDataSnapshot, IGenericRepository<PortfolioCategory> repoPortfolioCategory, ISecurityActivityLogService activitylogService,
            IBondCalculationService calculator, IDiscountCalculatorService discountCalc, IJournalPostService journalPostService, ILogger<MarkToMarketService> logger)
        {
            _repoBooking = repoBooking;
            _repo = repo;
            _repoRequest = repoRequest;
            _repoProduct = repoProduct;
            _repoMarketDataSnapshot = repoMarketDataSnapshot;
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

            var result = await SaveRequest(model, RequestType.Create, "MTM_Adjustment", user);

            return new AppResponse<Guid>(result.data.Id, result.message, null);
        }

        public async Task<AppResponse<List<MarkToMarketInstrument>>> SimulateMtmSecurities(List<MarkToMarketModel> model)
        {
            //ThrowIfMtmPricesAbsurd(model);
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

        public async Task<AppResponse<Guid>> WithdrawRequest(Guid requestId, AppUser user)
        {
            var record = await _repoRequest.GetByIdAsync(requestId);
            if (record is null)
                throw new ValidationException("Request not found");

            if (record.RequestStatus != RequestStatus.InReview && record.RequestStatus != RequestStatus.InIssue)
                throw new ValidationException("Request must be in InReview or Rejected status to withdraw");

            record.Updated_At = DateTime.UtcNow;
            record.RequestStatus = RequestStatus.Draft;

            await _repoRequest.UpdateAsync(record);

            var description = $"MTM {record.RequestType.ToString()} request withdrawn (moved to draft) by {user.FullName}";
            await _activitylogService.AddLog(new()
            {
                Description = description,
                SecurityBookingId = null,
                SecurityBookingRequestId = record.Id,
                MakerId = user.UserId,
                MakerName = user.FullName
            });

            return new AppResponse<Guid>(record.Id, "Request withdrawn and saved as draft", null);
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

                if (productRepo.State != ProductState.Active)
                    throw new ValidationException($"MTM update is not allowed for inactive instrument ({productRepo.SecurityCode}).");

                var bookingRecord = (await _repoBooking.GetAllQueryable(x => x.ProductId == productRepo.Id))
                    .OrderByDescending(x => Math.Abs(x.Position))
                    .FirstOrDefault();
                // decimal newConsideration = BondsCalculator.CalcBondsTotalConsideration(bookingRecord.Position, item.NewPrice.Value, productRepo.CouponRate.Value, item.RevaluationDate, productRepo.MaturityDate, (int)productRepo.CouponFrequency, (int)productRepo.CountBasis);

                var nameCandidates = new[]
                    {
                        item.InstrumentName,
                        productRepo?.SecurityName,
                        productRepo?.InstrumentName
                    }
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Select(n => n.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                var existingMtm = (await _repo.GetAsync(x =>
                        !x.Deleted &&
                        nameCandidates.Contains(x.InstrumentName) &&
                        x.RevaluationDate == item.RevaluationDate))
                    .OrderByDescending(x => x.Updated_At)
                    .ThenByDescending(x => x.Id)
                    .FirstOrDefault();

                var isUpdate = existingMtm is not null;
                MarkToMarketInstrument markToMarketInstrument;

                if (isUpdate)
                {
                    markToMarketInstrument = existingMtm;
                }
                else
                {
                    markToMarketInstrument = MarkToMarketMapper.MapToBooking(new MarkToMarketInstrument(), item, bookingRecord);
                    markToMarketInstrument.Created_By = request.Created_By;
                    markToMarketInstrument.Created_By_Id = request.Created_By_Id;
                    markToMarketInstrument.Created_By_Branch = request.Created_By_Branch;
                    markToMarketInstrument.Created_By_BranchName = request.Created_By_BranchName;
                }

                var description = $"Mtm instrument {(isUpdate ? "updated" : "added")} and approved for {item.InstrumentName} by {user.FullName}";

                markToMarketInstrument.MarkToMarketRequestId = request.Id;
                markToMarketInstrument.ApprovedOn = DateTime.UtcNow;
                markToMarketInstrument.Approved_By = user.FullName;
                markToMarketInstrument.Approved_By_Id = user.UserId;
                markToMarketInstrument.Approved_By_Branch_Id = user.BranchCode;

                markToMarketInstrument.InstrumentName = item.InstrumentName;
                markToMarketInstrument.RevaluationDate = item.RevaluationDate;
                markToMarketInstrument.PreviousPrice = bookingRecord?.Price;
                markToMarketInstrument.NewPrice = item.NewPrice;
                markToMarketInstrument.ClosingRate = bookingRecord?.DiscountRate;
                markToMarketInstrument.PreviousYield = bookingRecord?.Yield;
                markToMarketInstrument.NewYield = item.NewYield;
                markToMarketInstrument.PreviousRate = bookingRecord?.DiscountRate;
                markToMarketInstrument.NewRate = item.NewRate;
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
                    markToMarketInstrument.MtmAdjustmentAmount = fairValue - bookValue;
                }
                else
                {
                    markToMarketInstrument.MtmAdjustmentAmount = bookingRecord is null
                        ? 0m
                        : DiscountsCalculator.CalculateMtmAdjustmentAmt_EOD(item.NewPrice.Value, bookingRecord.Price, bookingRecord.Position);
                }
                markToMarketInstrument.GainOrLossAmount = item.MtmAdjustmentAmount;
                markToMarketInstrument.ProductType = item.ProductType;
                markToMarketInstrument.IsActive = item.IsActive;
                markToMarketInstrument.MarkToMarketRequestId = request.Id;

                if (isUpdate)
                {
                    markToMarketInstrument.Updated_At = DateTime.UtcNow;
                    await _repo.UpdateAsync(markToMarketInstrument);
                }
                else
                {
                    await _repo.AddAsync(markToMarketInstrument);
                }

                // Persist approved market data into instrument price table and flag as queued for valuation.
                if (item.IsActive)
                {
                    var existingSnapshot = await _repoMarketDataSnapshot.GetBy(s => s.InstrumentId == markToMarketInstrument.Id);
                    if (existingSnapshot is null)
                    {
                        await _repoMarketDataSnapshot.AddAsync(new MarketDataSnapshot
                        {
                            InstrumentId = markToMarketInstrument.Id,
                            InstrumentName = markToMarketInstrument.InstrumentName,
                            EffectiveDate = markToMarketInstrument.RevaluationDate,
                            BatchId = request.BatchId,
                            LatestPrice = markToMarketInstrument.NewPrice,
                            Yield = markToMarketInstrument.NewYield,
                            ReadyForEodProcessing = true,
                            Status = MarketDataSnapshot.PendingEodStatus,
                            IsValidated = false,
                            CreatedAt = DateTime.UtcNow
                        });
                    }
                    else
                    {
                        existingSnapshot.InstrumentName = markToMarketInstrument.InstrumentName;
                        existingSnapshot.EffectiveDate = markToMarketInstrument.RevaluationDate;
                        existingSnapshot.BatchId = request.Id;
                        existingSnapshot.LatestPrice = markToMarketInstrument.NewPrice;
                        existingSnapshot.Yield = markToMarketInstrument.NewYield;
                        existingSnapshot.ReadyForEodProcessing = true;
                        existingSnapshot.Status = MarketDataSnapshot.PendingEodStatus;
                        existingSnapshot.IsValidated = false;
                        existingSnapshot.CreatedAt = DateTime.UtcNow;
                        await _repoMarketDataSnapshot.UpdateAsync(existingSnapshot);
                    }
                }

                // Calculate the change in MTM adjustment
                if (bookingRecord is null)
                    continue;

                // var mtmAdjustmentChange = product.MtmAdjustmentAmount - bookingRecord.Mtm_Adjustment_Amount;

                // if (product.ProductType == ProductType.InterestBearing)
                // {
                //     var calc = _calculator.AllBondCalc(new()
                //     {
                //         CleanPrice = product.NewPrice,
                //         FaceValue = bookingRecord.Position,
                //         CouponRate = productRepo.CouponRate,
                //         Interval = productRepo.CouponFrequency,
                //         ValueDate = product.RevaluationDate,
                //         MaturityDate = productRepo.MaturityDate,
                //
                //     }).Data;
                //
                //     bookingRecord.Price = product.NewPrice.Value;
                //     bookingRecord.ValueDate = product.RevaluationDate;
                //     bookingRecord.AccruedInterest = calc.AccruedInterest;
                //     bookingRecord.DirtyPrice = calc.DirtyPrice;
                //     bookingRecord.Yield = calc.YieldRate;
                //     bookingRecord.Consideration = calc.BondConsideration;
                // }
                // else
                // {
                //     var calc = _discountCalc.AllTreasuryBillCalculation(new()
                //     {
                //         FaceValue = bookingRecord.Position,
                //         DiscountInstrumentType = DiscountInstrubmentType.NIGPN,
                //         Basis = productRepo.CountBasis,
                //         DiscountRate = product.NewRate.Value,
                //         ValueDate = product.RevaluationDate,
                //         MaturityDate = productRepo.MaturityDate,
                //
                //     }).Data;
                //
                //     bookingRecord.DiscountRate = item.NewRate;
                //     bookingRecord.Yield = item.NewYield.Value;
                //     bookingRecord.ValueDate = product.RevaluationDate;
                //     bookingRecord.AccruedInterest = calc.AccruedInterest;
                //     bookingRecord.DirtyPrice = calc.DirtyPrice;
                //     bookingRecord.Consideration = calc.TotalConsideration;
                // }

                // Update MTM adjustment amount in booking
                bookingRecord.Mtm_Adjustment_Amount = markToMarketInstrument.MtmAdjustmentAmount;
                bookingRecord.Updated_At = DateTime.UtcNow;

                // if (Math.Abs(mtmAdjustmentChange) >= 0.01m)
                // {
                //     await PostMtmJournalEntries(bookingRecord, productRepo, product, mtmAdjustmentChange, user, token);
                // }

                await _repoBooking.UpdateAsync(bookingRecord);
            }

            request.RequestStatus = RequestStatus.Approved;
            request.RecentlyUpdated = true;
            request.RecentlyUpdatedMeta = "Queued";
            request.LastComment = "Approved and queued for valuation";

            await _repoRequest.UpdateAsync(request);
        }

        private async Task<(bool status, string message, MarkToMarketRequest data)> SaveDraftRequest(Guid? mtmInstrumentId, MarkToMarketSecuritiesModel model, RequestType requestType, string actiontype, AppUser user)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

            MarkToMarketRequest request = await GetOrCreateBookingRequest(model);
            //ThrowIfMtmPricesAbsurd(model.markToMarketModel);
            await EnsureActiveInstrumentsForMtmAsync(model.markToMarketModel);
            MarkToMarketMapper.RequestMapping(model, requestType, actiontype, user, options, request);

            if (request.Id == Guid.Empty)
                await _repoRequest.AddAsync(request);
            else
                await _repoRequest.UpdateAsync(request);

            return (true, "Request saved as draft", request);
        }

        private async Task<MarkToMarketRequest> GetOrCreateBookingRequest(MarkToMarketSecuritiesModel model)
        {
            if (model.MarkToMarketRequestId is Guid requestId)
            {
                var request = await _repoRequest.GetByIdAsync(requestId);
                if (request is null)
                    throw new ValidationException("Request not found");
                if (request.RequestStatus == RequestStatus.Approved)
                    throw new ValidationException("Approved MTM batch is locked and cannot be modified");
                return request;
            }

            var existingDraft = model.BatchId is Guid batchId
                ? (await _repoRequest.GetAllQueryable(x =>
                        x.BatchId == batchId && x.RequestStatus == RequestStatus.Draft))
                    .OrderByDescending(x => x.Updated_At)
                    .FirstOrDefault()
                : null;

            return existingDraft ?? new MarkToMarketRequest();
        }

        private async Task<(bool status, string message, MarkToMarketRequest data)> SaveRequest(MarkToMarketSecuritiesModel model, RequestType requestType, string actiontype, AppUser user, string token = null)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            MarkToMarketRequest request = await GetOrCreateBookingRequest(model);
            // model.markToMarketModel = await FilterExistingMtmInstruments(model.markToMarketModel);
            //
            // if (!model.markToMarketModel.Any())
            //     throw new ValidationException("All provided instruments already exist in MTM records");

            //ThrowIfMtmPricesAbsurd(model.markToMarketModel);
            await EnsureActiveInstrumentsForMtmAsync(model.markToMarketModel);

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

                item.PreviousPrice = booking?.Price;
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
                await _activitylogService.AddLog(new()
                {
                    Description = description,
                    SecurityBookingId = null,
                    SecurityBookingRequestId = request.Id,
                    MakerId = user.UserId,
                    MakerName = user.FullName
                });
            }

            return (true, "Request saved", request);
        }

        private async Task<List<MarkToMarketModel>> FilterExistingMtmInstruments(List<MarkToMarketModel> requestItems)
        {
            if (requestItems is null || !requestItems.Any())
                return requestItems ?? new List<MarkToMarketModel>();

            var existingMtmRecords = await _repo.GetAllQueryable(x =>
                !x.Deleted &&
                !string.IsNullOrWhiteSpace(x.InstrumentName));

            var existingCodes = new HashSet<string>();
            var existingNames = existingMtmRecords
                .Select(x => x.InstrumentName)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct()
                .ToList();

            foreach (var existingName in existingNames)
            {
                var product = await _repoProduct.GetBy(x => x.SecurityName == existingName || x.InstrumentName == existingName);
                var existingCode = NormalizeInstrumentCode(product?.SecurityCode);
                if (!string.IsNullOrWhiteSpace(existingCode))
                    existingCodes.Add(existingCode);
            }

            var includedRequestCodes = new HashSet<string>();
            var filteredItems = new List<MarkToMarketModel>();

            foreach (var item in requestItems)
            {
                var instrumentCode = NormalizeInstrumentCode(item.InstrumentCode);

                if (string.IsNullOrWhiteSpace(instrumentCode))
                    continue;

                if (includedRequestCodes.Contains(instrumentCode))
                    continue;

                if (existingCodes.Contains(instrumentCode))
                    continue;

                includedRequestCodes.Add(instrumentCode);
                filteredItems.Add(item);
            }

            return filteredItems;
        }

        //private static void ThrowIfMtmPricesAbsurd(IEnumerable<MarkToMarketModel> items)
        //{
        //    if (items is null)
        //        return;

        //    const decimal maxPrice = 100_000_000_000m;
        //    const decimal maxYieldRate = 100_000_000_000m;

        //    foreach (var item in items)
        //    {
        //        var label = item.InstrumentName ?? item.InstrumentCode ?? "instrument";

        //        if (item.ProductType == ProductType.InterestBearing)
        //        {
        //            if (item.NewPrice.HasValue && Math.Abs(item.NewPrice.Value) > maxPrice)
        //                throw new ValidationException($"Market price for '{label}' exceeds the maximum allowed ({maxPrice:N0}).");
        //        }
        //        else if (item.ProductType == ProductType.NonInterestBearing)
        //        {
        //            if (item.NewPrice.HasValue && Math.Abs(item.NewPrice.Value) > maxPrice)
        //                throw new ValidationException($"Market price for '{label}' exceeds the maximum allowed ({maxPrice:N0}).");
        //            if (item.NewYield.HasValue && Math.Abs(item.NewYield.Value) > maxYieldRate)
        //                throw new ValidationException($"New yield for '{label}' exceeds the maximum allowed ({maxYieldRate:N0}).");
        //            if (item.NewRate.HasValue && Math.Abs(item.NewRate.Value) > maxYieldRate)
        //                throw new ValidationException($"New rate for '{label}' exceeds the maximum allowed ({maxYieldRate:N0}).");
        //        }
        //    }
        //}

        private async Task EnsureActiveInstrumentsForMtmAsync(List<MarkToMarketModel> items)
        {
            if (items is null || !items.Any())
                return;

            foreach (var item in items)
            {
                var product = await ResolveProduct(item);
                if (product is not null && product.State != ProductState.Active)
                    throw new ValidationException($"MTM update is not allowed for inactive instrument ({product.SecurityCode}).");
            }
        }

        private static string NormalizeInstrumentCode(string instrumentCode)
        {
            return (instrumentCode ?? string.Empty).Trim().ToUpperInvariant();
        }

        private async Task<IQueryable<MarkToMarketInstrument>> ApplyListFiltersAsync(
            MarkToMarketFilter filter, AppUser user, IQueryable<MarkToMarketInstrument> records)
        {
            records = GenericFilters<MarkToMarketInstrument>.ApplyOwnerFilter(filter.Filter_by, user, records);

            if (!string.IsNullOrWhiteSpace(filter.Instrument))
            {
                var instrumentTerm = filter.Instrument.Trim().ToLower();
                var filteredProducts = await _repoProduct.GetAsync(p =>
                    p.ProductType == filter.ProductType &&
                    (
                        p.SecurityCode.ToLower().Contains(instrumentTerm) ||
                        p.SecurityName.ToLower().Contains(instrumentTerm) ||
                        p.InstrumentName.ToLower().Contains(instrumentTerm)
                    ));

                var matchingInstrumentNames = filteredProducts
                    .Select(p => p.SecurityName)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .ToList();

                records = matchingInstrumentNames.Count == 0
                    ? records.Where(c => false)
                    : records.Where(c => matchingInstrumentNames.Contains(c.InstrumentName));
            }

            if (filter.SubPortfolioId.HasValue)
            {
                var bookings = await _repoBooking.GetAsync(b =>
                    b.SubPortfolioId == filter.SubPortfolioId &&
                    b.ProductType == filter.ProductType);

                var productIdsInSubPortfolio = bookings
                    .Select(b => b.ProductId)
                    .Distinct()
                    .ToList();

                if (productIdsInSubPortfolio.Count == 0)
                {
                    records = records.Where(c => false);
                }
                else
                {
                    var products = await _repoProduct.GetAsync(p => productIdsInSubPortfolio.Contains(p.Id));
                    var matchingInstrumentNames = products
                        .Select(p => p.SecurityName)
                        .Where(n => !string.IsNullOrWhiteSpace(n))
                        .Distinct()
                        .ToList();

                    records = records.Where(c => matchingInstrumentNames.Contains(c.InstrumentName));
                }
            }

            if (filter.Start_Date is not null)
                records = records.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

            if (filter.End_Date is not null)
                records = records.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());

            return records;
        }

        private async Task<List<MarkToMarketInstrument>> GetUnvaluedMtmPlaceholdersAsync(
            MarkToMarketFilter filter, AppUser user, ICollection<string> instrumentNamesWithMtm,
            ICollection<string> searchMatchedInstrumentNames)
        {
            var productsOfType = await _repoProduct.GetAsync(p => p.ProductType == filter.ProductType);

            if (searchMatchedInstrumentNames is not null)
                productsOfType = productsOfType.Where(p => searchMatchedInstrumentNames.Contains(p.SecurityName)).ToList();

            if (!string.IsNullOrWhiteSpace(filter.Instrument))
            {
                var term = filter.Instrument.Trim().ToLower();
                productsOfType = productsOfType.Where(p =>
                    p.SecurityCode.ToLower().Contains(term) ||
                    p.SecurityName.ToLower().Contains(term) ||
                    p.InstrumentName.ToLower().Contains(term)).ToList();
            }

            var productsWithoutMtm = productsOfType
                .Where(p => p.State == ProductState.Active)
                .Where(p => !string.IsNullOrWhiteSpace(p.SecurityName) && !instrumentNamesWithMtm.Contains(p.SecurityName))
                .ToList();

            if (filter.SubPortfolioId.HasValue)
            {
                var subPortfolioProductIds = (await _repoBooking.GetAsync(b =>
                        b.SubPortfolioId == filter.SubPortfolioId && b.ProductType == filter.ProductType))
                    .Select(b => b.ProductId)
                    .ToHashSet();

                productsWithoutMtm = productsWithoutMtm.Where(p => subPortfolioProductIds.Contains(p.Id)).ToList();
            }

            if (productsWithoutMtm.Count == 0)
                return new List<MarkToMarketInstrument>();

            var candidateProductIds = productsWithoutMtm.Select(p => p.Id).ToList();
            var candidateBookings = await _repoBooking.GetAsync(b =>
                candidateProductIds.Contains(b.ProductId) &&
                (b.BookingTransactionType == BookingTransactionType.Buy ||
                 b.BookingTransactionType == BookingTransactionType.Sell) &&
                (b.Portfolio_Type_Category == Portfolio_Type_Category.FVPL ||
                 b.Portfolio_Type_Category == Portfolio_Type_Category.FVOCI));

            var latestBookingByProductId = candidateBookings
                .GroupBy(b => b.ProductId)
                .Select(g => g.OrderByDescending(x => x.Updated_At).First())
                .ToDictionary(b => b.ProductId, b => b);

            var syntheticInstruments = productsWithoutMtm
                .Where(p => latestBookingByProductId.ContainsKey(p.Id))
                .Select(p =>
                {
                    var booking = latestBookingByProductId[p.Id];
                    return new MarkToMarketInstrument
                    {
                        Id = Guid.NewGuid(),
                        InstrumentName = p.SecurityName,
                        InstrumentCode = p.SecurityCode,
                        ProductType = filter.ProductType,
                        RevaluationDate = booking.ValueDate,
                        PreviousPrice = booking.Price,
                        NewPrice = booking.Price,
                        CurrentPrice = booking.Price,
                        MtmAdjustmentAmount = booking.Mtm_Adjustment_Amount,
                        GainOrLossAmount = booking.Mtm_Adjustment_Amount,
                        Updated_At = booking.Updated_At,
                        Created_By_Id = booking.Created_By_Id,
                        Created_By_Branch = booking.Created_By_Branch,
                        Approved_By_Id = booking.Approved_By_Id,
                        Approved_By_Branch_Id = booking.Approved_By_Branch_Id,
                    };
                })
                .AsQueryable();

            syntheticInstruments = GenericFilters<MarkToMarketInstrument>
                .ApplyOwnerFilter(filter.Filter_by, user, syntheticInstruments);

            if (filter.Start_Date is not null)
                syntheticInstruments = syntheticInstruments.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

            if (filter.End_Date is not null)
                syntheticInstruments = syntheticInstruments.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());

            return syntheticInstruments.ToList();
        }

        private async Task<List<MarkToMarketInstrument>> GetMtmRecordsIncludingUnvaluedAsync(MarkToMarketFilter filter, AppUser user)
        {
            List<string> searchMatchedInstrumentNames = null;

            if (!string.IsNullOrEmpty(filter.Search))
            {
                var searchTerm = filter.Search.Trim().ToLower();
                var matchingProducts = await _repoProduct.GetAsync(p =>
                    p.ProductType == filter.ProductType &&
                    (
                        (!string.IsNullOrWhiteSpace(p.SecurityCode) && p.SecurityCode.ToLower().Contains(searchTerm)) ||
                        (!string.IsNullOrWhiteSpace(p.InstrumentName) && p.InstrumentName.ToLower().Contains(searchTerm)) ||
                        (!string.IsNullOrWhiteSpace(p.SecurityName) && p.SecurityName.ToLower().Contains(searchTerm))
                    ));

                searchMatchedInstrumentNames = matchingProducts
                    .Select(p => p.SecurityName)
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Distinct()
                    .ToList();

                if (searchMatchedInstrumentNames.Count == 0)
                    return new List<MarkToMarketInstrument>();
            }

            var records = await _repo.GetAllQueryable(x => x.ProductType == filter.ProductType, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            if (searchMatchedInstrumentNames is not null)
                records = records.Where(c => searchMatchedInstrumentNames.Contains(c.InstrumentName));

            records = await ApplyListFiltersAsync(filter, user, records);

            var filteredResult = await records.ToListAsync();

            var allMtmInstrumentNames = await (await _repo.GetAllQueryable(
                    x => x.ProductType == filter.ProductType, null, null))
                .Select(x => x.InstrumentName)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct()
                .ToListAsync();

            var instrumentNamesWithMtm = allMtmInstrumentNames.ToHashSet(StringComparer.OrdinalIgnoreCase);

            var placeholders = await GetUnvaluedMtmPlaceholdersAsync(filter, user, instrumentNamesWithMtm, searchMatchedInstrumentNames);
            filteredResult.AddRange(placeholders);

            var instrumentNames = filteredResult
                .Select(x => x.InstrumentName)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct()
                .ToList();

            var productsBySecurityName = (await _repoProduct.GetAsync(p => instrumentNames.Contains(p.SecurityName)))
                .GroupBy(p => p.SecurityName)
                .ToDictionary(g => g.Key, g => g.First());

            var productIds = productsBySecurityName.Values.Select(p => p.Id).Distinct().ToList();
            var latestBookingsByProductId = (await _repoBooking.GetAsync(b => productIds.Contains(b.ProductId)))
                .GroupBy(b => b.ProductId)
                .ToDictionary(
                    g => g.Key,
                    g => g.OrderByDescending(x => x.Updated_At).First());

            foreach (var item in filteredResult)
            {
                if (!productsBySecurityName.TryGetValue(item.InstrumentName, out var product))
                    continue;

                item.InstrumentCode = product.SecurityCode;
                item.Status = product.State.ToString();
                item.CurrentPrice = item.NewPrice ?? item.PreviousPrice;

                if (item.MarkToMarketRequestId != Guid.Empty)
                    item.LastMtmDate = item.Updated_At;

                if (latestBookingsByProductId.TryGetValue(product.Id, out var booking))
                {
                    item.Category = booking.Portfolio_Type_Category.ToString();
                }
            }

            var dedupedResult = filteredResult
                .GroupBy(x => !string.IsNullOrWhiteSpace(x.InstrumentCode) ? x.InstrumentCode : x.InstrumentName)
                .Select(g => g
                    .OrderByDescending(x => x.RevaluationDate)
                    .ThenByDescending(x => x.Updated_At)
                    .ThenByDescending(x => x.Id)
                    .First())
                .ToList();

            return dedupedResult
                .OrderByDescending(x => x.Updated_At)
                .ToList();
        }

        public async Task<PagedResponse<IReadOnlyList<MarkToMarketInstrument>>> GetMtmSecurities(MarkToMarketFilter filter, AppUser user)
        {
            var combined = await GetMtmRecordsIncludingUnvaluedAsync(filter, user);

            var count = combined.Count;

            var page = filter.Page < 1 ? 1 : filter.Page;
            var pageSize = filter.Page_Size < 1 ? 1 : filter.Page_Size;

            var pagedResult = combined
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToList();

            return new PagedResponse<IReadOnlyList<MarkToMarketInstrument>>("Success", pagedResult, count, filter.Page, filter.Page_Size);
        }

        public async Task<AppResponse<object>> GetStats(MarkToMarketFilter filter, AppUser user)
        {
            var combined = await GetMtmRecordsIncludingUnvaluedAsync(filter, user);

            var anaytics = new Dictionary<string, int>();
            anaytics.Add("All", combined.Count);

            return new AppResponse<object>(anaytics, "Stats");
        }

        private IQueryable<MarkToMarketRequest> ApplyMtmRequestFilters(MarkToMarketFilter filter, AppUser user, IQueryable<MarkToMarketRequest> records)
        {
            records = GenericFilters<MarkToMarketRequest>.ApplyOwnerFilter(filter.Filter_by, user, records);

            if (filter.BatchId is not null)
                records = records.Where(c => c.BatchId == filter.BatchId);

            if (filter.Start_Date is not null)
                records = records.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

            if (filter.End_Date is not null)
                records = records.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());

            return records;
        }

        public async Task<PagedResponse<IReadOnlyList<MarkToMarketRequest>>> GetMtmRequests(MarkToMarketFilter filter, AppUser user)
        {
            var records = await _repoRequest.GetAllQueryable(x => x.ProductType == filter.ProductType, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            records = ApplyMtmRequestFilters(filter, user, records);

            if (filter.Status_In is not null && filter.Status_In.Length > 0)
                records = records.Where(c => filter.Status_In.Contains(c.RequestStatus));

            var count = records.Count();

            var pagedResult = records.Paginate(filter.Page, filter.Page_Size);

            return new PagedResponse<IReadOnlyList<MarkToMarketRequest>>("Success", pagedResult.ToList(), count, filter.Page, filter.Page_Size);
        }

        public async Task<AppResponse<MarkToMarketRequest>> GetMtmRequest(Guid requestId)
        {
            var record = await _repoRequest.GetByIdAsync(requestId);
            return new AppResponse<MarkToMarketRequest>(record, $"Booking {record.RequestType.ToString()} approved", null);
        }

        // Status is deliberately not part of ApplyMtmRequestFilters — RequestStats reports a
        // per-status breakdown, so narrowing by status before computing it would collapse the
        // other statuses' counts to zero.
        public async Task<AppResponse<object>> RequestStats(MarkToMarketFilter filter, AppUser user)
        {
            var records = await _repoRequest.GetAllQueryable(x => x.ProductType == filter.ProductType, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            records = ApplyMtmRequestFilters(filter, user, records);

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
                    transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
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
