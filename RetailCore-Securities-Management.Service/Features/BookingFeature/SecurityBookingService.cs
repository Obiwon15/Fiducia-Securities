//using CsvHelper;
using Azure;
using Ganss.Excel;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using NPOI.SS.Formula.Functions;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.AccountEntryFeature;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using RetailCore_Securities_Management.Service.Features.DiscountCalculationFeature.cs;
using RetailCore_Securities_Management.Service.Features.DiscountCalculationFeature.cs.Models;
using RetailCore_Securities_Management.Service.Features.LoginFeature;
using RetailCore_Securities_Management.Service.Util;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;


namespace RetailCore_Securities_Management.Service.Features.BookingFeature
{
    public partial class SecurityBookingService : ISecurityBookingService
    {
        private static readonly object SecurityBookingNumberLock = new();
        private static DateTime _lastSecurityBookingNumberTimestampUtc = DateTime.MinValue;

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
        private readonly ILoginService _loginService;
        private readonly ILogger<SecurityBookingService> _logger;
        private readonly IGenericRepository<SubPortfolio> _repoSubPortfolio;
        private readonly IGenericRepository<MarkToMarketInstrument> _repoMtmInstrument;
        private readonly IGenericRepository<PortfolioCategory> _repoGLMapping;
        private readonly IGenericRepository<SubAccount> _repoSubAccount;
        private readonly IGenericRepository<SecurityValuationEodEntry> _repoValuationEod;
        public SecurityBookingService(IGenericRepository<SecurityBooking> repo, IGenericRepository<SecurityBookingRequest> repoRequest, ISecurityActivityLogService activitylogService, IAccountEntry accountingEntry, IBondCalculationService calculator, IGenericRepository<Product> repoProduct, ISecurityBookingRequestService bookingRequestService, IGenericRepository<SecurityTransaction> repoSecurityTransaction, IGenericRepository<CouponSchedule> repoCouponSchedule, IGenericRepository<CustomerPortfolio> repoCustomerPortfolio,
            IBondCalculationService bondCalculationService, IDiscountCalculatorService discountCalculatorService, IWebHostEnvironment env, IHttpContextAccessor httpContextAccessor, IHttpHelper htppHelper, ILoginService loginService, ILogger<SecurityBookingService> logger, IGenericRepository<SubPortfolio> repoSubPortfolio,
            IGenericRepository<MarkToMarketInstrument> repoMtmInstrument, IGenericRepository<PortfolioCategory> repoGLMapping, IGenericRepository<SubAccount> repoSubAccount, IGenericRepository<SecurityValuationEodEntry> repoValuationEod)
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
            _loginService = loginService;
            _logger = logger;
            _repoSubPortfolio = repoSubPortfolio;
            _repoMtmInstrument = repoMtmInstrument;
            _repoGLMapping = repoGLMapping;
            _repoSubAccount = repoSubAccount;
            _repoValuationEod = repoValuationEod;
        }

        public async Task<AppResponse<Guid>> Add(NewBookingModel model, AppUser user, string token)
        {
            if (model.IsCasaInterestBearingCustomerTrade() && model.CustomerPortfolioId.HasValue)
            {
                // Only auto-populate when the caller has not already supplied a specific account.
                // This preserves an explicit override made by the Treasury Ops/Trader on the form.
                if (string.IsNullOrWhiteSpace(model.CustomerAccountNo))
                {
                    // Priority 1: the default account configured on the selected sub-account.
                    // This is the "To-Be" behaviour � the sub-account's AccountNumber drives the default.
                    if (model.SubAccountId.HasValue)
                    {
                        var subAccount = await _repoSubAccount.GetByIdAsync(model.SubAccountId.Value);
                        if (!string.IsNullOrWhiteSpace(subAccount?.AccountNumber))
                            model.CustomerAccountNo = subAccount.AccountNumber;
                    }

                    // Priority 2: portfolio-level account as fallback (supports sub-accounts that
                    // pre-date the AccountNumber field and have not yet been configured).
                    if (string.IsNullOrWhiteSpace(model.CustomerAccountNo))
                    {
                        var portfolio = await _repoCustomerPortfolio.GetByIdAsync(model.CustomerPortfolioId.Value);
                        if (!string.IsNullOrWhiteSpace(portfolio?.AccountNumber))
                            model.CustomerAccountNo = portfolio.AccountNumber;
                    }
                }

                if (!model.IsDraft && string.IsNullOrWhiteSpace(model.CustomerAccountNo))
                    throw new ValidationException(
                        "Account Number is required. No default account is configured on the selected sub-account or portfolio.");
            }

            if (model.IsDraft)
            {
                var draftresult = await SaveDraftRequest(null, model, RequestType.Create, "Purchase", user);

                return new AppResponse<Guid>(draftresult.data.Id, draftresult.message, null);
            }
            var result = await SaveRequest(model, RequestType.Create, "Purchase", user, token);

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
            var request = await _repoRequest.GetByIdAsync(bookingId);
            if (request is null)
                throw new ValidationException("Booking not found");

            if (request.RequestStatus == RequestStatus.Approved)
                throw new ValidationException("Cannot modify a request that has already been approved");

            model.RequestId = request.Id;

            if (request.SecurityBookingId.HasValue)
            {
                var booking = await _repo.GetByIdAsync(request.SecurityBookingId.Value);
                if (booking is null)
                    throw new ValidationException("Booking not found");

                if (model.IsDraft)
                {
                    var draftresult = await SaveDraftRequest(booking.Id, model, RequestType.Modify, "Modification", user);

                    return new AppResponse<Guid>(draftresult.data.Id, draftresult.message, null);
                }

                var result = await SaveEditRequest(booking, model, RequestType.Modify, "Modification", user);

                return new AppResponse<Guid>(result.data.Id, result.message, null);
            }

            if (model.IsDraft)
            {
                var draftresult = await SaveDraftRequest(null, model, RequestType.Create, "Purchase", user);

                return new AppResponse<Guid>(draftresult.data.Id, draftresult.message, null);
            }

            var result2 = await SaveRequest(model, RequestType.Create, "Purchase", user, null);

            return new AppResponse<Guid>(result2.data.Id, result2.message, null);
        }

