using ClosedXML.Excel;
using Ganss.Excel;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using NPOI.SS.UserModel;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.AccountEntryFeature;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Validators;
using RetailCore_Securities_Management.Service.Features.DiscountCalculationFeature.cs;
using RetailCore_Securities_Management.Service.Features.DiscountCalculationFeature.cs.Models;
using RetailCore_Securities_Management.Service.Util;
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
        private readonly IGenericRepository<CustomerPortfolio> _repoCustomerPortfolio;
        private readonly IBondCalculationService _bondCalculationService;
        private readonly IDiscountCalculatorService _discountCalculatorService;
        private readonly IWebHostEnvironment _env;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly IHttpHelper _htppHelper;

        public SecurityBookingService(IGenericRepository<SecurityBooking> repo, IGenericRepository<SecurityBookingRequest> repoRequest, ISecurityActivityLogService activitylogService, IAccountEntry accountingEntry, IBondCalculationService calculator, IGenericRepository<Product> repoProduct, ISecurityBookingRequestService bookingRequestService, IGenericRepository<SecurityTransaction> repoSecurityTransaction, IGenericRepository<CouponSchedule> repoCouponSchedule, IGenericRepository<CustomerPortfolio> repoCustomerPortfolio,
            IBondCalculationService bondCalculationService, IDiscountCalculatorService discountCalculatorService, IWebHostEnvironment env, IHttpContextAccessor httpContextAccessor, IHttpHelper htppHelper)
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
            _repoCustomerPortfolio = repoCustomerPortfolio;
            _bondCalculationService = bondCalculationService;
            _discountCalculatorService = discountCalculatorService;
            _env = env;
            _httpContextAccessor = httpContextAccessor;
            _htppHelper = htppHelper;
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

        private void NormalizeBookingModel(NewBookingModel model)
        {
            model.Commission ??= 0;
            model.FMDQCharge ??= 0;
            model.DiscountRate ??= 0;
            model.Consideration ??= 0;
            model.Yield ??= 0;
        }

        private async Task<(bool status, string message, SecurityBookingRequest data)> SaveDraftRequest(Guid? bookingId, NewBookingModel model, RequestType requestType, string actiontype, AppUser user)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

            NormalizeBookingModel(model);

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

            NormalizeBookingModel(model);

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

        public List<SoloTradeTemplateModel> GetSoloTradeTemplateData()
        {
            return
            [
                new SoloTradeTemplateModel
                {
                    SecurityCode = "FGN Bond",
                    TradeDirection = TradeDirection.Buy,
                    CounterParty = "Sample Counterparty",
                    CustomerPortfolioCode = "PORT001",
                    TradeDate = DateOnly.FromDateTime(DateTime.Now),
                    ValueDate = DateOnly.FromDateTime(DateTime.Now),
                    Depository = "CSCS",
                    FaceValue = 1000000,
                    Price = 100,
                    Consideration = 1000000,
                    Commission = 5000,
                    FMDQCharge = 1000,
                    Yield = 12.5m,
                    DiscountRate = 0,
                    CustomerAccount = "0098978259",
                }
            ];
        }

        public async Task<SoloTradeImportValidationSummary> ValidateSoloTradeImport(List<SoloTradeImportModel> models)
        {
            var results = new List<SoloTradeImportResponseModel>();

            foreach (var model in models)
            {
                var response = new SoloTradeImportResponseModel
                {
                    SecurityCode = model.SecurityCode,
                    CustomerAccount = model.CustomerAccount,
                    TradeDirection = model.TradeDirection,
                    CounterParty = model.CounterParty,
                    CustomerPortfolioCode = model.CustomerPortfolioCode,
                    TradeDate = model.TradeDate,
                    ValueDate = model.ValueDate,
                    Depository = model.Depository,
                    FaceValue = model.FaceValue,
                    Price = model.Price,
                    Consideration = model.Consideration,
                    Commission = model.Commission,
                    FMDQCharge = model.FMDQCharge,
                    Yield = model.Yield,
                    DiscountRate = model.DiscountRate,
                    Status = true,
                    Errors = []
                };

                if (string.IsNullOrWhiteSpace(model.SecurityCode))
                    response.Errors.Add("Security Code is required.");
                if (string.IsNullOrWhiteSpace(model.CounterParty))
                    response.Errors.Add("Counter Party is required.");
                if (string.IsNullOrWhiteSpace(model.CustomerPortfolioCode))
                    response.Errors.Add("Customer Portfolio Code is required.");              
                if (string.IsNullOrWhiteSpace(model.CustomerAccount))
                    response.Errors.Add("Customer Account is required.");

              
                if (response.Errors.Count == 0)
                {
                   
                    var productQuery = await _repoProduct.GetAllQueryable(x => x.SecurityCode.Trim().ToLower() == model.SecurityCode.Trim().ToLower());
                    var product = productQuery.FirstOrDefault();
                    if (product == null)
                    {
                        response.Errors.Add($"Security Code '{model.SecurityCode}' does not exist in products");
                    }
                    else
                    {
                        response.ProductDetails = new ProductDetailsModel
                        {
                            Id = product.Id,
                            SecurityName = product.SecurityName,
                            SecurityCode = product.SecurityCode,
                            Issuer = product.Issuer,
                            ProductName = product.ProductName,
                            InstrumentName = product.InstrumentName,
                            ISIN = product.ISIN,
                            BloombergRefNo = product.BloombergRefNo,
                            Description = product.Description,
                            Currency = product.Currency,
                            IssueDate = product.IssueDate,
                            MaturityDate = product.MaturityDate,
                            FirstSettlementDate = product.FirstSettlementDate,
                            CouponRate = product.CouponRate,
                            CouponFrequency = product.CouponFrequency,
                            LastCouponDate = product.LastCouponDate,
                            NextCouponDate = product.NextCouponDate,
                            WithouholdingTax = product.WithouholdingTax,
                            ProductType = product.ProductType,
                            State = product.State,
                            CountBasis = product.CountBasis,
                            InterestBearingInstrumentType = product.InterestBearingInstrumentType
                        };
                    }


                    if (!string.IsNullOrWhiteSpace(model.Depository))
                    {
                        var depository = await GetCustomerWithName(model.Depository);
                        if (depository == null)
                        {
                            response.Errors.Add($"Depository '{model.Depository}' does not exist");
                        }
                    }

                    var counterParty = await GetCustomerWithName(model.CounterParty);
                    if (counterParty == null)
                    {
                        response.Errors.Add($"Counter Party '{model.CounterParty}' does not exist");
                    }                  
                   
                    if (!string.IsNullOrWhiteSpace(model.CustomerPortfolioCode))
                    {
                        var customerPortfolio = await _repoCustomerPortfolio.GetBy(c => 
                                        c.PortfolioCode.Trim().ToLower() == model.CustomerPortfolioCode.Trim().ToLower() &&
                                        c.AccountNumber.Trim().ToLower() == model.CustomerAccount.Trim().ToLower()
                        );
                        if (customerPortfolio == null)
                        {
                            response.Errors.Add($"Customer Portfolio Code '{model.CustomerPortfolioCode}' or Account Number '{model.CustomerAccount}' does not match");

                        }
                    }

                  
                    if (product != null)
                    {
                      /*  if (product.ProductType == ProductType.InterestBearing && model.Yield == null)
                        {
                            response.Errors.Add($"Yield is required for Interest Bearing instrument '{model.SecurityCode}'");
                        }
                        else*/ 
                        if (product.ProductType == ProductType.NonInterestBearing && model.DiscountRate == null)
                        {
                            response.Errors.Add($"Discount Rate is required for Discount instrument '{model.SecurityCode}'");
                        }
                       
                        if (response.Errors.Count == 0)
                        {
                            try
                            {
                                if (product.ProductType == ProductType.InterestBearing)
                                {
                                   
                                    var bondCalcModel = new CalcInvestmentBondModel
                                    {
                                        FaceValue = model.FaceValue,
                                        ValueDate = model.ValueDate,
                                        MaturityDate = product.MaturityDate,
                                        CouponRate = product.CouponRate,
                                        Interval = product.CouponFrequency,
                                        CleanPrice = model.Price,
                                        DayCountBasis = product.CountBasis
                                    };

                                    var bondResponse = _bondCalculationService.AllBondCalc(bondCalcModel);
                                    if (bondResponse.Succeeded && bondResponse.Data != null)
                                    {
                                        var calculatedConsideration = bondResponse.Data.BondConsideration;
                                        if (!AreEqual(calculatedConsideration, model.Consideration))
                                        {
                                            response.Errors.Add($"Consideration amount {model.Consideration:N2} does not match calculated bond consideration {calculatedConsideration:N2} for interest-bearing instrument");
                                        }
                                    }
                                    else
                                    {
                                        response.Errors.Add($"Failed to calculate bond consideration for interest-bearing instrument");
                                    }
                                }
                                else if (product.ProductType == ProductType.NonInterestBearing)
                                {
                                  
                                    var discountCalcModel = new DiscountCalcPNModel
                                    {
                                        FaceValue = model.FaceValue,
                                        ValueDate = model.ValueDate,
                                        MaturityDate = product.MaturityDate,
                                        DiscountRate = model.DiscountRate ?? 0,
                                        Basis = product.CountBasis
                                    };

                                    var discountResponse = _discountCalculatorService.All_PN_Calculation(discountCalcModel);
                                    if (discountResponse.Succeeded && discountResponse.Data != null)
                                    {
                                        var calculatedConsideration = discountResponse.Data.TotalConsideration;
                                        if (!AreEqual(calculatedConsideration, model.Consideration))
                                        {
                                            response.Errors.Add($"Consideration amount {model.Consideration:N2} does not match calculated total consideration {calculatedConsideration:N2} for discount instrument");
                                        }
                                    }
                                    else
                                    {
                                        response.Errors.Add($"Failed to calculate discount consideration for non-interest-bearing instrument");
                                    }
                                }
                            }
                            catch (Exception ex)
                            {
                                response.Errors.Add($"Error calculating consideration: {ex.Message}");
                            }
                        }
                    }
                }

                response.Status = response.Errors.Count == 0;
                results.Add(response);
            }

            return new SoloTradeImportValidationSummary
            {
                Total = results.Count,
                Successful = results.Count(x => x.Status),
                Failed = results.Count(x => !x.Status),
                Results = results
            };
        }
       
        public async Task<AppResponse<BulkUploadResponseModel>> AddSoloTradeBulk(List<SoloTradeImportModel> models, AppUser user, string token)
        {
            var responses = new List<Guid>();
            var errors = new List<string>();
            var bulkUploadId = Guid.NewGuid(); 

            foreach (var model in models)
            {
                try
                {
                    var productQuery = await _repoProduct.GetAllQueryable(x => x.SecurityCode.Trim().ToLower() == model.SecurityCode.Trim().ToLower());
                    var product = productQuery.FirstOrDefault();
                    if (product is null)
                    {
                        errors.Add($"Product not found for trade {model.SecurityCode}");
                        continue;
                    }

                    
                    var counterParty = await ValidateCounterPartyAsync(model.CounterParty);
                    if (counterParty is null)
                    {
                        errors.Add($"Counter Party not found for trade {model.CounterParty}");
                        continue;
                    }

                    
                    var depository = await ValidateCounterPartyAsync(model.Depository);
                    if (depository is null)
                    {
                        errors.Add($"Depository not found for trade {model.Depository}");
                        continue;
                    }

                    var customerPortfolioQuery = await _repoCustomerPortfolio.GetAllQueryable(x => x.PortfolioCode.Trim().ToLower() == model.CustomerPortfolioCode.Trim().ToLower());
                    var customerPortfolio = customerPortfolioQuery.FirstOrDefault();
                    if (customerPortfolio is null)
                    {
                        errors.Add($"Customer Portfolio not found for trade {model.CustomerPortfolioCode}");
                        continue;
                    }

                    var newBookingModel = new NewBookingModel
                    {
                        ProductId = product.Id,
                        TradeDate = model.TradeDate,
                        ValueDate = model.ValueDate,
                        FaceValue = model.FaceValue,
                        Price = model.Price,
                        Consideration = model.Consideration,
                        Commission = model.Commission,
                        FMDQCharge = model.FMDQCharge,
                        Yield = model.Yield,
                        DiscountRate = model.DiscountRate,
                        BookingTransactionType = BookingTransactionType.SoloTrade,
                        ProductType = product.ProductType,
                        CounterPartyId = counterParty.Id.ToString(),
                        CustomerPortfolioId = customerPortfolio.Id,
                        Depository = depository.Depository,
                        SubAccountId = null,
                        IsDraft = model.IsDraft,
                        TradeDirection = model.TradeDirection,
                        SecurityCode = model.SecurityCode,
                        CustomerPortfolioCode = model.CustomerPortfolioCode,
                        CounterParty = model.CounterParty
                    };
 
                    if (product.ProductType == ProductType.InterestBearing)
                    {
                        if (newBookingModel.Yield == null)
                        {
                            errors.Add($"Yield is required for Interest Bearing instrument {product.SecurityName}");
                            continue;
                        }

                        
                        var bondCalcModel = new CalcInvestmentBondModel
                        {
                            FaceValue = model.FaceValue,
                            ValueDate = model.ValueDate,
                            MaturityDate = product.MaturityDate,
                            CouponRate = product.CouponRate,
                            Interval = product.CouponFrequency,
                            CleanPrice = model.Price,
                            DayCountBasis = product.CountBasis
                        };

                        var bondResponse = _bondCalculationService.AllBondCalc(bondCalcModel);
                        if (bondResponse.Succeeded && bondResponse.Data != null)
                        {
                            newBookingModel.DirtyPrice = bondResponse.Data.DirtyPrice;
                            newBookingModel.AccruedInterest = bondResponse.Data.AccruedInterest;
                        }
                        else
                        {
                            errors.Add($"Failed to calculate bond values for interest-bearing instrument {product.SecurityName}");
                            continue;
                        }
                    }
                    else 
                    {
                        if (newBookingModel.DiscountRate == null)
                        {
                            errors.Add($"Discount Rate is required for Discount instrument {product.SecurityName}");
                            continue;
                        }

                        
                        var discountCalcModel = new DiscountCalcPNModel
                        {
                            FaceValue = model.FaceValue,
                            ValueDate = model.ValueDate,
                            MaturityDate = product.MaturityDate,
                            DiscountRate = model.DiscountRate ?? 0,
                            Basis = product.CountBasis
                        };

                        var discountResponse = _discountCalculatorService.All_PN_Calculation(discountCalcModel);
                        if (discountResponse.Succeeded && discountResponse.Data != null)
                        {
                            newBookingModel.DiscountValue = discountResponse.Data.DiscountValue;
                        }
                        else
                        {
                            errors.Add($"Failed to calculate discount values for discount instrument {product.SecurityName}");
                            continue;
                        }
                    }

                    (bool status, string message, SecurityBookingRequest data) result;
                    if (newBookingModel.IsDraft)
                    {
                        result = await SaveDraftRequest(null, newBookingModel, RequestType.Create, "Purchase", user);
                    }
                    else
                    {
                        result = await SaveRequest(newBookingModel, RequestType.Create, "Purchase", user, token);
                    }

                    if (result.status)
                    {
                        
                        result.data.BulkUploadId = bulkUploadId;
                        result.data.BulkUploadSequence = responses.Count + 1;
                        result.data.BulkUploadTotalCount = models.Count;
                        await _repoRequest.UpdateAsync(result.data);
                        
                        responses.Add(result.data.Id);
                    }
                    else
                    {
                        errors.Add($"Error processing trade for product {product.SecurityName}: {result.message}");
                    }
                }
                catch (Exception ex)
                {
                    errors.Add($"Error processing trade for instrument {model.SecurityCode}: {ex.Message}");
                }
            }

            var responseModel = new BulkUploadResponseModel
            {
                BulkUploadId = bulkUploadId,
                RequestIds = responses,
                TotalProcessed = models.Count,
                SuccessfulCount = responses.Count,
                FailedCount = errors.Count,
                Message = errors.Any() 
                    ? $"Processed {responses.Count} trades with {errors.Count} errors"
                    : $"Successfully processed {responses.Count} trades",
                Errors = errors.Any() ? string.Join(", ", errors) : null
            };

            return new AppResponse<BulkUploadResponseModel>(responseModel, responseModel.Message, responseModel.Errors);
        }


        public async Task<MemoryStream> GenerateTPSTradeTemplateClosedXmlAsync()
        {
            var data = await GetTPSTradeTemplateData();
            var stream = new MemoryStream();

            using var workbook = new XLWorkbook();
            var worksheet = workbook.Worksheets.Add("TPSTradeTemplate");

            // Headers
            var headers = new[]
            {
        "S/N", "Security Code", "Buy CounterParty", "Sell CounterParty", "Customer Portfolio/ID",
        "Trade Date", "Value Date", "Face Value", "Buy Price", "Sell Price", "Buy Discount Rate", "Sell Discount Rate",
        "Buy Consideration", "Sell Consideration", "Net Settlement", "Commission", "Sec & FMDQ Charge"
    };

            for (int i = 0; i < headers.Length; i++)
                worksheet.Cell(1, i + 1).Value = headers[i];

            // Data
            for (int i = 0; i < data.Count; i++)
            {
                var row = i + 2;
                var item = data[i];
                worksheet.Cell(row, 1).Value = item.SerialNumber;
                worksheet.Cell(row, 2).Value = item.SecurityCode;
                worksheet.Cell(row, 3).Value = item.BuyCounterParty;
                worksheet.Cell(row, 4).Value = item.SellCounterParty;
                worksheet.Cell(row, 5).Value = item.CustomerPortfolio;
                worksheet.Cell(row, 6).Value = item.TradeDate.ToString("yyyy-MM-dd");
                worksheet.Cell(row, 7).Value = item.ValueDate.ToString("yyyy-MM-dd");
                worksheet.Cell(row, 8).Value = item.FaceValue;
                worksheet.Cell(row, 9).Value = item.BuyPrice;
                worksheet.Cell(row, 10).Value = item.SellPrice;
                worksheet.Cell(row, 11).Value = item.BuyDiscountRate;
                worksheet.Cell(row, 12).Value = item.SellDiscountRate;
                worksheet.Cell(row, 13).Value = item.BuyConsideration;
                worksheet.Cell(row, 14).Value = item.SellConsideration;
                worksheet.Cell(row, 15).Value = item.NetSettlement;
                worksheet.Cell(row, 16).Value = item.Commission;
                worksheet.Cell(row, 17).Value = item.FMDQCharge;
            }

            workbook.SaveAs(stream);
            stream.Position = 0;
            return stream;
        }


        public async Task<List<TPSImportModel>> GetTPSTradeTemplateData()
        {
            return new List<TPSImportModel>
            {
                new TPSImportModel
                {
                    SecurityCode = "FGN Bond",
                    CustomerPortfolio = "Portfolio123",
                    TradeDate = DateOnly.FromDateTime(DateTime.Now),
                    ValueDate = DateOnly.FromDateTime(DateTime.Now),
                    FaceValue = 1000000,
                    BuyConsideration = 0,
                    SellConsideration = 0,
                    BuyCounterParty = "Buy CounerParty",
                    SellCounterParty = "Sell CounterParty",
                    BuyPrice = 0,
                    SellPrice = 0,
                    NetSettlement = 0
                }
            };
        }

        public async Task<List<TPSImportModel>> ReadTPSImportModelsAsync(IFormFile file)
        {
            var models = new List<TPSImportModel>();

            using var stream = file.OpenReadStream();
            using var workbook = new XLWorkbook(stream);
            var worksheet = workbook.Worksheet(1);

            var rows = worksheet.RangeUsed()?.RowsUsed()?.Skip(1);
            if (rows == null)
                throw new Exception("No data found in Excel sheet.");

            int rowNumber = 1;

            foreach (var row in rows)
            {
                try
                {
                    rowNumber++;

                    var model = new TPSImportModel
                    {
                        SerialNumber = row.Cell(1).GetString().Trim(),
                        SecurityCode = row.Cell(2).GetString().Trim(),
                        BuyCounterParty = row.Cell(3).GetString().Trim(),
                        SellCounterParty = row.Cell(4).GetString().Trim(),
                        CustomerPortfolio = row.Cell(5).GetString().Trim(),

                        TradeDate = ParseDateCell(row.Cell(6), "Trade Date", rowNumber),
                        ValueDate = ParseDateCell(row.Cell(7), "Value Date", rowNumber),

                        FaceValue = ParseDecimal(row.Cell(8)),
                        BuyPrice = ParseNullableDecimal(row.Cell(9)),
                        SellPrice = ParseNullableDecimal(row.Cell(10)),

                        BuyConsideration = ParseDecimal(row.Cell(13)),
                        SellConsideration = ParseDecimal(row.Cell(14)),
                        NetSettlement = ParseNullableDecimal(row.Cell(15)),
                        Commission = ParseDecimal(row.Cell(16)),
                        FMDQCharge = ParseDecimal(row.Cell(17)),

                        IsDraft = true
                    };

                    models.Add(model);
                }
                catch (Exception ex)
                {
                    throw new Exception($"Row {rowNumber}: {ex.Message}", ex);
                }
            }

            return models;
        }

        private DateOnly ParseDateCell(IXLCell cell, string columnName, int rowNumber)
        {
            if (cell.TryGetValue(out DateTime dt))
                return DateOnly.FromDateTime(dt);

            var raw = cell.GetString().Trim();
            if (DateTime.TryParse(raw, out var parsed))
                return DateOnly.FromDateTime(parsed);

            throw new Exception($"Invalid date in column '{columnName}' at row {rowNumber}. Value: '{raw}'");
        }

        private decimal ParseDecimal(IXLCell cell)
        {
            return cell.TryGetValue(out decimal value) ? value : 0;
        }

        private decimal? ParseNullableDecimal(IXLCell cell)
        {
            return cell.TryGetValue(out decimal value) ? value : null;
        }






        public async Task<TPSTradeImportValidationSummary> ValidateTPSTradeImport(List<TPSImportModel> models)
        {
            var results = new List<TPSImportResponseModel>();

            foreach (var model in models)
            {
                var response = new TPSImportResponseModel
                {
                    SecurityCode = model.SecurityCode,
                    BuyConsideration = model.BuyConsideration,
                    SellConsideration = model.SellConsideration,
                    CustomerPortfolio = model.CustomerPortfolio,
                    TradeDate = model.TradeDate,
                    ValueDate = model.ValueDate,
                    BuyCounterParty = model.BuyCounterParty,
                    SellCounterParty = model.SellCounterParty,
                    BuyPrice = model.BuyPrice,
                    SellPrice = model.SellPrice,
                    BuyDiscountRate = model.BuyDiscountRate,
                    SellDiscountRate = model.SellDiscountRate,
                    NetSettlement = model.NetSettlement,
                    Commission = model.Commission,
                    FMDQCharge = model.FMDQCharge,
                    FaceValue = model.FaceValue,
                    Errors = new List<string>(),
                    Status = true // Default to true, will be updated on failure
                };

                if (string.IsNullOrWhiteSpace(model.SecurityCode))
                {
                    response.Errors.Add("Instrument is required.");
                    response.Status = false;
                    results.Add(response);
                    continue;
                }

                var product = await _repoProduct.GetBy(x => x.SecurityCode == model.SecurityCode);
                if (product is null)
                {
                    response.Errors.Add("Product not found.");
                    response.Status = false;
                    results.Add(response);
                    continue;
                }

                // Map product details
                MapProductToResponse(product, response);

                if (product.ProductType == ProductType.InterestBearing)
                {
                    var buyResult = _bondCalculationService.AllBondCalc(new CalcInvestmentBondModel
                    {
                        FaceValue = model.FaceValue,
                        ValueDate = model.ValueDate,
                        MaturityDate = product.MaturityDate,
                        CouponRate = product.CouponRate,
                        CleanPrice = model.BuyPrice,
                        Interval = product.CouponFrequency,
                        DayCountBasis = product.CountBasis
                    });

                    var sellResult = _bondCalculationService.AllBondCalc(new CalcInvestmentBondModel
                    {
                        FaceValue = model.FaceValue,
                        ValueDate = model.ValueDate,
                        MaturityDate = product.MaturityDate,
                        CouponRate = product.CouponRate,
                        CleanPrice = model.SellPrice,
                        Interval = product.CouponFrequency,
                        DayCountBasis = product.CountBasis
                    });

                    if (buyResult.Data is null || !AreEqual(buyResult.Data.BondConsideration, model.BuyConsideration))
                    {
                        response.Errors.Add("Buy consideration does not match calculated value for interest-bearing instrument.");
                        response.Status = false;
                    }

                    if (sellResult.Data is null || !AreEqual(sellResult.Data.BondConsideration, model.SellConsideration))
                    {
                        response.Errors.Add("Sell consideration does not match calculated value for interest-bearing instrument.");
                        response.Status = false;
                    }
                }
                else
                {
                    var buyResult = _discountCalculatorService.All_PN_Calculation(new DiscountCalcPNModel
                    {
                        FaceValue = model.FaceValue,
                        ValueDate = model.ValueDate,
                        MaturityDate = product.MaturityDate,
                        DiscountRate = model.BuyDiscountRate ?? 0,
                        Basis = product.CountBasis
                    });

                    var sellResult = _discountCalculatorService.All_PN_Calculation(new DiscountCalcPNModel
                    {
                        FaceValue = model.FaceValue,
                        ValueDate = model.ValueDate,
                        MaturityDate = product.MaturityDate,
                        DiscountRate = model.SellDiscountRate ?? 0,
                        Basis = product.CountBasis
                    });

                    if (buyResult.Data is null || !AreEqual(buyResult.Data.TotalConsideration, model.BuyConsideration))
                    {
                        response.Errors.Add("Buy consideration does not match calculated value for discounted instrument.");
                        response.Status = false;
                    }
                    else
                    {
                        response.BuyYield = buyResult.Data.TrueYieldPercent;
                    }

                    if (sellResult.Data is null || !AreEqual(sellResult.Data.TotalConsideration, model.SellConsideration))
                    {
                        response.Errors.Add("Sell consideration does not match calculated value for discounted instrument.");
                        response.Status = false;
                    }
                    else
                    {
                        response.SellYield = sellResult.Data.TrueYieldPercent;
                    }
                    

                }

                // Check if instrument already exists in booking
                var existingInstrument = (await _repo.GetAllQueryable(x => x.SecurityCode == model.SecurityCode)).FirstOrDefault();
                if (existingInstrument is not null)
                {
                    response.Errors.Add($"Security Code{model.SecurityCode} already exists in bookings.");
                    response.Status = false;
                }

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

       
        private async Task<SecurityBooking> ValidateCounterPartyAsync(string counterPartyName)
        {
            if (string.IsNullOrWhiteSpace(counterPartyName))
                return null;

            var normalizedName = counterPartyName.Trim().ToLower();
            var sql = "SELECT * FROM \"SecurityBookings\" WHERE LOWER(TRIM(\"CounterPartyName\")) = @counterParty LIMIT 1";
            var counterParties = await _repo.ExecuteSqlQueryAsync<SecurityBooking>(sql, new { counterParty = normalizedName });
            return counterParties.FirstOrDefault();
        }

       


        private static bool AreEqual(decimal? val1, decimal? val2, decimal tolerance = 0.01m)
        {
            if (!val1.HasValue || !val2.HasValue) return false;
            return Math.Abs(val1.Value - val2.Value) <= tolerance;
        }

        private void MapProductToResponse(Product product, TPSImportResponseModel response)
        {
            response.Issuer = product.Issuer;
            response.ProductName = product.SecurityName;
            response.InstrumentName = product.InstrumentName;
            response.InterestBearingInstrumentType = product.InterestBearingInstrumentType;
            response.ISIN = product.ISIN;
            response.BloombergRefNo = product.BloombergRefNo;
            response.Description = product.Description;
            response.Currency = product.Currency;
            response.IssueDate = product.IssueDate;
            response.MaturityDate = product.MaturityDate;
            response.FirstSettlementDate = product.FirstSettlementDate;
            response.CouponRate = product.CouponRate;
            response.CouponFrequency = product.CouponFrequency;
            response.LastCouponDate = product.LastCouponDate;
            response.NextCouponDate = product.NextCouponDate;
            response.WithouholdingTax = product.WithouholdingTax;
            response.ProductType = product.ProductType;
            response.State = product.State;
            response.ProductRequestId = product.ProductRequestId;
            response.RecentlyUpdated = product.RecentlyUpdated;
            response.RecentlyUpdatedMeta = product.RecentlyUpdatedMeta;
            response.CountBasis = product.CountBasis;
            response.SecurityName = product.SecurityName;
            response.SecurityCode = product.SecurityCode;
            response.SecAndFmdqCharge = product.SecAndFmdqCharge;
            response.Status = true;
        }


        public async Task<AppResponse<List<Guid>>> AddTPSTradeBulk(List<TPSImportResponseModel> models, AppUser user, string token)
        {
            var processedIds = new List<Guid>();
            var errors = new List<string>(); 


            var newBookingModels = models.Select(m => new NewBookingModel
            {
                TradeDate = m.TradeDate,
                ValueDate = m.ValueDate,
                FaceValue = m.FaceValue,
                Commission = m.Commission,
                FMDQCharge = m.FMDQCharge,
                BookingTransactionType = BookingTransactionType.Settlement,
                 BuyConsideration = m.BuyConsideration,
                SellConsideration = m.SellConsideration,
                BuyCounterParty = m.BuyCounterParty,
                SellCounterParty = m.SellCounterParty,
                BuyPrice = m.BuyPrice,
                SellPrice = m.SellPrice,
                NetSettlement = m.NetSettlement,
                IsDraft = m.IsDraft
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
        public async Task<CustomerRecordResponse> GetCustomerWithName(string customerName)
        {
            // Validate input
            if (string.IsNullOrWhiteSpace(customerName))
                throw new ValidationException("Customer name is required");

            try
            {
                // Get environment variables
                var loginBaseUrl = Environment.GetEnvironmentVariable(EnvNames.AuthUrl) 
                    ?? throw new ValidationException($"Missing environment variable: {EnvNames.AuthUrl}");
                var custBaseUrl = Environment.GetEnvironmentVariable(EnvNames.CustomerUrl)
                    ?? throw new ValidationException($"Missing environment variable: {EnvNames.CustomerUrl}");
                var eodUser = Environment.GetEnvironmentVariable(EnvNames.EodUser)
                    ?? throw new ValidationException($"Missing environment variable: {EnvNames.EodUser}");
                var eodPassword = Environment.GetEnvironmentVariable(EnvNames.EodPassword)
                    ?? throw new ValidationException($"Missing environment variable: {EnvNames.EodPassword}");

                // Login and get auth token
                var loginUrl = $"{loginBaseUrl}/api/v1/auth/login/";
                var loginModel = new LoginModel { email = eodUser, password = eodPassword };
                var loginResponse = await _htppHelper.PostData<LoginResponse>(loginModel, loginUrl, null);

                if (!loginResponse.status || string.IsNullOrWhiteSpace(loginResponse.data?.access))
                    throw new ValidationException($"Authentication failed for user {eodUser}");

                // Get customer record
                var custUrl = $"{custBaseUrl}/v1/customer-record/records?customerName={Uri.EscapeDataString(customerName)}&page=1&size=10&viewScope=createdSystemWide&recordState=Approved";
                var customerData = await _htppHelper.GetData<CustomerRecordResponse>(
                    custUrl, 
                    loginResponse.data.access, 
                    nameof(GetCustomerWithName)
                );

                return customerData;
            }
            catch (Exception ex)
            {
                var errorMessage = $"Failed to retrieve customer record for '{customerName}'. {ex.Message}";
                if (ex is ValidationException)
                    throw;
                throw new ValidationException(errorMessage, ex);
            }
        }
    }
}
