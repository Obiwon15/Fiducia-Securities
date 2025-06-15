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


        public async Task<List<TPSImportModel>> GetTPSTradeTemplateData()
        {
            return new List<TPSImportModel>
            {
                new TPSImportModel
                {
                   Instrument = "FGN Bond",
                    CounterParty = "Sample Counterparty",
                    CustomerPortfolio = "Portfolio123",
                    CustomerSubPortfolio = "SubPortfolioA",
                    TradeDate = DateOnly.FromDateTime(DateTime.Now),
                    ValueDate = DateOnly.FromDateTime(DateTime.Now),
                    Depository = "CSCS",
                    FaceValue = 1000000,
                    Price = 100,
                    Yield = 12.5m,
                    DiscountRate = 0,
                    ProductType = ProductType.InterestBearing,
                    BuyConsideration = 0,
                    SellConsideration = 0
                }
            };
        }

        public async Task<TPSTradeImportValidationSummary> ValidateTPSTradeImport(List<TPSImportModel> models)
        {
            var validator = new TPSImportValidator();
            var results = new List<TPSImportResponseModel>();

            foreach (var model in models)
            {
                var response = new TPSImportResponseModel
                {
                    Instrument = model.Instrument,
                    BuyConsideration = model.BuyConsideration,
                    SellConsideration = model.SellConsideration,
                    CounterParty = model.CounterParty,
                    CustomerPortfolio = model.CustomerPortfolio,
                    CustomerSubPortfolio = model.CustomerSubPortfolio,
                    TradeDate = model.TradeDate,
                    ValueDate = model.ValueDate,
                    Depository = model.Depository,
                    FaceValue = model.FaceValue,
                    Price = model.Price,
                    Yield = model.Yield,
                    DiscountRate = model.DiscountRate,
                    Status = true,
                    Errors = new List<string>()

                };

                if (string.IsNullOrWhiteSpace(model.Instrument))
                    response.Errors.Add("Instrument is required.");
                if (string.IsNullOrWhiteSpace(model.CounterParty))
                    response.Errors.Add("Counter Party is required.");
                if (string.IsNullOrWhiteSpace(model.Depository))
                    response.Errors.Add("Depository is required.");
                if (string.IsNullOrWhiteSpace(model.CustomerPortfolio))
                    response.Errors.Add("Customer Portfolio is required.");
                if (string.IsNullOrWhiteSpace(model.CustomerSubPortfolio))
                    response.Errors.Add("Customer Sub Portfolio is required.");

                var checkInstrumentExist = (await _repo.GetAllQueryable(x => x.SecurityName == model.Instrument)).FirstOrDefault();
                if (checkInstrumentExist is null)
                {
                    response.Errors.Add($"Instrument name {model.Instrument} does not exist in bookings");
                }
                else
                {
                    response.ProductId = checkInstrumentExist.Id;
                    response.ProductType = checkInstrumentExist.ProductType;
                }

                var checkCounterPartyExist = (await _repo.GetAllQueryable(x => x.CounterPartyName == model.CounterParty)).FirstOrDefault();
                if (checkCounterPartyExist is null)
                {
                    response.Errors.Add($"Counter Party {model.CounterParty} does not exist");
                }
                else
                {
                    response.CounterPartyId = checkCounterPartyExist.Id;
                }

                var checkDepositoryExist = (await _repo.GetAllQueryable(x => x.Depository == model.Depository)).FirstOrDefault();
                if (checkDepositoryExist is null)
                {
                    response.Errors.Add($"Depository {model.Depository} does not exist");
                }


                response.Status = response.Errors.Count == 0;
                results.Add(response);
            }

            return new TPSTradeImportValidationSummary
            {
                Total = results.Count,
                Successful = results.Count(x => x.Status),
                Failed = results.Count(x => !x.Status),
                Results = results
            };

        }


        public async Task<AppResponse<List<Guid>>> AddTPSTradeBulk(List<TPSImportResponseModel> models, AppUser user, string token)
        {
            var processedIds = new List<Guid>();
            var errors = new List<string>();


            var newBookingModels = models.Select(m => new NewBookingModel
            {
                ProductId = m.ProductId,
                TradeDate = m.TradeDate,
                ValueDate = m.ValueDate,
                FaceValue = m.FaceValue,
                Price = m.Price,
                Consideration = m.Consideration,
                Commission = m.Commission,
                FMDQCharge = m.FMDQCharge,
                Yield = m.Yield,
                DiscountRate = m.DiscountRate,
                BookingTransactionType = BookingTransactionType.SoloTrade,
                ProductType = m.ProductType,
                CounterPartyId = m.CounterPartyId.ToString(),
                Depository = m.Depository,
                 BuyConsideration = m.BuyConsideration,
                SellConsideration = m.SellConsideration,
            }).ToList();


            var productIds = newBookingModels
                .Where(m => m.ProductId.HasValue)
                .Select(m => m.ProductId.Value)
                .Distinct()
                .ToList();

            var products = await _repoProduct.GetAllQueryable(p => productIds.Contains(p.Id));

            var productMap = products.ToDictionary(p => p.Id, p => p);

            foreach (var model in newBookingModels)
            {
                try
                {
                    var product = await _repoProduct.GetByIdAsync(model.ProductId.Value);
                    if (product == null)
                    {
                        errors.Add($"Product not found for trade {model.ProductId}");
                        continue;
                    }

                    model.ProductType = product.ProductType;

                    if (product.ProductType == ProductType.InterestBearing && model.Yield == null)
                    {
                        errors.Add($"Yield is required for Interest Bearing instrument {product.SecurityName}");
                        continue;
                    }

                    if (product.ProductType == ProductType.NonInterestBearing && model.DiscountRate == null)
                    {
                        errors.Add($"Discount Rate is required for Discount instrument {product.SecurityName}");
                        continue;
                    }

                    var (status, message, data) = model.IsDraft
                        ? await SaveDraftRequest(null, model, RequestType.Create, "Purchase", user)
                        : await SaveRequest(model, RequestType.Create, "Purchase", user, token);

                    if (status)
                        processedIds.Add(data.Id);
                    else
                        errors.Add($"Error processing trade for product {model.ProductId}: {message}");
                }
                catch (Exception ex)
                {
                    errors.Add($"Unexpected error for product {model.ProductId}: {ex.Message}");
                }
            }

            var successMessage = $"Successfully processed {processedIds.Count} trades";
            var errorMessage = errors.Any()
                ? $"Processed {processedIds.Count} trades with {errors.Count} errors"
                : null;

            return new AppResponse<List<Guid>>(processedIds, errorMessage ?? successMessage, errors.Any() ? string.Join("; ", errors) : null);
        }

    }
}