        private void NormalizeBookingModel(NewBookingModel model)
        {
            model.Commission ??= 0;
            model.FMDQCharge ??= 0;
            model.SecAndFMDQCharge ??= 0; 
            model.CustodyFee ??= 0;
            model.DiscountRate ??= 0;
            model.Consideration ??= 0;
            model.Yield ??= 0;
            model.Tenor ??= 0;
            model.Rate ??= 0;
            model.HoldingPeriod ??= 0;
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
                        DayCountBasis = product.CountBasis,
                    }, isSystem: true).Data;

                    model.AccruedInterest = calc.AccruedInterest;
                    model.DirtyPrice = calc.DirtyPrice;
                    model.Yield = calc.YieldRate;
                    model.Consideration = calc.BondConsideration;

                }
            }

            if (model.RequestId is null)
                await AddSecurityBookingRequestAsync(request);
            else
                await _repoRequest.UpdateAsync(request);

            request.MetaInfo = JsonSerializer.Serialize(model, options);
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

        private static string GenerateSecurityBookingNumber()
        {
            lock (SecurityBookingNumberLock)
            {
                var nowUtc = DateTime.UtcNow;
                if (nowUtc <= _lastSecurityBookingNumberTimestampUtc)
                {
                    nowUtc = _lastSecurityBookingNumberTimestampUtc.AddMilliseconds(1);
                }

                _lastSecurityBookingNumberTimestampUtc = nowUtc;
                return "SBR-" + nowUtc.ToString("ddMMyyyyHHmmssfff");
            }
        }

        private async Task AddSecurityBookingRequestAsync(SecurityBookingRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.SecurityBookingNumber))
            {
                request.SecurityBookingNumber = GenerateSecurityBookingNumber();
            }

            await _repoRequest.AddAsync(request);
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

            if (model.SubPortfolioId.HasValue)
            {
                await ValidateSubPortfolioForTrade(model.SubPortfolioId.Value, model.ProductId);
            }

            BookingMapper.RequestMapping(model, requestType, actiontype, user, options, request);
            
            request.RequestStatus = RequestStatus.InReview;
            
            var description = "";

            SecurityBooking booking = new();
            booking.MapToBooking(model);

            if (request.Id == Guid.Empty)
                await AddSecurityBookingRequestAsync(request);
            else
                await _repoRequest.UpdateAsync(request);

            description = $"Booking {actiontype} submitted for {model.BookingType.ToString()} by {user.FullName}";

            request.MetaInfo = JsonSerializer.Serialize(model, options);
            await _repoRequest.UpdateAsync(request);

            await _activitylogService.AddLog(new() { Description = description, SecurityBookingId = null, SecurityBookingRequestId = request.Id });

            if (user.Is_Super.ToLower() == "true")
            {
                await _bookingRequestService.ApproveRequest(request.Id, user, token);
            }
            else
            {
                request.RequestStatus = RequestStatus.InReview;
            }

            return (true, "Request saved", request);
        }

        private async Task<List<AppResponse<Guid>>> BulkAdd(List<NewBookingModel> models, AppUser user, string token, Func<NewBookingModel, AppUser, string, Task<AppResponse<Guid>>> singleAddMethod)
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
                await AddSecurityBookingRequestAsync(request);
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
            var bookings = await _repo.GetAllAsync();
            await _repo.DeleteManyAsync(bookings.ToList());

            var transactions = await _repoSecurityTransaction.GetAllAsync();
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
                    DiscountRate = 15m,
                    CustomerAccount = "0098978259",
                    //Tenor = 0,
                    HoldingPeriod = 90,
                    ApplyCommission = "Y",
                    CommissionRate = 0.05M,
                    ApplyFmdqCharge = "Y",
                    ApplySECAndFmdqCharge = "N",
                    ApplyCustodyFee = "Y"
                }
            ];
        }

        public async Task<SoloTradeImportValidationSummary> ValidateSoloTradeImport(List<SoloTradeImportModel> models, string token)
        {
            var results = new List<SoloTradeImportResponseModel>();

            foreach (var model in models)
            {
                var response = new SoloTradeImportResponseModel
                {
                    SecurityCode = model.SecurityCode,
                    CustomerAccount = model.CustomerAccountNo,
                    TradeDirection = model.TradeDirection,
                    CounterParty = model.CounterParty,
                    CustomerPortfolioCode = model.CustomerPortfolioCode,
                    TradeDate = model.TradeDate,
                    ValueDate = model.ValueDate,
                    Depository = model.Depository,
                    FaceValue = model.FaceValue,
                    Price = model.Price,
                    DiscountRate = model.DiscountRate,
                    Status = true,
                    Errors = [],
                    HoldingPeriod = model.HoldingPeriod.Value,   
                    CommissionRate = model.CommissionRate,
                    ApplyCommission = model.ApplyCommission,
                    ApplyFmdqCharge = model.ApplyFmdqCharge,
                    ApplySECAndFmdqCharge = model.ApplySECAndFmdqCharge,
                    ApplyCustodyFee = model.ApplyCustodyFee,
                };

                if (model.TradeDate == DateOnly.MinValue)
                    response.Errors.Add("Trade date is required.");
                if (model.ValueDate == DateOnly.MinValue)
                    response.Errors.Add("Value date is required.");
                if (string.IsNullOrWhiteSpace(model.SecurityCode))
                    response.Errors.Add("Security Code is required.");
                if (string.IsNullOrWhiteSpace(model.CounterParty))
                    response.Errors.Add("Counter Party is required.");
                if (string.IsNullOrWhiteSpace(model.CustomerPortfolioCode))
                    response.Errors.Add("Customer Portfolio Code is required.");
                if (string.IsNullOrWhiteSpace(model.CustomerAccountNo))
                    response.Errors.Add("Customer Account is required.");
                if (ClassifyYN(model.ApplyCommission) is null)
                    response.Errors.Add("Apply Commission must be 'Y' or 'N'.");
                if (ClassifyYN(model.ApplyFmdqCharge) is null)
                    response.Errors.Add("Apply FMDQ Charge must be 'Y' or 'N'.");
                if (ClassifyYN(model.ApplySECAndFmdqCharge) is null)
                    response.Errors.Add("Apply SEC & FMDQ Charge must be 'Y' or 'N'.");
                if (ClassifyYN(model.ApplyCustodyFee) is null)
                    response.Errors.Add("Apply Custody Fee must be 'Y' or 'N'.");
                else
                {
                    if (!model.HoldingPeriod.HasValue)
                        response.Errors.Add("Holding Period is required.");
                }

                var productQuery = await _repoProduct.GetAllQueryable(x => x.SecurityCode.Trim().ToLower() == model.SecurityCode.Trim().ToLower());

                var product = productQuery.FirstOrDefault();

                if (product == null)
                    response.Errors.Add($"Security Code '{model.SecurityCode}' does not exist in Products");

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
                        InterestBearingInstrumentType = product.InterestBearingInstrumentType,
                        Tenor = (product.MaturityDate.ToDateTime(TimeOnly.MinValue) - model.ValueDate.ToDateTime(TimeOnly.MinValue)).Days
                    };

                    response.Tenor = (product.MaturityDate.ToDateTime(TimeOnly.MinValue) - model.ValueDate.ToDateTime(TimeOnly.MinValue)).Days;
                }

                if (!string.IsNullOrWhiteSpace(model.Depository))
                {
                    var validDepository = await ValidateDepositoryOrCounterPartyRecord(model.Depository, token);

                    if (validDepository is not null)
                        response.Depository = model.Depository;

                    else
                        response.Errors.Add($"Depository '{model.Depository}' does not exist");
                }

                if (!string.IsNullOrWhiteSpace(model.CounterParty))
                {
                    var validCounterParty = await ValidateDepositoryOrCounterPartyRecord(model.CounterParty, token);

                    if (validCounterParty is not null)
                    {
                        response.CounterParty = model.CounterParty;
                        response.CounterPartyId = validCounterParty.CounterPartyId;
                    }

                    else
                        response.Errors.Add($"Counter Party '{model.CounterParty}' does not exist");
                }

                if (!string.IsNullOrWhiteSpace(model.CustomerPortfolioCode))
                {
                    var customerPortfolio = await _repoCustomerPortfolio.GetBy(c =>
                                    c.PortfolioCode.Trim().ToLower() == model.CustomerPortfolioCode.Trim().ToLower() &&
                                    c.AccountNumber.Trim().ToLower() == model.CustomerAccountNo.Trim().ToLower()
                    );

                    if (customerPortfolio == null)
                        response.Errors.Add($"Customer Portfolio Code '{model.CustomerPortfolioCode}' or Account Number '{model.CustomerAccountNo}' does not match");
                }

                //Apply Commission
                if (ClassifyYN(model.ApplyCommission).Value)
                {
                    if (product.Commsission == Guid.Empty)
                        response.Errors.Add($"There is no configured commission Charge on product factory for Product {model.SecurityCode}");

                    else
                    {
                        decimal? commissionRate = model.CommissionRate;

                        if (commissionRate.HasValue)
                            await ApplyCommission_SoloTrade_Validate(response, product, token, commissionRate);

                        else
                            await ApplyCommission_SoloTrade_Validate(response, product, token, null);
                    }
                }

                //Apply FMDQ Charge
                if (ClassifyYN(model.ApplyFmdqCharge).Value)
                {
                    if (product.FmdqCharge == Guid.Empty || product.FmdqCharge is null)
                        response.Errors.Add($"There is no configured FMDQ Charge on product factory for Product {model.SecurityCode}");

                    else
                        await ApplyFmdqCharge_SoloTrade_Validate(response, product, token);
                }

                //Apply Sec And Fmdq Charge
                if (ClassifyYN(model.ApplySECAndFmdqCharge).Value)
                {
                    if (product.SecAndFmdqCharge == Guid.Empty || product.FmdqCharge is null)
                        response.Errors.Add($"There is no configured sec and Fmdq Charge on product factory for Product {model.SecurityCode}");

                    else
                        await ApplySecAndFmdqCharge_SoloTrade_Validate(response, product, token);
                }

                //Apply Custody Fee
                if (ClassifyYN(model.ApplyCustodyFee).Value && model.HoldingPeriod.HasValue)
                {
                    if (product.CustodyCharge == Guid.Empty || product.FmdqCharge is null)
                        response.Errors.Add($"There is no configured custody charge on product factory for Product {model.SecurityCode}");

                    else
                        await ApplyCustodyCharge_SoloTrade_Validate(response, product, token, model.HoldingPeriod.Value);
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

        public MemoryStream GenerateTPSTradeTemplateClosedXmlAsync()
        {
            var template = GetTPSTradeTemplateData();
            using var stream = new MemoryStream();
            var excelMapper = new ExcelMapper();
            excelMapper.Save(stream, template, "TPSTradeTemplate");
            stream.Position = 0;
            var fileBytes = stream.ToArray();
            return stream;
        }

        public List<TPSImportExcelModel> GetTPSTradeTemplateData()
        {
            return
            [
                new TPSImportExcelModel
                {
                    SerialNumber = "1",
                    GroupIdentifier = "Set1",
                    SecurityCode = "FGN Bond",
                    BuyCounterParty = "Buy CounerParty",
                    SellCounterParty = "Sell CounterParty",
                    CustomerPortfolioCode = "Portfolio123",
                    CustomerAccount = "0098978259",
                    TradeDate = DateOnly.FromDateTime(DateTime.Now),
                    ValueDate = DateOnly.FromDateTime(DateTime.Now),
                    FaceValue = 1000000,
                    BuyPrice = 1000,
                    SellPrice = 1230,
                    BuyDiscountRate = 123456,
                    SellDiscountRate = 1234,
                    CommissionRate = 0.05M,
                    ApplyCommission = "Y",
                    ApplyFmdqCharge = "Y",
                    ApplySECAndFmdqCharge = "N"
                }
            ];
        }

        public List<TPSImportModel> ReadTPSImportModelsAsync(IFormFile file)
        {
            var filstream = file.OpenReadStream();
            var mapper = new ExcelMapper(filstream);
            var items = mapper.Fetch<TPSImportExcelModel>();

            var models = new List<TPSImportModel>();
            models = [.. items.Select(x => new TPSImportModel()
            {
                SerialNumber = x.SerialNumber,
                GroupIdentifier = x.GroupIdentifier,
                SecurityCode = x.SecurityCode,
                BuyCounterParty = x.BuyCounterParty,
                SellCounterParty = x.SellCounterParty,
                CustomerPortfolioCode = x.CustomerPortfolioCode,
                TradeDate = x.TradeDate,
                ValueDate = x.ValueDate,
                FaceValue = x.FaceValue,
                BuyPrice = x.BuyPrice,
                SellPrice = x.SellPrice,
                BuyDiscountRate = x.BuyDiscountRate,
                SellDiscountRate = x.SellDiscountRate,
                CustomerAccount = x.CustomerAccount,
                IsDraft = true,
                ApplyCommission = x.ApplyCommission,
                ApplyFmdqCharge = x.ApplyFmdqCharge,
                ApplySecAndFmdqCharge = x.ApplySECAndFmdqCharge,
                CommissionRate = x.CommissionRate
            })];
            return models;
        }
     
        public async Task<TPSTradeImportValidationSummary> ValidateTPSTradeImport(List<TPSImportModel> models, string token)
        {
            var results = new List<TPSImportResponseModel>();

            foreach (var model in models)
            {
                var response = new TPSImportResponseModel
                {
                    GroupIdentifier = model.GroupIdentifier,
                    SecurityCode = model.SecurityCode,
                    CustomerPortfolioCode = model.CustomerPortfolioCode,
                    TradeDate = model.TradeDate,
                    ValueDate = model.ValueDate,
                    BuyCounterParty = model.BuyCounterParty,
                    SellCounterParty = model.SellCounterParty,
                    BuyPrice = model.BuyPrice,
                    SellPrice = model.SellPrice,
                    BuyDiscountRate = model.BuyDiscountRate,
                    SellDiscountRate = model.SellDiscountRate,
                    FaceValue = model.FaceValue,
                    Errors = new List<string>(),
                    CustomerAccount = model.CustomerAccount,
                    Status = true, // Default to true, will be updated on failure
                    CommissionRate = model.CommissionRate,
                    ApplyCommission = model.ApplyCommission,
                    ApplyFmdqCharge = model.ApplyFmdqCharge,
                    ApplySecAndFmdqCharge = model.ApplySecAndFmdqCharge
                };

                if (string.IsNullOrWhiteSpace(model.GroupIdentifier))
                    response.Errors.Add("Group Identifier is required for TPS Grouped Settlement.");

                if (model.TradeDate == DateOnly.MinValue)
                    response.Errors.Add("Trade date is required.");

                if (model.ValueDate == DateOnly.MinValue)
                    response.Errors.Add("Value date is required.");

                if (string.IsNullOrWhiteSpace(model.SecurityCode))
                    response.Errors.Add("security code is required.");

                if (string.IsNullOrWhiteSpace(model.FaceValue.ToString()))
                    response.Errors.Add("face value is required.");

                if (model.BuyPrice == null && model.SellPrice == null)
                {
                    response.Errors.Add("Buy price or sell price is required.");
                }

                if (string.IsNullOrWhiteSpace(model.CustomerAccount))
                    response.Errors.Add("customer account is required.");

                if (string.IsNullOrWhiteSpace(model.CustomerPortfolioCode))
                    response.Errors.Add("customer id is required.");

                if (ClassifyYN(model.ApplyCommission) is null)
                    response.Errors.Add("Apply Commission must be 'Y' or 'N'.");

                if (ClassifyYN(model.ApplyFmdqCharge) is null)
                    response.Errors.Add("Apply FMDQ Charge must be 'Y' or 'N'.");

                if (ClassifyYN(model.ApplySecAndFmdqCharge) is null)
                    response.Errors.Add("Apply SEC & FMDQ Charge must be 'Y' or 'N'.");

                var product = await _repoProduct.GetBy(x => x.SecurityCode == model.SecurityCode);

                if (product is null)
                    response.Errors.Add("Product not found.");

                else
                    MapProductToResponse(product, response, model);

                if (response.Errors.Count > 0)
                    response.Status = false;

                // Skip further processing if already invalid
                //if (!response.Status)
                //{
                //    results.Add(response);
                //    continue;
                //}

                if (ClassifyYN(model.ApplyCommission).Value)
                {
                    if (product.Commsission == Guid.Empty || product.FmdqCharge is null)
                        response.Errors.Add($"There is no configured commission Charge on product factory for Product {model.SecurityCode}");

                    else
                    {
                        decimal? commissionRate = model.CommissionRate;

                        if (commissionRate.HasValue)
                            await ApplyCommission_TPS_Validate(response, product, token, commissionRate);

                        else
                            await ApplyCommission_TPS_Validate(response, product, token, null);
                    }
                }

                if (ClassifyYN(model.ApplyFmdqCharge).Value)
                {
                    if (product.FmdqCharge == Guid.Empty || product.FmdqCharge is null)
                        response.Errors.Add($"There is no configured FMDQ Charge on product factory for Product {model.SecurityCode}");
                   
                    else
                        await ApplyFmdqCharge_TPS_Validate(response, product, token);
                }

                if (ClassifyYN(model.ApplySecAndFmdqCharge).Value)
                {
                    if (product.SecAndFmdqCharge == Guid.Empty || product.FmdqCharge is null)
                        response.Errors.Add($"There is no configured sec and Fmdq Charge on product factory for Product {model.SecurityCode}");

                    else
                        await ApplySecAndFmdqCharge_TPS_Validate(response, product, token);
                }

                // Consideration calculations
                CalculateConsiderations_TPS_Validation(response, product, response.Errors);

                // Net Settlement
                response.NetSettlement = (response.SellConsideration ?? 0) - (response.BuyConsideration ?? 0);

                // Map product details
                //MapProductToResponse(product, response, model);

                results.Add(response);
            }

            var groups = results
                .Where(r => r.Status && !string.IsNullOrWhiteSpace(r.GroupIdentifier))
                .GroupBy(r => new { r.CustomerPortfolioCode, r.GroupIdentifier })
                .ToList();

            foreach (var group in groups)
            {
                var groupRows = group.ToList();
                var groupKey = $"[{group.Key.CustomerPortfolioCode} | {group.Key.GroupIdentifier}]";
                
                // Get distinct values for the consistency checks
                var distinctAccounts = groupRows.Select(r => r.CustomerAccount).Distinct().ToList();
                var distinctCurrencies = groupRows.Select(r => r.Currency).Distinct().ToList();

                // 1. EC4 (Inconsistent Customer Accounts) & EH3
                if (distinctAccounts.Count > 1)
                {
                    var errorMessage = $"Inconsistent customer account within group {groupKey}. All rows in this group must have the same Customer Account.";
                    ApplyGroupFailure(groupRows, errorMessage);
                    continue; 
                }
                
                // 3. EC13 (Mixed Currency)
                if (distinctCurrencies.Count > 1)
                {
                    var errorMessage = $"All trades in a group must use the same currency. Conflicting currencies found in group {groupKey}.";
                    ApplyGroupFailure(groupRows, errorMessage);
                    continue;
                }
            }

            return new TPSTradeImportValidationSummary
            {
                Total = results.Count,
                Successful = results.Count(x => x.Status),
                Failed = results.Count(x => !x.Status),
                Results = results
            };
        }

        //Helper method to mark all rows in a group as failed with the specified error message.
        private void ApplyGroupFailure(List<TPSImportResponseModel> groupRows, string errorMessage)
        {
            foreach (var row in groupRows)
            {
                // Set status to failed and append the error message.
                if (row.Status)
                {
                    row.Status = false;
                }
                if (!row.Errors.Contains(errorMessage))
                {
                    row.Errors.Add(errorMessage);
                }
            }
        }

        private bool? ClassifyYN(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null; // Not provided

            var trimmed = value.Trim().ToUpper();

            return trimmed switch
            {
                "Y" => true,
                "N" => false,
                _ => null // Something else
            };
        }

        private static bool AreEqual(decimal? val1, decimal? val2, decimal tolerance = 0.01m)
        {
            if (!val1.HasValue || !val2.HasValue) return false;
            return Math.Abs(val1.Value - val2.Value) <= tolerance;
        }

        private void MapProductToResponse(Product product, TPSImportResponseModel response, TPSImportModel model)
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
            response.ProductId = product.Id;
            //response.SecAndFmdqCharge = product.SecAndFmdqCharge;
            response.Tenor = (product.MaturityDate.ToDateTime(TimeOnly.MinValue) - model.ValueDate.ToDateTime(TimeOnly.MinValue)).Days;
            response.Status = true;
        }      
               

        private void CalculateConsiderations_TPS(NewBookingModel model, Product product, List<string> errors)
        {
            if (product.ProductType == ProductType.InterestBearing)
            {
                if (model.BuyPrice == null && model.SellPrice == null)
                {
                    errors.Add($"Price Rating are required for this instrument '{product.SecurityName}'.");
                    return;
                }

                if (model.BuyPrice.HasValue && model.BuyPrice > 0)
                {
                    var buy = _bondCalculationService.AllBondCalc(new CalcInvestmentBondModel
                    {
                        FaceValue = model.FaceValue!.Value,
                        ValueDate = model.ValueDate,
                        MaturityDate = product.MaturityDate,
                        CouponRate = product.CouponRate,
                        CleanPrice = model.BuyPrice,
                        Interval = product.CouponFrequency,
                        DayCountBasis = product.CountBasis
                    }, isSystem: true);

                    model.BuyConsideration = buy.Data.BondConsideration;
                }

                if (model.SellPrice.HasValue && model.SellPrice > 0)
                {
                    var sell = _bondCalculationService.AllBondCalc(new CalcInvestmentBondModel
                    {
                        FaceValue = model.FaceValue!.Value,
                        ValueDate = model.ValueDate,
                        MaturityDate = product.MaturityDate,
                        CouponRate = product.CouponRate,
                        CleanPrice = model.SellPrice,
                        Interval = product.CouponFrequency,
                        DayCountBasis = product.CountBasis
                    }, isSystem: true);

                    model.SellConsideration = sell.Data.BondConsideration;
                }
            }
            else if (product.ProductType == ProductType.NonInterestBearing)
            {
                if (model.BuyDiscountRate == null && model.SellDiscountRate == null)
                {
                    errors.Add($"Discount Rate is required for Discount instrument '{product.SecurityName}'.");
                    return;
                }

                if (model.SellDiscountRate.HasValue)
                {
                    var sell = _discountCalculatorService.All_PN_Calculation(new DiscountCalcPNModel
                    {
                        FaceValue = model.FaceValue,
                        ValueDate = model.ValueDate!.Value,
                        MaturityDate = product.MaturityDate,
                        DiscountRate = model.SellDiscountRate.Value,
                        Basis = product.CountBasis
                    });

                    model.SellConsideration = sell.Data.TotalConsideration;
                    model.SellYield = sell.Data.TrueYieldPercent;
                }

                if (model.BuyDiscountRate.HasValue)
                {
                    var buy = _discountCalculatorService.All_PN_Calculation(new DiscountCalcPNModel
                    {
                        FaceValue = model.FaceValue,
                        ValueDate = model.ValueDate!.Value,
                        MaturityDate = product.MaturityDate,
                        DiscountRate = model.BuyDiscountRate.Value,
                        Basis = product.CountBasis
                    });

                    model.BuyConsideration = buy.Data.TotalConsideration;
                    model.BuyYield = buy.Data.TrueYieldPercent;
                }
            }
        }

        public async Task<CustomerRecord> ValidateDepositoryOrCounterPartyRecord(string customerName, string token)
        {
            if (string.IsNullOrWhiteSpace(customerName))
                throw new ValidationException("Customer name is required");

            try
            {
                var custBaseUrl = Environment.GetEnvironmentVariable(EnvNames.TreasuryTrade)
                    ?? throw new ValidationException($"Missing environment variable: {EnvNames.TreasuryTrade}");

                var custUrl = $"{custBaseUrl}/v1/customer-record/records?customerName={Uri.EscapeDataString(customerName)}&page=1&size=10&viewScope=createdSystemWide&recordState=Approved";
                var customerData = await _htppHelper.GetData<CustomerRecordResponse>(
                    custUrl,
                    token,
                    nameof(ValidateDepositoryOrCounterPartyRecord)
                );

                return customerData?.Data?.CustomerRecordRecords?.FirstOrDefault();
            }
            catch (Exception ex)
            {
                var errorMessage = $"Failed to retrieve customer record for '{customerName}'. {ex.Message}";
                if (ex is ValidationException)
                    throw;
                throw new ValidationException(errorMessage, ex);
            }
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
                    if (string.IsNullOrWhiteSpace(model.SecurityCode))
                    {
                        errors.Add("Security Code is required");
                        continue;
                    }

                    // Get product, counterparty, depository, customer portfolio
                    var product = await GetProduct(model.SecurityCode, errors);
                    if (product == null) continue;

                    var counterParty = await ValidateDepositoryOrCounterPartyRecord(model.CounterParty, token);
                    if (counterParty == null)
                    {
                        errors.Add($"Counter Party not found for trade {model.CounterParty}");
                        continue;
                    }

                    var depository = await ValidateDepositoryOrCounterPartyRecord(model.Depository, token);
                    if (depository == null)
                    {
                        errors.Add($"Depository not found for trade {model.Depository}");
                        continue;
                    }

                    var customerPortfolio = await GetCustomerPortfolio(model.CustomerPortfolioCode, errors);
                    if (customerPortfolio == null) continue;

                    // Calculate instrument values
                    var newBookingModel = await BuildBookingModel(model, product, errors);
                    if (newBookingModel == null) continue;

                    //Apply Commission
                    if (ClassifyYN(model.ApplyCommission).Value)
                    {
                        decimal? commissionRate = model.CommissionRate;

                        if (commissionRate.HasValue)
                            await ComputeCommission(newBookingModel, product, token, commissionRate);

                        else
                            await ComputeCommission(newBookingModel, product, token, null);
                    }

                    //Apply FMDQ Charge
                    if (ClassifyYN(model.ApplyFmdqCharge).Value)
                        await ComputeFmdq(newBookingModel, product, token);

                    //Apply Sec And Fmdq Charge
                    if (ClassifyYN(model.ApplySECAndFmdqCharge).Value)
                        await ComputeSecAndFmdq(newBookingModel, product, token);

                    //Apply Custody Fee
                    if (ClassifyYN(model.ApplyCustodyFee).Value && model.HoldingPeriod.HasValue)
                        await ComputeCustodyFee(newBookingModel, product, token, model.HoldingPeriod.Value);

                    // Fill booking model metadata
                    PopulateBookingMetadata(newBookingModel, model, product, counterParty, customerPortfolio, bulkUploadId, responses.Count);

                    // Save booking
                    var result = newBookingModel.IsDraft
                        ? await SaveDraftRequest(null, newBookingModel, RequestType.Create, "Purchase", user)
                        : await SaveRequest(newBookingModel, RequestType.Create, "Purchase", user, token);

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

        public async Task<AppResponse<BulkUploadResponseModel>> AddTPSTradeBulk(List<TPSImportResponseModel> models, AppUser user, string token)
        {
            var processedIds = new List<Guid>();
            var errors = new List<string>();
            var bulkUploadId = Guid.NewGuid();
            var totalCount = models.Count;
            var processedBookingModels = new List<SecurityBookingRequest>();
            var securityBookings = new List<SecurityBooking>();

            var newBookingModels = models.Select((m, index) => new NewBookingModel
            {
                GroupIdentifier = m.GroupIdentifier,
                TradeDate = m.TradeDate,
                ValueDate = m.ValueDate,
                FaceValue = m.FaceValue,
                BookingTransactionType = BookingTransactionType.Settlement,
                BuyCounterParty = m.BuyCounterParty,
                SellCounterParty = m.SellCounterParty,
                BuyPrice = m.BuyPrice,
                SellPrice = m.SellPrice,
                IsDraft = m.IsDraft,
                SecurityCode = m.SecurityCode?.Trim(),
                Tenor = m.Tenor,
                SellDiscountRate = m.SellDiscountRate,
                BuyDiscountRate = m.BuyDiscountRate,
                BulkUploadId = bulkUploadId,
                CustomerPortfolioCode = m.CustomerPortfolioCode,
                CustomerAccountNo = m.CustomerAccount,
                BulkUploadSequence = index + 1,
                BulkUploadTotalCount = totalCount,
                CommissionRate = m.CommissionRate,
                ApplyCommission = m.ApplyCommission,
                ApplyFmdqCharge = m.ApplyFmdqCharge,
                ApplySecAndFmdqCharge = m.ApplySecAndFmdqCharge,
                NetSettlement = m.NetSettlement,
            }).ToList();

            var securityCodes = newBookingModels
                .Where(x => !string.IsNullOrWhiteSpace(x.SecurityCode))
                .Select(x => x.SecurityCode)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var products = await _repoProduct.GetAllQueryable(p => securityCodes.Contains(p.SecurityCode));
            // SecurityCode is indexed but not unique, so a duplicate product record would otherwise
            // crash ToDictionary here. Prefer the Active one when duplicates exist, then the most
            // recently updated.
            var productMap = products
                .GroupBy(p => p.SecurityCode.Trim().ToLower())
                .ToDictionary(g => g.Key, g => g
                    .OrderByDescending(p => p.State == ProductState.Active)
                    .ThenByDescending(p => p.Updated_At)
                    .First());

            var customerPortfolios = newBookingModels
                .Where(x => !string.IsNullOrWhiteSpace(x.CustomerPortfolioCode))
                .Select(x => x.CustomerPortfolioCode)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var portfolioQuery = await _repoCustomerPortfolio.GetAllQueryable(x => customerPortfolios.Contains(x.PortfolioCode));
            var portfoliosMap = portfolioQuery.ToDictionary(p => p.PortfolioCode.Trim().ToLower(), p => p);

            foreach (var model in newBookingModels)
            {
                try
                {
                    // product validation
                    var key = model.SecurityCode?.Trim().ToLower();
                    if (string.IsNullOrEmpty(key) || !productMap.TryGetValue(key, out var product))
                    {
                        errors.Add($"Product not found for Security Code '{model.SecurityCode ?? "N/A"}'.");
                        continue;
                    }

                    // portfolio validation
                    var portfolioKey = model.CustomerPortfolioCode?.Trim().ToLower();
                    if (string.IsNullOrEmpty(portfolioKey) || !portfoliosMap.TryGetValue(portfolioKey, out var portfolio))
                    {
                        errors.Add($"Customer Portfolio not found for Portfolio Code '{model.CustomerPortfolioCode ?? "N/A"}'.");
                        continue;
                    }

                    model.ProductId = product.Id;
                    model.ProductType = product.ProductType;
                    model.CustomerPortfolioId = portfolio.Id;
                    model.CustomerAccountNo ??= portfolio.AccountNumber;

                    // Apply charges/commissions safely
                    if (ClassifyYN(model.ApplyCommission).Value)
                        await ComputeCommission(model, product, token, model.CommissionRate);

                    if (ClassifyYN(model.ApplyFmdqCharge).Value)
                        await ComputeFmdq(model, product, token);

                    if (ClassifyYN(model.ApplySecAndFmdqCharge).Value)
                        await ComputeSecAndFmdq(model, product, token);

                    CalculateConsiderations_TPS(model, product, errors);

                    var (status, message, savedRequest) = model.IsDraft
                        ? await SaveDraftRequest(null, model, RequestType.Create, "Purchase", user)
                        : await SaveBulkRequest(model, RequestType.Create, "Purchase", user, token);

                    if (status && !model.IsDraft && savedRequest != null)
                    {
                        processedIds.Add(savedRequest.Id);
                        processedBookingModels.Add(savedRequest);
                    }
                    else if (!status)
                    {
                        errors.Add($"Failed to save trade for customer '{portfolio.PortfolioCode}' - {message}");
                    }
                }
                catch (Exception ex)
                {
                    errors.Add($"Unexpected error processing record (SecurityCode: {model.SecurityCode}): {ex.Message}");
                }
            }

            // APPROVE PROCESSED BOOKINGS (if user has super privileges)
            if (!string.IsNullOrWhiteSpace(user.Is_Super) && user.Is_Super.ToLower() == "true")
            {
                foreach (var request in processedBookingModels)
                {
                    try
                    {
                        var booking = await _bookingRequestService.HandleBulkTPSBookingApproval(request, products.ToList(), user, token);
                        if (booking != null)
                            securityBookings.Add(booking);
                    }
                    catch (Exception ex)
                    {
                        errors.Add($"Approval failed for RequestId={request.Id}: {ex.Message}");
                    }
                }
            }

            // POST TRANSACTION: group and post all approved bookings in one shot
            (string msg, string errorMsg) = await _bookingRequestService.PostApprovedTPSSettlements(securityBookings, products.ToList(), portfolioQuery.ToList(), user, token);

            if (!string.IsNullOrEmpty(errorMsg))
                errors.Add(errorMsg);

            var errorMessage = errors.Any()
                ? $"Processed {processedIds.Count} records with {errors.Count} errors."
                : $"Successfully processed {processedIds.Count} records.";

            var responseModel = new BulkUploadResponseModel
            {
                BulkUploadId = bulkUploadId,
                RequestIds = processedIds,
                TotalProcessed = newBookingModels.Count,
                SuccessfulCount = processedIds.Count,
                FailedCount = errors.Count,
                Message = errorMessage,
                Errors = errors.Any() ? string.Join("; ", errors) : null
            };

            return new AppResponse<BulkUploadResponseModel>(
                responseModel,
                errorMessage,
                errors.Any() ? string.Join("; ", errors) : null
            );
        }

        #region Helper Methods

        private async Task<Product> GetProduct(string securityCode, List<string> errors)
        {
            var productQuery = await _repoProduct.GetAllQueryable(x => x.SecurityCode.Trim().ToLower() == securityCode.Trim().ToLower());
            var product = productQuery.FirstOrDefault();
            if (product == null)
                errors.Add($"Product not found for trade {securityCode}");
            return product;
        }

        private async Task<CustomerPortfolio> GetCustomerPortfolio(string portfolioCode, List<string> errors)
        {
            var portfolioQuery = await _repoCustomerPortfolio.GetAllQueryable(x => x.PortfolioCode.Trim().ToLower() == portfolioCode.Trim().ToLower());
            var portfolio = portfolioQuery.FirstOrDefault();
            if (portfolio == null)
                errors.Add($"Customer Portfolio not found for trade {portfolioCode}");
            return portfolio;
        }

        private async Task<NewBookingModel> BuildBookingModel(SoloTradeImportModel model, Product product, List<string> errors)
        {
            var booking = new NewBookingModel
            {
                FaceValue = model.FaceValue,
                ValueDate = model.ValueDate,
                Price = model.Price,
                DiscountRate = model.DiscountRate,
                Tenor = model.Tenor
            };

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

                    var bondResponse = _bondCalculationService.AllBondCalc(bondCalcModel, isSystem: true);
                    if (bondResponse.Succeeded && bondResponse.Data != null)
                    {
                        booking.DirtyPrice = bondResponse.Data.DirtyPrice;
                        booking.AccruedInterest = bondResponse.Data.AccruedInterest;
                        booking.BookValue = bondResponse.Data.CleanValue;
                        booking.Premium = bondResponse.Data.Premium;       
                        booking.Discount = bondResponse.Data.Discount;     
                        booking.Consideration = bondResponse.Data.BondConsideration;
                        booking.Yield = bondResponse.Data.YieldRate;
                    }
                    else
                    {
                        errors.Add($"Failed to calculate bond values for interest-bearing instrument {product.SecurityName}");
                        return null;
                    }
                }
                else
                {
                    if (booking.DiscountRate == null)
                    {
                        errors.Add($"Discount Rate is required for Discount instrument {product.SecurityName}");
                        return null;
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
                        booking.DiscountValue = discountResponse.Data.DiscountValue;
                        booking.Consideration = discountResponse.Data.TotalConsideration;
                        booking.Yield = discountResponse.Data.TrueYield;
                    }
                    else
                    {
                        errors.Add($"Failed to calculate discount values for discount instrument {product.SecurityName} in the All_PN_Calculation method");
                        return null;
                    }
                }

                return booking;
            }
            catch(Exception ex)
            {
                errors.Add($"Error calculating values for instrument {product.SecurityName} | {ex.Message}");
                return null;
            }
        }        

        private void PopulateBookingMetadata(NewBookingModel booking, SoloTradeImportModel model, Product product, CustomerRecord counterParty, CustomerPortfolio portfolio, Guid bulkUploadId, int sequence)
        {
            booking.ProductId = product.Id;
            booking.TradeDate = model.TradeDate;
            booking.BookingTransactionType = BookingTransactionType.SoloTrade;
            booking.ProductType = product.ProductType;
            booking.CounterPartyId = counterParty?.CounterPartyId;
            booking.CustomerPortfolioId = portfolio.Id;
            booking.Depository = model.Depository;
            booking.SubAccountId = null;
            booking.IsDraft = model.IsDraft;
            booking.TradeDirection = model.TradeDirection;
            booking.SecurityCode = model.SecurityCode;
            booking.CustomerPortfolioCode = model.CustomerPortfolioCode;
            booking.CounterParty = model.CounterParty;
            booking.BulkUploadId = bulkUploadId;
            booking.BulkUploadSequence = sequence + 1;
            booking.BulkUploadTotalCount = sequence + 1;
            booking.CustomerAccountNo = model.CustomerAccountNo;
            booking.CounterPartyName = counterParty.CustomerName;
            booking.ApplyCommission = model.ApplyCommission;
            booking.ApplyCustodyFee = model.ApplyCustodyFee;
            booking.ApplyFmdqCharge = model.ApplyFmdqCharge;
            booking.ApplySecAndFmdqCharge = model.ApplySECAndFmdqCharge;
            booking.HoldingPeriod = model.HoldingPeriod;
        }

        //private decimal CalculateCommission(decimal fv, int tenor, decimal commissionRatePercent, CountBasis countBasis)
        //{
        //    decimal commissionRateDecimal = commissionRatePercent / 100m; // convert from % to decimal

        //    decimal countBasisValue = 0;

        //    switch (countBasis)
        //    {
        //        case CountBasis.Actual_Actual:
        //            countBasisValue = DateTime.IsLeapYear(DateTime.UtcNow.Year) ? 366m : 365;
        //            break;
        //        case CountBasis.Actual_360:
        //        case CountBasis.Thirty_360:
        //            countBasisValue = 360m;
        //            break;
        //        case CountBasis.Actual_365:
        //            countBasisValue = 365m;
        //            break;
        //        default:
        //            countBasisValue = 365m;
        //            break;
        //    }

        //    return commissionRateDecimal * fv * tenor / countBasisValue;
        //}

        private decimal CalculateCommission(decimal fv, int tenor, decimal commissionRatePercent, Product product)
        {
            decimal commissionRateDecimal = commissionRatePercent / 100m;

            if (product.ProductType == ProductType.InterestBearing)
                return commissionRateDecimal * fv;

            decimal countBasisValue = product.CountBasis switch
            {
                // Actual/Actual: base the day count on the INSTRUMENT's own period (its maturity year), not
                // the wall-clock year — otherwise the same instrument's charge changes with when it's computed.
                CountBasis.Actual_Actual => DateTime.IsLeapYear(product.MaturityDate.Year) ? 366m : 365m,
                CountBasis.Actual_360 or CountBasis.Thirty_360 => 360m,
                CountBasis.Actual_365 => 365m,
                _ => 365m
            };

            return commissionRateDecimal * fv * tenor / countBasisValue;
        }

        private decimal CalculateCustodyCharge(decimal fv, int holdingPeriod, decimal chargeRate, Product product)
        {
            decimal chargeRateDecimal = chargeRate / 100m;

            decimal countBasisValue = product.CountBasis switch
            {
                // Actual/Actual: base the day count on the INSTRUMENT's own period (its maturity year), not
                // the wall-clock year — otherwise the same instrument's charge changes with when it's computed.
                CountBasis.Actual_Actual => DateTime.IsLeapYear(product.MaturityDate.Year) ? 366m : 365m,
                CountBasis.Actual_360 or CountBasis.Thirty_360 => 360m,
                CountBasis.Actual_365 => 365m,
                _ => 365m
            };

            return (chargeRateDecimal * fv * holdingPeriod) / countBasisValue;
        }

        private decimal CalculateFmdqCharge(decimal fv, decimal fmdq)
        {
            decimal fmdqRateDecimal = fmdq / 100m;
            return fmdqRateDecimal * fv;
        }

        private decimal CalculateSecAndFmdqCharge(decimal fv, decimal secAndFmdq)
        {
            decimal secAndfmdqValue = secAndFmdq / 100m;
            return secAndfmdqValue * fv;
        }

        private async Task ComputeCustodyFee(NewBookingModel booking, Product product, string token, int holdingPeriod)
        {
            decimal custodyRate = (await _bookingRequestService.FetchChargesAndCommissionInfo(product.CustodyCharge.Value, token)).Charge;
            booking.CustodyCharge = CalculateCustodyCharge(booking.FaceValue.Value, holdingPeriod, custodyRate, product);
        }

        private async Task ComputeCommission(NewBookingModel booking, Product product, string token, decimal? commissionRate)
        {
            var tenor =  (product.MaturityDate.ToDateTime(TimeOnly.MinValue) - booking.ValueDate.Value.ToDateTime(TimeOnly.MinValue)).Days;

            decimal rateToUse = commissionRate ?? (await _bookingRequestService.FetchChargesAndCommissionInfo(product.Commsission, token)).Charge;

            booking.Commission = CalculateCommission(booking.FaceValue.Value, tenor, rateToUse, product);
        }

        private async Task ComputeFmdq(NewBookingModel booking, Product product, string token)
        {
            var fmdq = await _bookingRequestService.FetchChargesAndCommissionInfo(product.FmdqCharge.Value, token);
            booking.FMDQCharge = CalculateFmdqCharge(booking.FaceValue.Value, fmdq.Charge);
        }

        private async Task ComputeSecAndFmdq(NewBookingModel booking, Product product, string token)
        {
            var secAndFmdq = await _bookingRequestService.FetchChargesAndCommissionInfo(product.SecAndFmdqCharge, token);
            booking.SecAndFMDQCharge = CalculateSecAndFmdqCharge(booking.FaceValue.Value, secAndFmdq.Charge);
        }

        private async Task ComputeCustodyFee(NewBookingModel booking, Product product, string token)
        {
            var secAndFmdq = await _bookingRequestService.FetchChargesAndCommissionInfo(product.SecAndFmdqCharge, token);
            booking.SecAndFMDQCharge = CalculateSecAndFmdqCharge(booking.FaceValue.Value, secAndFmdq.Charge);
        }

        private async Task ApplyCommission_TPS_Validate(TPSImportResponseModel tpsImportModel, Product product, string token, decimal? commissionRate)
        {
            var tenor = (product.MaturityDate.ToDateTime(TimeOnly.MinValue) - tpsImportModel.ValueDate.ToDateTime(TimeOnly.MinValue)).Days;
           
            decimal rateToUse = commissionRate ?? (await _bookingRequestService.FetchChargesAndCommissionInfo(product.Commsission, token)).Charge;

            tpsImportModel.Commission = CalculateCommission(tpsImportModel.FaceValue, tenor, rateToUse, product);
        }
        private async Task ApplyFmdqCharge_TPS_Validate(TPSImportResponseModel tpsImportModel, Product product, string token)
        {
            var fmdq = await _bookingRequestService.FetchChargesAndCommissionInfo(product.FmdqCharge.Value, token);
            tpsImportModel.FMDQCharge = (fmdq.Charge / 100.0m) * tpsImportModel.FaceValue;
        }
        private async Task ApplySecAndFmdqCharge_TPS_Validate(TPSImportResponseModel tpsImportModel, Product product, string token)
        {
            var fmdqAndSec = await _bookingRequestService.FetchChargesAndCommissionInfo(product.SecAndFmdqCharge, token);
            tpsImportModel.SecAndFmdqCharge = (fmdqAndSec.Charge / 100.0m) * tpsImportModel.FaceValue;
        }

        private async Task ApplyCommission_SoloTrade_Validate(SoloTradeImportResponseModel soloTradeImportModel, Product product, string token, decimal? commissionRate)
        {
            var tenor = (product.MaturityDate.ToDateTime(TimeOnly.MinValue) - soloTradeImportModel.ValueDate.ToDateTime(TimeOnly.MinValue)).Days;

            decimal rateToUse = commissionRate ?? (await _bookingRequestService.FetchChargesAndCommissionInfo(product.Commsission, token)).Charge;

            soloTradeImportModel.Commission = CalculateCommission(soloTradeImportModel.FaceValue, tenor, rateToUse, product);
        }
        private async Task ApplyCustodyCharge_SoloTrade_Validate(SoloTradeImportResponseModel soloTradeImportModel, Product product, string token, decimal? commissionRate)
        {
            decimal custodyRate = (await _bookingRequestService.FetchChargesAndCommissionInfo(product.CustodyCharge.Value, token)).Charge;

            soloTradeImportModel.CustodyCharge = CalculateCustodyCharge(soloTradeImportModel.FaceValue, soloTradeImportModel.HoldingPeriod, custodyRate, product);
        }
        private async Task ApplyFmdqCharge_SoloTrade_Validate(SoloTradeImportResponseModel soloTradeImportModel, Product product, string token)
        {
            var fmdq = await _bookingRequestService.FetchChargesAndCommissionInfo(product.FmdqCharge.Value, token);
            soloTradeImportModel.FMDQCharge = (fmdq.Charge / 100.0m) * soloTradeImportModel.FaceValue;
        }
        private async Task ApplySecAndFmdqCharge_SoloTrade_Validate(SoloTradeImportResponseModel soloTradeImportModel, Product product, string token)
        {
            var fmdqAndSec = await _bookingRequestService.FetchChargesAndCommissionInfo(product.SecAndFmdqCharge, token);
            soloTradeImportModel.SecAndFmdqCharge = (fmdqAndSec.Charge / 100.0m) * soloTradeImportModel.FaceValue;
        }

        private void CalculateConsiderations_TPS_Validation(TPSImportResponseModel model, Product product, List<string> errors)
        {
            if (product.ProductType == ProductType.InterestBearing)
            {
                if (model.BuyPrice == null && model.SellPrice == null)
                {
                    errors.Add($"Price Rating are required for this instrument '{product.SecurityName}'.");
                    return;
                }

                if (model.BuyPrice.HasValue && model.BuyPrice > 0)
                {
                    var buy = _bondCalculationService.AllBondCalc(new CalcInvestmentBondModel
                    {
                        FaceValue = model.FaceValue,
                        ValueDate = model.ValueDate,
                        MaturityDate = product.MaturityDate,
                        CouponRate = product.CouponRate,
                        CleanPrice = model.BuyPrice,
                        Interval = product.CouponFrequency,
                        DayCountBasis = product.CountBasis
                    }, isSystem: true);

                    model.BuyConsideration = buy.Data.BondConsideration;
                }

                if (model.SellPrice.HasValue && model.SellPrice > 0)
                {
                    var sell = _bondCalculationService.AllBondCalc(new CalcInvestmentBondModel
                    {
                        FaceValue = model.FaceValue,
                        ValueDate = model.ValueDate,
                        MaturityDate = product.MaturityDate,
                        CouponRate = product.CouponRate,
                        CleanPrice = model.SellPrice,
                        Interval = product.CouponFrequency,
                        DayCountBasis = product.CountBasis
                    }, isSystem: true);

                    model.SellConsideration = sell.Data.BondConsideration;
                }
            }
            else if (product.ProductType == ProductType.NonInterestBearing)
            {
                if (model.BuyDiscountRate == null && model.SellDiscountRate == null)
                {
                    errors.Add($"Discount Rate is required for Discount instrument '{product.SecurityName}'.");
                    return;
                }

                if (model.SellDiscountRate.HasValue)
                {
                    var sell = _discountCalculatorService.All_PN_Calculation(new DiscountCalcPNModel
                    {
                        FaceValue = model.FaceValue,
                        ValueDate = model.ValueDate,
                        MaturityDate = product.MaturityDate,
                        DiscountRate = model.SellDiscountRate.Value,
                        Basis = product.CountBasis
                    });

                    model.SellConsideration = sell.Data.TotalConsideration;
                    model.SellYield = sell.Data.TrueYieldPercent;
                }

                if (model.BuyDiscountRate.HasValue)
                {
                    var buy = _discountCalculatorService.All_PN_Calculation(new DiscountCalcPNModel
                    {
                        FaceValue = model.FaceValue,
                        ValueDate = model.ValueDate,
                        MaturityDate = product.MaturityDate,
                        DiscountRate = model.BuyDiscountRate.Value,
                        Basis = product.CountBasis
                    });

                    model.BuyConsideration = buy.Data.TotalConsideration;
                    model.BuyYield = buy.Data.TrueYieldPercent;
                }
            }
        }
        private async Task<(bool status, string message, SecurityBookingRequest data)> SaveBulkRequest(NewBookingModel model, RequestType requestType, string actiontype, AppUser user, string token)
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

            if (model.SubPortfolioId.HasValue)
            {
                await ValidateSubPortfolioForTrade(model.SubPortfolioId.Value, model.ProductId);
            }

            BookingMapper.RequestMapping(model, requestType, actiontype, user, options, request);

            request.RequestStatus = RequestStatus.InReview;

            var description = "";

            SecurityBooking booking = new();
            booking.MapToBooking(model);

            if (request.Id == Guid.Empty)
                await AddSecurityBookingRequestAsync(request);
            else
                await _repoRequest.UpdateAsync(request);
         
           description = $"Booking creation request submitted for {booking.BookingType.ToString()} by {user.FullName}";
           await _activitylogService.AddLog(new() { Description = description, SecurityBookingId = null, SecurityBookingRequestId = request.Id });
            

            return (true, "Request saved", request);
        }

        private async Task ValidateSubPortfolioForTrade(Guid subPortfolioId, Guid? productId)
        {
            var subPortfolio = await _repoSubPortfolio.GetByIdAsync(subPortfolioId);
            if (subPortfolio == null || subPortfolio.Deleted)
            {
                throw new ValidationException("Sub-portfolio not found");
            }

            if (subPortfolio.Status == SubPortfolioStatus.Inactive)
            {
                throw new ValidationException($"Cannot book trade into inactive sub-portfolio '{subPortfolio.SubPortfolioCode}'. Sub-portfolio must be Active to accept new trades.");
            }

            if (productId.HasValue)
            {
                var product = await _repoProduct.GetByIdAsync(productId.Value);
                if (product != null)
                {
                    if (!string.Equals(product.Currency?.Trim(), subPortfolio.SubPortfolioCurrency?.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        throw new ValidationException(
                            $"Currency mismatch: Instrument currency '{product.Currency}' does not match sub-portfolio currency '{subPortfolio.SubPortfolioCurrency}'. " +
                            $"Instrument.Currency must equal SubPortfolio.Currency to book this trade.");
                    }
                }
            }
        }

        /// <summary>
        /// Gets aggregated portfolio position for a specific sub-portfolio and instrument
        /// </summary>
        /// <param name="subPortfolioId">Sub-portfolio GUID</param>
        /// <param name="productId">Product/Instrument GUID</param>
        /// <returns>Aggregated portfolio position with WAC</returns>
        public async Task<AppResponse<PortfolioPositionModel>> GetPortfolioPosition(Guid subPortfolioId, Guid productId)
        {
            // Get all buy trades for this sub-portfolio and instrument
            var bookingsQuery = await _repo.GetAllQueryable(b =>
                b.SubPortfolioId == subPortfolioId &&
                b.ProductId == productId &&
                b.BookingTransactionType == BookingTransactionType.Buy &&
                b.Deleted == false);

            var bookings = bookingsQuery.ToList();

            if (!bookings.Any())
            {
                return new AppResponse<PortfolioPositionModel>(null, "No bookings found");
            }

            var position = new PortfolioPositionModel
            {
                SubPortfolioId = subPortfolioId,
                ProductId = productId,
                ProductName = bookings.First().SecurityName,
                TotalFaceValue = bookings.Sum(b => b.FaceValue),
                TotalBookValue = bookings.Sum(b => b.BookValue),
                TotalPremiumRemaining = bookings.Sum(b => b.Premium),
                TotalDiscountRemaining = bookings.Sum(b => b.Discount),
            };

            // Calculate Weighted Average Cost (WAC)
            if (position.TotalFaceValue > 0)
            {
                position.WAC = Math.Round(
                    (position.TotalBookValue / position.TotalFaceValue) * 100, 12); // was 2
            }

            return new AppResponse<PortfolioPositionModel>(position, "Success");
        }
        #endregion
    }
}

