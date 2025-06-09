using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.AccountEntryFeature;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Validators;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;


namespace RetailCore_Securities_Management.Service.Features.BookingFeature
{
    public partial class SecurityBookingService : ISecurityBookingService
    {
        private readonly IGenericRepository<SecurityBooking> _repo;
        private readonly IGenericRepository<SecurityBookingRequest> _repoRequest;
        private readonly ISecurityActivityLogService _activitylogService;
        private readonly IAccountEntry _accountingEntry;
        private readonly IBondCalculationService _calculator;
        private readonly IGenericRepository<Product> _repoProduct;
        private readonly ISecurityBookingRequestService _bookingRequestService;
        private readonly IGenericRepository<SecurityTransaction> _repoSecurityTransaction;

        private readonly IGenericRepository<CouponSchedule> _repoCouponSchedule;
        public SecurityBookingService(IGenericRepository<SecurityBooking> repo, IGenericRepository<SecurityBookingRequest> repoRequest, ISecurityActivityLogService activitylogService, IAccountEntry accountingEntry, IBondCalculationService calculator, IGenericRepository<Product> repoProduct, ISecurityBookingRequestService bookingRequestService, IGenericRepository<SecurityTransaction> repoSecurityTransaction, IGenericRepository<CouponSchedule> repoCouponSchedule)
        {
            _repo = repo;
            _repoRequest = repoRequest;
            _activitylogService = activitylogService;
            _accountingEntry = accountingEntry;
            _calculator = calculator;
            _repoProduct = repoProduct;
            _bookingRequestService = bookingRequestService;
            _repoSecurityTransaction = repoSecurityTransaction;
            _repoCouponSchedule = repoCouponSchedule;
        }

        public async Task<AppResponse<Guid>> Add(NewBookingModel model, AppUser user, string token)
        {
            if (model.IsDraft)
            {
                var draftresult = await SaveDraftRequest(null, model, RequestType.Create, "Purchase", user);

                return new AppResponse<Guid>(draftresult.data.Id, draftresult.message, null);
            }
            var result = await SaveRequest(model, RequestType.Create, "Purchase", user,token);

            return new AppResponse<Guid>(result.data.Id, result.message, null);
        }

        public async Task<AppResponse<Guid>> EditRequest(NewBookingModel model, AppUser user, string token)
        {
            if (model.IsDraft)
            {
                var draftresult = await SaveDraftRequest(null, model, RequestType.Modify, "Purchase", user);

                return new AppResponse<Guid>(draftresult.data.Id, draftresult.message, null);
            }
            var result = await SaveRequest(model, RequestType.Create, "Purchase", user, token);

            return new AppResponse<Guid>(result.data.Id, result.message, null);
        }

        public async Task<AppResponse<Guid>> Edit(Guid bookingId, NewBookingModel model, AppUser user)
        {
            var booking = await _repo.GetByIdAsync(bookingId);
            if (booking is null)
                throw new ValidationException("Booking not found");

            if (model.IsDraft)
            {
                var draftresult = await SaveDraftRequest(bookingId, model, RequestType.Modify, "Modification", user);

                return new AppResponse<Guid>(draftresult.data.Id, draftresult.message, null);
            }
            var result = await SaveEditRequest(booking, model, RequestType.Modify, "Modification", user);

            return new AppResponse<Guid>(result.data.Id, result.message, null);
        }

        private async Task<(bool status, string message, SecurityBookingRequest data)> SaveDraftRequest(Guid? bookingId, NewBookingModel model, RequestType requestType, string actiontype, AppUser user)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

            SecurityBookingRequest request = await GetOrCreateBookingRequest(model);
            request.SecurityBookingId = bookingId;
            BookingMapper.RequestMapping(model, requestType, actiontype, user, options, request);

