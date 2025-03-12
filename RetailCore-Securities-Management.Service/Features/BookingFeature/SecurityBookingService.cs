using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.AccountEntryFeature;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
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
        public SecurityBookingService(IGenericRepository<SecurityBooking> repo, IGenericRepository<SecurityBookingRequest> repoRequest, ISecurityActivityLogService activitylogService, IAccountEntry accountingEntry, IBondCalculationService calculator, IGenericRepository<Product> repoProduct, ISecurityBookingRequestService bookingRequestService, IGenericRepository<SecurityTransaction> repoSecurityTransaction)
        {
            _repo = repo;
            _repoRequest = repoRequest;
            _activitylogService = activitylogService;
            _accountingEntry = accountingEntry;
            _calculator = calculator;
            _repoProduct = repoProduct;
            _bookingRequestService = bookingRequestService;
            _repoSecurityTransaction = repoSecurityTransaction;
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

            if (model.ProductId is not null)
            {

                var product = await _repoProduct.GetByIdAsync(model.ProductId.Value);

                if (product != null)
                {

                    var calc = _calculator.AllBondCalc(new()
                    {
                        CleanPrice = model.Price,
                        FaceValue = model.FaceValue,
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
                //BookingMapper.RequestApprovalMapping(user, request);

                //description = $"Booking created and approved for {booking.BookingType.ToString()} by {user.FullName}";

                //booking.SecurityBookingRequestId = request.Id;

                //booking.Created_By = request.Created_By;
                //booking.Created_By_Id = request.Created_By_Id;
                //booking.Created_By_Branch = request.Created_By_Branch;
                //booking.Created_By_BranchName = request.Created_By_BranchName;

                //booking.ApprovedOn = DateTime.UtcNow;
                //booking.Approved_By = user.FullName;
                //booking.Approved_By_Id = user.UserId;
                //booking.Approved_By_Branch_Id = user.BranchCode;

                //booking.SecurityCode = product.SecurityCode;
                //booking.SecurityName = product.SecurityName;

                //switch (request.BookingTransactionType)
                //{
                //    case BookingTransactionType.Buy:
                //        await LongBuy(model, request, description, booking, user);
                //        break;
                //    case BookingTransactionType.Sell:
                //        await LongSale(model, request, description, booking, user);
                //        break;
                //}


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
        }
    }
}