//private async Task ApplyFmdqAndCommission(SoloTradeImportModel model, Product product, string token, NewBookingModel booking)
//{
//    var fmdqPercentage = await _bookingRequestService.FetchChargesAndCommissionInfo(product.SecAndFmdqCharge, token);
//    booking.FMDQCharge = CalculateFmdqCharge(model.FaceValue, fmdqPercentage.Charge);

//    var commissionPercent = await _bookingRequestService.FetchChargesAndCommissionInfo(product.Commsission, token);
//    booking.Commission = CalculateCommission(model.FaceValue, model.Tenor, commissionPercent.Charge, product.CountBasis);
//}

//private async Task ApplyFmdqAndCommission_TPS_Validate(TPSImportResponseModel tpsImportModel, Product product, string token)
//{
//    var fmdqPercentage = await _bookingRequestService.FetchChargesAndCommissionInfo(product.SecAndFmdqCharge, token);
//    tpsImportModel.FMDQCharge = CalculateFmdqCharge(tpsImportModel.FaceValue, fmdqPercentage.Charge);

//    var commissionPercent = await _bookingRequestService.FetchChargesAndCommissionInfo(product.Commsission, token);
//    tpsImportModel.Commission = CalculateCommission(tpsImportModel.FaceValue, tpsImportModel.Tenor, commissionPercent.Charge, product.CountBasis);
//}