            if (model.ProductId is not null && model.BookingTransactionType is not (BookingTransactionType.SoloTrade or BookingTransactionType.Settlement))
            {
                var product = await _repoProduct.GetByIdAsync(model.ProductId.Value);

                if (product != null)
                {

                    var calc = _calculator.AllBondCalc(new()
                    {
                        CleanPrice = model.Price,
                        FaceValue = model.FaceValue.Value,
                        CouponRate = product.CouponRate,
                        Interval = product.CouponFrequency,

                        ValueDate = model.ValueDate,
                        MaturityDate = product.MaturityDate,

                    }).Data;

                    model.AccruedInterest = calc.AccruedInterest;
                    model.DirtyPrice = calc.DirtyPrice;
                    model.Yield = calc.YieldRate;
                    model.Consideration = calc.BondConsideration;

                }
            }

            if (model.RequestId is null)
                await _repoRequest.AddAsync(request);
            else
                await _repoRequest.UpdateAsync(request);

            return (true, "Request saved as draft", request);
        }

        private async Task<SecurityBookingRequest> GetOrCreateBookingRequest(NewBookingModel model)
        {
            SecurityBookingRequest request = null;
            if (model.RequestId is null)
            {
                request = new SecurityBookingRequest();
            }
            else
            {
                request = await _repoRequest.GetByIdAsync(model.RequestId.Value);
                if (request is null)
                    throw new ValidationException("Request not found");
            }

            return request;
        }


        private async Task<(bool status, string message, SecurityBookingRequest data)> SaveRequest(NewBookingModel model, RequestType requestType, string actiontype, AppUser user, string token)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            SecurityBookingRequest request = await GetOrCreateBookingRequest(model);


            if (model.BookingTransactionType == BookingTransactionType.SoloTrade || model.BookingTransactionType == BookingTransactionType.ThirdParty)
            {
                if (model.ProductId == null)
                    throw new ValidationException("Product is required for solo/third party trade");
                var product = await _repoProduct.GetByIdAsync(model.ProductId.Value);
                if (product == null)
                    throw new ValidationException("Product not found");

                var isIB = product.ProductType == ProductType.InterestBearing;
                var isDI = product.ProductType == ProductType.NonInterestBearing;

                if (isIB && model.Yield == null)
                    throw new ValidationException("Yield is required for Interest-Bearing instrument");
                if (isDI && model.DiscountRate == null)
                    throw new ValidationException("Discount Rate is required for Discounted instrument");
                if (model.FaceValue == null)
                    throw new ValidationException("Face Value is required");
                if (model.Consideration == null)
                    throw new ValidationException("Consideration is required (should be calculated by frontend)");
                if (model.Commission == null)
                    throw new ValidationException("Commission is required (should be calculated by frontend)");
                if (model.FMDQCharge == null)
                    throw new ValidationException("SEC & FMDQ Charge is required (should be calculated by frontend)");
            }


            BookingMapper.RequestMapping(model, requestType, actiontype, user, options, request);
            request.RequestStatus = RequestStatus.InReview;
            var description = "";

            SecurityBooking booking = new();
            booking.MapToBooking(model);

            if (request.Id == Guid.Empty)
                await _repoRequest.AddAsync(request);
            else
                await _repoRequest.UpdateAsync(request);

            description = $"Booking {actiontype} submitted for {model.BookingType.ToString()} by {user.FullName}";

            if (user.Is_Super.ToLower() == "true")
            {
                await _bookingRequestService.ApproveRequest(request.Id, user,token);
            }
            else
            {
                request.MetaInfo = JsonSerializer.Serialize<NewBookingModel>(model, options);
                request.RequestStatus = RequestStatus.InReview;
                description = $"Booking creation request submitted for {booking.BookingType.ToString()} by {user.FullName}";
                await _activitylogService.AddLog(new() { Description = description, SecurityBookingId = null, SecurityBookingRequestId = request.Id });
            }