//private async Task ApplyFmdqAndCommission_TPS(NewBookingModel booking, Product product, string token)
//{
//    var commissionPercent = await _bookingRequestService.FetchChargesAndCommissionInfo(product.Commsission, token);
//    booking.Commission = CalculateCommission(booking.FaceValue.Value, booking.Tenor.Value, commissionPercent.Charge, product.CountBasis);

//    var fmdq = await _bookingRequestService.FetchChargesAndCommissionInfo(product.FmdqCharge.Value, token);
//    booking.FMDQCharge = CalculateFmdqCharge(booking.FaceValue.Value, fmdq.Charge);

//    var secAndFmdq = await _bookingRequestService.FetchChargesAndCommissionInfo(product.SecAndFmdqCharge, token);
//    booking.SecAndFMDQCharge = CalculateSecAndFmdqCharge(booking.FaceValue.Value, secAndFmdq.Charge);
//}

//private async Task ComputeCommission(NewBookingModel booking, Product product, string token, decimal commissionRate)
//{
//    var commissionPercent = await _bookingRequestService.FetchChargesAndCommissionInfo(product.Commsission, token);
//    booking.Commission = CalculateCommission(booking.FaceValue.Value, booking.Tenor.Value, commissionPercent.Charge, product.CountBasis);
//}