            return (true, "Request saved", request);
        }

        private async Task<List<AppResponse<Guid>>> BulkAdd(
            List<NewBookingModel> models,
            AppUser user,
            string token,
            Func<NewBookingModel, AppUser, string, Task<AppResponse<Guid>>> singleAddMethod)
        {
            var responses = new List<AppResponse<Guid>>();
            foreach (var model in models)
            {
                try
                {
                    var result = await singleAddMethod(model, user, token);
                    responses.Add(result);
                }
                catch (Exception ex)
                {
                    responses.Add(new AppResponse<Guid>(Guid.Empty, $"Error: {ex.Message}", null));
                }
            }
            return responses;
        }


        private async Task<(bool status, string message, SecurityBookingRequest data)> SaveEditRequest(SecurityBooking booking, NewBookingModel model, RequestType requestType, string actiontype, AppUser user)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            SecurityBookingRequest request = await GetOrCreateBookingRequest(model);

            BookingMapper.RequestMapping(model, requestType, actiontype, user, options, request);
            request.RequestStatus = RequestStatus.InReview;

            var description = "";

            booking.MapToBooking(model);

            if (request.Id == Guid.Empty)
                await _repoRequest.AddAsync(request);
            else
                await _repoRequest.UpdateAsync(request);

            if (user.Is_Super.ToLower() == "true")
            {
                BookingMapper.RequestApprovalMapping(user, request);

                description = $"Booking created and approved for {booking.BookingType.ToString()} by {user.FullName}";

                await _repoRequest.UpdateAsync(request);
                booking.SecurityBookingRequestId = request.Id;

                await _repo.UpdateAsync(booking);
                request.SecurityBookingId = booking.Id;
                await _activitylogService.AddLog(new() { Description = description, SecurityBookingId = booking.Id, SecurityBookingRequestId = request.Id });
            }
            else
            {
                request.MetaInfo = JsonSerializer.Serialize<NewBookingModel>(model, options);
                request.RequestStatus = RequestStatus.InReview;
                description = $"Booking {actiontype} submitted for {model.BookingType.ToString()} by {user.FullName}";
                await _repoRequest.UpdateAsync(request);
                await _activitylogService.AddLog(new() { Description = description, SecurityBookingId = booking.Id, SecurityBookingRequestId = request.Id });
            }

            return (true, "Request saved", request);
        }
   
    
       public async Task DeleteAll()
        {
            var bookings= await _repo.GetAllAsync();
            await _repo.DeleteManyAsync(bookings.ToList());

            var transactions = await  _repoSecurityTransaction.GetAllAsync();
            await _repoSecurityTransaction.DeleteManyAsync(transactions.ToList());

            var couponSechedule = await _repoCouponSchedule.GetAllAsync();
            await _repoCouponSchedule.DeleteManyAsync(couponSechedule.ToList());

        }

  
        public async Task<AppResponse<Guid>> AddSoloTrade(NewBookingModel model, AppUser user, string token)
        {

            if (model.ProductId == null)
                return new AppResponse<Guid>(Guid.Empty, "Product is required for solo trade", null);
            if (model.FaceValue == null)
                return new AppResponse<Guid>(Guid.Empty, "Face Value is required", null);
            if (model.Consideration == null)
                return new AppResponse<Guid>(Guid.Empty, "Consideration is required (should be calculated by frontend)", null);
            if (model.Commission == null)
                return new AppResponse<Guid>(Guid.Empty, "Commission is required (should be calculated by frontend)", null);
            if (model.FMDQCharge == null)
                return new AppResponse<Guid>(Guid.Empty, "SEC & FMDQ Charge is required (should be calculated by frontend)", null);

            var product = await _repoProduct.GetByIdAsync(model.ProductId.Value);
            if (product == null)
                return new AppResponse<Guid>(Guid.Empty, "Product not found", null);

            if (product.ProductType == ProductType.InterestBearing && model.Yield == null)
                return new AppResponse<Guid>(Guid.Empty, "Yield is required for Interest-Bearing instrument", null);
            if (product.ProductType == ProductType.NonInterestBearing && model.DiscountRate == null)
                return new AppResponse<Guid>(Guid.Empty, "Discount Rate is required for Discounted instrument", null);

            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            SecurityBookingRequest request = await GetOrCreateBookingRequest(model);
            BookingMapper.RequestMapping(model, RequestType.Create, "SoloTrade", user, options, request);
            request.RequestStatus = RequestStatus.InReview;
            var description = "Solo Trade booking submitted";

            SecurityBooking booking = new();
            booking.MapToBooking(model);

            if (request.Id == Guid.Empty)
                await _repoRequest.AddAsync(request);
            else
                await _repoRequest.UpdateAsync(request);

   
            if (user.Is_Super.ToLower() == "true")
            {
                await _bookingRequestService.ApproveRequest(request.Id, user, token);
            }
            else
            {
                request.MetaInfo = JsonSerializer.Serialize<NewBookingModel>(model, options);
                request.RequestStatus = RequestStatus.InReview;
                await _activitylogService.AddLog(new() { Description = description, SecurityBookingId = null, SecurityBookingRequestId = request.Id });
            }

            return new AppResponse<Guid>(request.Id, "Solo Trade booking request saved", null);
        }

        public async Task<List<SoloTradeImportModel>> GetSoloTradeTemplateData()
        {
            return new List<SoloTradeImportModel>
            {
                new SoloTradeImportModel
                {
                    ProductId = Guid.Empty,
                    TradeDate = DateOnly.FromDateTime(DateTime.Now),
                    ValueDate = DateOnly.FromDateTime(DateTime.Now),
                    FaceValue = 0,
                    Price = 0,
                    Consideration = 0,
                    Commission = 0,
                    FMDQCharge = 0,
                    Yield = 0,
                    DiscountRate = 0,
                    ProductType = Domain.Entities.ProductType.InterestBearing
                }
            };
        }

        public async Task<List<SoloTradeImportResponseModel>> ValidateSoloTradeImport(List<SoloTradeImportModel> models)
        {
            var validator = new SoloTradeImportValidator();
            var results = new List<SoloTradeImportResponseModel>();

            foreach (var model in models)
            {
                var response = new SoloTradeImportResponseModel
                {
                    ProductId = model.ProductId,
                    TradeDate = model.TradeDate,
                    ValueDate = model.ValueDate,
                    FaceValue = model.FaceValue,
                    Price = model.Price,
                    Consideration = model.Consideration,
                    Commission = model.Commission,
                    FMDQCharge = model.FMDQCharge,
                    Yield = model.Yield,
                    DiscountRate = model.DiscountRate,
                    ProductType = model.ProductType
                };


                var product = await _repoProduct.GetByIdAsync(model.ProductId);
                if (product == null)
                {
                    response.Errors.Add($"Product with ID {model.ProductId} not found");
                }
                else
                {
                    response.ProductType = product.ProductType;
                }

                var validationErrors = validator.Validate(response);
                response.Errors.AddRange(validationErrors);
                response.Status = response.Errors.Count == 0;

                results.Add(response);
            }

            return results;
        }

        public async Task<AppResponse<List<Guid>>> AddSoloTradeBulk(List<NewBookingModel> models, AppUser user, string token)
        {
            var results = new List<Guid>();
            var errors = new List<string>();

            foreach (var model in models)
            {
                try
                {
                    var result = await AddSoloTrade(model, user, token);
                    if (result.Succeeded)
                    {
                        results.Add(result.Data);
                    }
                    else
                    {
                        errors.Add($"Failed to process trade: {result.Message}");
                    }
                }
                catch (Exception ex)
                {
                    errors.Add($"Error processing trade: {ex.Message}");
                }
            }

            if (errors.Any())
            {
                return new AppResponse<List<Guid>>(results, "Some trades were processed successfully", string.Join(", ", errors));
            }

            return new AppResponse<List<Guid>>(results, "All trades processed successfully", null);
        }
    }
}