/*
 public async Task<AppResponse<BulkUploadResponseModel>> AddSoloTradeBulk2(List<SoloTradeImportModel> models, AppUser user, string token)
        {
            var responses = new List<Guid>();
            var errors = new List<string>();
            var bulkUploadId = Guid.NewGuid();

            foreach (var model in models)
            {
                var newBookingModel = new NewBookingModel();

                try
                {
                    if (string.IsNullOrWhiteSpace(model.SecurityCode))
                    {
                        errors.Add($"Security Code is required");
                        continue;
                    }

                    var productQuery = await _repoProduct.GetAllQueryable(x => x.SecurityCode.Trim().ToLower() == model.SecurityCode.Trim().ToLower());
                    var product = productQuery.FirstOrDefault();
                    if (product is null)
                    {
                        errors.Add($"Product not found for trade {model.SecurityCode}");
                        continue;
                    }

                    var counterParty = await ValidateDepositoryOrCounterPartyRecord(model.CounterParty, token);
                    if (counterParty is null)
                    {
                        errors.Add($"Counter Party not found for trade {model.CounterParty}");
                        continue;
                    }

                    var depository = await ValidateDepositoryOrCounterPartyRecord(model.Depository, token);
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

                        // isSystem: true -> keep full (12 dp) precision on the stored price-derived values.
                        // Without it the response is rounded to 2 dp, truncating the carrying price / consideration
                        // and corrupting WAP and realized P&L (SEC-225 / SEC-274). Mirror BuildBookingModel exactly.
                        var bondResponse = _bondCalculationService.AllBondCalc(bondCalcModel, isSystem: true);
                        if (bondResponse.Succeeded && bondResponse.Data != null)
                        {
                            newBookingModel.DirtyPrice = bondResponse.Data.DirtyPrice;
                            newBookingModel.AccruedInterest = bondResponse.Data.AccruedInterest;
                            newBookingModel.BookValue = bondResponse.Data.CleanValue;
                            newBookingModel.Premium = bondResponse.Data.Premium;
                            newBookingModel.Discount = bondResponse.Data.Discount;
                            newBookingModel.Consideration = bondResponse.Data.BondConsideration;
                            newBookingModel.Yield = bondResponse.Data.YieldRate;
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
                            newBookingModel.Consideration = discountResponse.Data.TotalConsideration;
                            newBookingModel.Yield = discountResponse.Data.TrueYield;
                        }
                        else
                        {
                            errors.Add($"Failed to calculate discount values for discount instrument {product.SecurityName}");
                            continue;
                        }
                    }

                    // Get FMDQ Charges

                    var fmdqPercentage = await _bookingRequestService.FetchChargesAndCommissionInfo(product.SecAndFmdqCharge, token);

                    //model.FMDQCharge = CalculateFmdqCharge(model.FaceValue, fmdqPercentage.Charge);

                    // Get Commission Charges

                    var commissionPercent = await _bookingRequestService.FetchChargesAndCommissionInfo(product.Commsission, token);
                    //model.Commission = CalculateCommission(model.FaceValue, 0, commissionPercent.Charge, product.CountBasis);

                    newBookingModel.ProductId = product.Id;
                    newBookingModel.TradeDate = model.TradeDate;
                    newBookingModel.ValueDate = model.ValueDate;
                    newBookingModel.FaceValue = model.FaceValue;
                    newBookingModel.Price = model.Price;
                    newBookingModel.DiscountRate = model.DiscountRate;
                    newBookingModel.BookingTransactionType = BookingTransactionType.SoloTrade;
                    newBookingModel.ProductType = product.ProductType;
                    newBookingModel.CounterPartyId = counterParty?.CounterPartyId;
                    newBookingModel.CustomerPortfolioId = customerPortfolio.Id;
                    newBookingModel.Depository = model.Depository;
                    newBookingModel.SubAccountId = null;
                    newBookingModel.IsDraft = model.IsDraft;
                    newBookingModel.TradeDirection = model.TradeDirection;
                    newBookingModel.SecurityCode = model.SecurityCode;
                    newBookingModel.CustomerPortfolioCode = model.CustomerPortfolioCode;
                    newBookingModel.CounterParty = model.CounterParty;
                    newBookingModel.BulkUploadId = bulkUploadId;
                    newBookingModel.BulkUploadSequence = responses.Count + 1;
                    newBookingModel.BulkUploadTotalCount = responses.Count;
                    newBookingModel.CustomerAccountNo = model.CustomerAccountNo;
                    newBookingModel.CounterPartyName = counterParty.CustomerName;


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
 */