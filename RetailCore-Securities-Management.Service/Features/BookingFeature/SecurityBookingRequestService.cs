using DocumentFormat.OpenXml.Presentation;
using Excel.FinancialFunctions;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.AccountEntryFeature;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature;
using RetailCore_Securities_Management.Service.Features.DiscountCalculationFeature.cs;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;
using RetailCore_Securities_Management.Service.Util;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace RetailCore_Securities_Management.Service.Features.BookingFeature
{
    public partial class SecurityBookingRequestService : ISecurityBookingRequestService
    {
        private readonly IGenericRepository<SecurityBooking> _securityBookingRepository;
        private readonly IGenericRepository<SecurityBookingRequest> _repo;
        private readonly ISecurityActivityLogService _activitylogService;
        private readonly IGenericRepository<Product> _repoProduct;
        private readonly IAccountEntry _accountingEntry;
        private readonly IDiscountAccountEntry _discountAccountEntry;
        private readonly IBondCalculationService _calculator;
        private readonly IGenericRepository<SecurityTransaction> _repoTransaction;
        private readonly IGenericRepository<SubAccount> _repoSubAccount;
        private readonly IGenericRepository<CouponSchedule> _securityCouponDates;
        private readonly IGenericRepository<CustomerSecurityBooking> _customerBooking;
        private readonly IDiscountCalculatorService _discountCalc;
        private readonly IGenericRepository<PledgeInstrument> _repoPledgeInstruments;
        private readonly IJournalPostService _journalPostService;
        private readonly IGenericRepository<PortfolioCategory> _repoPortfolioCategory;
        private readonly ICustomerPortfolioService _customerPortfolioService;
        private readonly IHttpHelper _htppHelper;

        public SecurityBookingRequestService(IGenericRepository<SecurityBooking> securityBookingRepository, IGenericRepository<SecurityBookingRequest> securityBookingRequestRepository, ISecurityActivityLogService activitylogService, IGenericRepository<Product> repoProduct, IAccountEntry accountingEntry, IBondCalculationService calculator, IGenericRepository<SecurityTransaction> repoTransaction, IGenericRepository<SubAccount> repoSubAccount, IGenericRepository<CouponSchedule> securityCouponDates, IGenericRepository<CustomerSecurityBooking> customerBooking, IDiscountCalculatorService discountCalc, IGenericRepository<PledgeInstrument> repoPledgeInstruments, IJournalPostService journalPostService, IGenericRepository<PortfolioCategory> repoPortfolioCategory, ICustomerPortfolioService customerPortfolioService, IDiscountAccountEntry discountAccountEntry, IHttpHelper htppHelper)
        {
            _securityBookingRepository = securityBookingRepository;
            _repo = securityBookingRequestRepository;
            _activitylogService = activitylogService;
            _repoProduct = repoProduct;
            _accountingEntry = accountingEntry;
            _calculator = calculator;
            _repoTransaction = repoTransaction;
            _repoSubAccount = repoSubAccount;
            _securityCouponDates = securityCouponDates;
            _customerBooking = customerBooking;
            _discountCalc = discountCalc;
            _repoPledgeInstruments = repoPledgeInstruments;
            _journalPostService = journalPostService;
            _repoPortfolioCategory = repoPortfolioCategory;
            _customerPortfolioService = customerPortfolioService;
            _discountAccountEntry = discountAccountEntry;
            _htppHelper = htppHelper;
        }

        public async Task<AppResponse<bool>> Delete(Guid requestId, AppUser user)
        {
            var record = await _repo.GetByIdAsync(requestId);
            if (record is null)
                throw new ValidationException("Request with id not found");

            if (record.RequestStatus == RequestStatus.Approved)
                throw new ValidationException("You can't delete a request that has been approved");

            record.Deleted = true;
            record.Deleted_At = DateTime.UtcNow;
            record.Deleted_By_Id = user.UserId;

            await _repo.UpdateAsync(record);

            return new AppResponse<bool>(true, "Request has been deleted", null);
        }

        public async Task<AppResponse<bool>> ApproveRequest(Guid requestId, AppUser user, string token)
        {
            var record = await _repo.GetByIdAsync(requestId);

            if (record is null)
                throw new ValidationException("Request not found");

            if (record.RequestStatus == RequestStatus.Draft)
                throw new ValidationException("You cannot approve a request in draft");

            if (record.RequestStatus == RequestStatus.Approved || record.RequestStatus == RequestStatus.InIssue)
                throw new ValidationException($"This request has already been {Approvemsg(record.RequestStatus)}");

            var oldRecordValue = record;

            BookingMapper.RequestApprovalMapping(user, record);
            record.Updated_At = DateTime.UtcNow;

            switch (record.RequestType)
            {
                case RequestType.Create:
                    switch (record.BookingTransactionType)
                    {
                        case BookingTransactionType.Pledge:
                            await ApprovePledgeCreation(record, user, token);
                            break;

                        case BookingTransactionType.SoloTrade:
                            await ApproveSoloTrade(record, user, token);
                            break;

                        case BookingTransactionType.Settlement:
                            await ApproveSettlement(record, user, token);
                            break;

                        default:
                            await ApproveCreation(record, user, token);
                            break;
                    }
                    break;

                case RequestType.Modify:
                    await ApproveModification(record, user);
                    break;
            }

            return new AppResponse<bool>(true, $"Booking {record.RequestType.ToString()} approved", null);
        }
        public async Task<AppResponse<Guid>> Edit(Guid bookingId, AppUser user)
        {
            var record = await _repo.GetByIdAsync(bookingId);
            if (record is null)
                throw new ValidationException("Booking not found");
            if (record.RequestStatus != RequestStatus.InReview)
            {
                throw new ValidationException("Booking not In Review Status");
            }

            record.Updated_At = DateTime.UtcNow;
            record.RequestStatus = RequestStatus.Draft;

            await _repo.UpdateAsync(record);


            return new AppResponse<Guid>(record.Id, "Request saved as draft", null);
        }
        public async Task<AppResponse<bool>> RejectRequest(Guid requestId, AppUser user, RejectRequestModel model)
        {
            var rejectrecord = await _repo.GetByIdAsync(requestId);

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
            await _repo.UpdateAsync(rejectrecord);

            await _activitylogService.AddLog(new() { Description = rejectmsg, SecurityBookingId = rejectrecord?.SecurityBookingId, SecurityBookingRequestId = rejectrecord.Id });

            return new AppResponse<bool>(true, $"Security booking {rejectrecord.RequestType.ToString()} rejected", null);
        }

        private async Task ApproveCreation(SecurityBookingRequest request, AppUser user, string token)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var model = JsonSerializer.Deserialize<NewBookingModel>(request.MetaInfo, options);

            if (model.ProductId is null)
                throw new ValidationException("No product selected");


            SecurityBooking securityBooking = new();
            securityBooking.MapToBooking(model);

            var product = await _repoProduct.GetByIdAsync(securityBooking.ProductId);
            if (product is null)
                throw new ValidationException("Product selected for this booking not found");

            if (product.ProductType == ProductType.NonInterestBearing)
            {
                if (model.DiscountRate is null)
                    throw new ValidationException("Discount rate is required");

                if (model.DiscountValue is null)
                    throw new ValidationException("Discount Value is required");
            }

            securityBooking.SecurityCode = product.SecurityCode;
            securityBooking.SecurityName = product.SecurityName;
            securityBooking.Issuer = product.Issuer;
            securityBooking.MaturityDate = product.MaturityDate;

            var description = "";
            bool existed = false;

            var existingSecurity = await _securityBookingRepository.GetBy(c => c.SecurityCode == product.SecurityCode && c.Portfolio_Type_Category == model.Portfolio_Type_Category);

            if (existingSecurity is null)
            {
                description = $"Security purchase created and approved for {securityBooking.BookingType.ToString()} by {user.FullName}";
                securityBooking.Created_By = request.Created_By;
                securityBooking.Created_By_Id = request.Created_By_Id;
                securityBooking.Created_By_Branch = request.Created_By_Branch;
                securityBooking.Created_By_BranchName = request.Created_By_BranchName;
                securityBooking.SecurityBookingRequestId = request.Id;
                securityBooking.ApprovedOn = DateTime.UtcNow;
                securityBooking.Approved_By = user.FullName;
                securityBooking.Approved_By_Id = user.UserId;
                securityBooking.Approved_By_Branch_Id = user.BranchCode;
            }
            else
            {
                existed = true;
                securityBooking = existingSecurity;
            }


            if (securityBooking.ProductType == ProductType.InterestBearing)
                await BookInterestBearingInstrument(request, user, token, model, securityBooking, product, description, existed, existingSecurity);

            else
                await BookDiscountInstrument(request, user, token, model, securityBooking, product, description, existed, existingSecurity);

        }

        private async Task ApproveSoloTrade(SecurityBookingRequest request, AppUser user, string token)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var model = JsonSerializer.Deserialize<NewBookingModel>(request.MetaInfo, options);

            if (model.ProductId is null)
                throw new ValidationException("No product selected");

            SecurityBooking securityBooking = new();
            securityBooking.MapToBooking(model);

            var product = await _repoProduct.GetByIdAsync(securityBooking.ProductId);
            if (product is null)
                throw new ValidationException("Product selected for this booking not found");

            var description = "";
            bool existed = false;

            //TODO : Verify this because there is no portfolio tyope category for solo trade
            var existingSecurity = await _securityBookingRepository.GetBy(c => c.SecurityCode == product.SecurityCode && c.Portfolio_Type_Category == model.Portfolio_Type_Category);
            if (existingSecurity is null)
            {
                description = $"Solo Trade approved for {securityBooking.BookingType.ToString()} by {user.FullName}";
                securityBooking.Created_By = request.Created_By;
                securityBooking.Created_By_Id = request.Created_By_Id;
                securityBooking.Created_By_Branch = request.Created_By_Branch;
                securityBooking.Created_By_BranchName = request.Created_By_BranchName;
                securityBooking.SecurityBookingRequestId = request.Id;
                securityBooking.ApprovedOn = DateTime.UtcNow;
                securityBooking.Approved_By = user.FullName;
                securityBooking.Approved_By_Id = user.UserId;
                securityBooking.Approved_By_Branch_Id = user.BranchCode;
            }
            else
            {
                existed = true;
                securityBooking = existingSecurity;
            }

            //call charge engine to fetch charges and commission
            var (fmdqAccount, commissionAccount) = await FetchChargesAndCommissionParallel(product.SecAndFmdqCharge, product.Commsission, token);

            if (securityBooking.ProductType == ProductType.InterestBearing)
                await BookInterestBearingInstrumentForSoloTrade(request, user, token, model, securityBooking, product, description, existed, existingSecurity, fmdqAccount, commissionAccount);
            else
                await BookDiscountInstrumentForSoloTrade(request, user, token, model, securityBooking, product, description, existed, existingSecurity, fmdqAccount, commissionAccount);

            // request.RequestStatus = RequestStatus.Approved;
            request.LastComment = $"Solo Trade approved by {user.FullName}";
            await _repo.UpdateAsync(request);

            await _activitylogService.AddLog(new() { Description = description, SecurityBookingId = securityBooking.Id, SecurityBookingRequestId = request.Id });
        }

        private async Task<string> BookInterestBearingInstrumentForSoloTrade(SecurityBookingRequest request, AppUser user, string token, NewBookingModel model, SecurityBooking securityBooking, Product product, string description, bool existed, SecurityBooking existingSecurity, string fmdqAccount, string commissionAccount)
        {
            SecurityTransaction st = new();

            //st.BookingType = model.BookingType.Value;
            st.BookingTransactionType = model.BookingTransactionType;
            st.CustomerTransactionType = model.BookingTransactionType;
            st.Consideration = model.Consideration ?? 0;
            st.ValueDate = model.ValueDate.Value;
            st.TradeDate = model.TradeDate.Value;
            //st.CustodyFee = model.CustodyFee;
            st.FMDQCharge = model.FMDQCharge;
            st.Yield = model.Yield ?? 0;
            st.Price = model.Price.Value;
            st.FaceValue = model.FaceValue.Value;
            st.SecurityCode = product.SecurityCode;
            st.SecurityName = product.SecurityName;
            st.Currency = product.Currency;
            st.Commission = model.Commission ?? 0;
            st.TradeDirection = model.TradeDirection;

            if (product.CouponRate.HasValue)
                st.CouponRate = product.CouponRate.Value;

            st.CustomerPortfolioId = securityBooking.CustomerPortfolioId.ToString();
            st.OwnerId = securityBooking.CounterPartyId;
            st.CustomerTransactionType = model.TradeDirection == TradeDirection.Buy ? BookingTransactionType.Buy : BookingTransactionType.Sell;

            if (!existed)
            {
                if (model.Price is null)
                    throw new ValidationException("Price is null");

                securityBooking.FaceValue = model.FaceValue.Value;
                securityBooking.Position = model.FaceValue.Value;
                securityBooking.Consideration = model.Consideration.Value;
                securityBooking.Commission = model.Commission.Value;

                securityBooking.Price = model.Price.Value;
                securityBooking.DirtyPrice = model.DirtyPrice.Value;
                securityBooking.AccruedInterest = model.AccruedInterest.Value;

                securityBooking.SecurityCode = product.SecurityCode;
                securityBooking.SecurityName = product.SecurityName;
                securityBooking.Currency = product.Currency;
                securityBooking.Issuer = product.Issuer;
                securityBooking.MaturityDate = product.MaturityDate;
                securityBooking.TradeDate = model.TradeDate.Value;
                securityBooking.ValueDate = model.ValueDate.Value;
                securityBooking.Yield = model.Yield ?? 0;

                //await _securityBookingRepository.AddAsync(securityBooking);

                //request.SecurityBookingId = securityBooking.Id;
            }
            else
            {
                description = $"purchase of additional security created and approved for {securityBooking.BookingType.ToString()} by {user.FullName}";
                securityBooking.Id = existingSecurity.Id;
                await _securityBookingRepository.UpdateAsync(securityBooking);
            }

            request.RequestStatus = RequestStatus.Approved;

            var transactionCount = await _repoTransaction.Count(c => c.Deleted == false);
            var journalTransactionCode = GenerateJournalPostIdSoloTrade(securityBooking, st, product, transactionCount);

            request.JournalPostingReference = journalTransactionCode;
            st.JournalPostingReference = journalTransactionCode;

            var portfolioAccountDetails = await _repoPortfolioCategory.GetBy(c => c.Category == Portfolio_Type_Category.ThirdPartySoloTrade);

            if (portfolioAccountDetails is null)
            {
                throw new ValidationException($"Portfolio mapping not found for {Portfolio_Type_Category.ThirdPartySoloTrade}");
            }

            var ledgerAccountNumber = portfolioAccountDetails.InterestBearingConsiderationAccount;

            if (string.IsNullOrEmpty(ledgerAccountNumber))
            {
                throw new ValidationException($"Interest bearing Consideration Account not configured for {Portfolio_Type_Category.ThirdPartySoloTrade}");
            }

            var customerPortfolio = await _customerPortfolioService.GetDetails(securityBooking.CustomerPortfolioId.Value);

            if (customerPortfolio?.Data == null)
                throw new ValidationException("Customer portfolio not found");

            var customerAccountNumber = model.CustomerAccountNo;

            st.IsCompleted = false;
            st.IsJournalPosted = false;
            st.SecurityBookingRequestId = request.Id;
            st.SecurityBookingId = securityBooking.Id;
            st.DestinationCasaAccount = customerAccountNumber;

            st.Approved_By = user.FullName;
            st.Approved_By_Id = user.UserId;
            st.Approved_By_Branch_Id = user.BranchCode;
            st.ApprovedOn = DateTime.UtcNow;


            try
            {
                var tradeDirection = model.TradeDirection == TradeDirection.Buy ? TradeDirection.Buy : TradeDirection.Sell;

                var journalDetails = await _accountingEntry.HandleSoloTradeAccounting(
                    customerAccountNumber: customerAccountNumber,
                    bankInternalAccount: ledgerAccountNumber,
                    bankCommissionAccount: commissionAccount,
                    bankFmdqAccount: fmdqAccount,
                    consideration: st.Consideration,
                    commission: st.Commission,
                    fmdqCharge: st.FMDQCharge ?? 0,
                    tradeDirection: tradeDirection,
                    securityName: st.SecurityName,
                    isInterestBearing: true,
                    transactionReference: journalTransactionCode,
                    user: user,
                    currency: st.Currency
                );


                if (journalDetails != null)
                {
                    st.CommissionJournalRemarks = journalDetails.CommissionJournalRemarks;
                    st.CommissionDebitNarration = journalDetails.CommissionDebitNarration;
                    st.CommissionCreditNarration = journalDetails.CommissionCreditNarration;

                    st.FmdqJournalRemarks = journalDetails.FmdqJournalRemarks;
                    st.FmdqDebitNarration = journalDetails.FmdqDebitNarration;
                    st.FmdqCreditNarration = journalDetails.FmdqCreditNarration;

                    st.ConsiderationJournalRemarks = journalDetails.ConsiderationJournalRemarks;
                    st.ConsiderationDebitNarration = journalDetails.ConsiderationDebitNarration;
                    st.ConsiderationCreditNarration = journalDetails.ConsiderationCreditNarration;

                    st.CustomerAccountNumber = journalDetails.CustomerAccountNumber;
                    st.BankInternalAccount = journalDetails.BankInternalAccount;
                    st.BankCommissionAccount = journalDetails.BankCommissionAccount;
                    st.BankFmdqAccount = journalDetails.BankFmdqAccount;
                    st.TransactionId = journalDetails.TransactionId;

                    var allJournalPayloads = new List<string>();
                    var allJournalResponses = new List<string>();

                    if (!string.IsNullOrEmpty(journalDetails.CommissionJournalPayload))
                        allJournalPayloads.Add($"Commission: {journalDetails.CommissionJournalPayload}");
                    if (!string.IsNullOrEmpty(journalDetails.CommissionJournalResponse))
                        allJournalResponses.Add($"Commission: {journalDetails.CommissionJournalResponse}");

                    if (!string.IsNullOrEmpty(journalDetails.FmdqJournalPayload))
                        allJournalPayloads.Add($"FMDQ: {journalDetails.FmdqJournalPayload}");
                    if (!string.IsNullOrEmpty(journalDetails.FmdqJournalResponse))
                        allJournalResponses.Add($"FMDQ: {journalDetails.FmdqJournalResponse}");

                    if (!string.IsNullOrEmpty(journalDetails.ConsiderationJournalPayload))
                        allJournalPayloads.Add($"Consideration: {journalDetails.ConsiderationJournalPayload}");
                    if (!string.IsNullOrEmpty(journalDetails.ConsiderationJournalResponse))
                        allJournalResponses.Add($"Consideration: {journalDetails.ConsiderationJournalResponse}");

                    st.JournalPayload = string.Join(" | ", allJournalPayloads);
                    st.JournalResponse = string.Join(" | ", allJournalResponses);
                }

                st.IsCompleted = true;
                st.IsJournalPosted = true;


                if (!existed)
                {
                    await _securityBookingRepository.AddAsync(securityBooking);
                    request.SecurityBookingId = securityBooking.Id;
                }
                else
                {
                    await _securityBookingRepository.UpdateAsync(securityBooking);
                }

                request.RequestStatus = RequestStatus.Approved;
            }
            catch (Exception ex)
            {
                throw new ValidationException($"Error in BookInterestBearingInstrumentForSoloTrade : {ex.Message}");
            }
            st.SetSettlementNarration();
            await _repoTransaction.AddAsync(st);
            return journalTransactionCode;
        }

        private async Task<string> BookDiscountInstrumentForSoloTrade(SecurityBookingRequest request, AppUser user, string token, NewBookingModel model, SecurityBooking securityBooking, Product product, string description, bool existed, SecurityBooking existingSecurity, string fmdqAccount, string commissionAccount)
        {
            SecurityTransaction st = new();

            //st.BookingType = model.BookingType.Value;
            st.BookingTransactionType = model.BookingTransactionType;
            st.CustomerTransactionType = model.BookingTransactionType;
            st.Consideration = model.Consideration ?? 0;
            st.ValueDate = model.ValueDate.Value;
            st.TradeDate = model.TradeDate.Value;
            // st.CustodyFee = model.CustodyFee;
            st.FMDQCharge = model.FMDQCharge;
            st.Price = model.Price.Value;
            st.FaceValue = model.FaceValue.Value;
            st.SecurityCode = product.SecurityCode;
            st.SecurityName = product.SecurityName;
            st.Currency = product.Currency;
            st.Commission = model.Commission ?? 0;
            st.TradeDirection = model.TradeDirection;

            st.CustomerPortfolioId = securityBooking.CustomerPortfolioId.ToString();
            st.OwnerId = securityBooking.CounterPartyId?.ToString();
            st.CustomerTransactionType = model.TradeDirection == TradeDirection.Buy ? BookingTransactionType.Buy : BookingTransactionType.Sell;


            if (!existed)
            {
                if (model.Price is null)
                    throw new ValidationException("Price is null");

                securityBooking.FaceValue = model.FaceValue.Value;
                securityBooking.Position = model.FaceValue.Value;
                securityBooking.Consideration = model.Consideration.Value;
                securityBooking.Commission = model.Commission.Value;

                securityBooking.Price = model.Price.Value;
                // securityBooking.DirtyPrice = model.DirtyPrice.Value;
                securityBooking.DiscountValue = model.DiscountValue.Value;
                securityBooking.DiscountRate = model.DiscountRate.Value;

                securityBooking.SecurityCode = product.SecurityCode;
                securityBooking.SecurityName = product.SecurityName;
                securityBooking.Currency = product.Currency;
                securityBooking.Issuer = product.Issuer;
                securityBooking.MaturityDate = product.MaturityDate;
                securityBooking.TradeDate = model.TradeDate.Value;
                securityBooking.ValueDate = model.ValueDate.Value;
                securityBooking.Yield = model.Yield ?? 0;

                await _securityBookingRepository.AddAsync(securityBooking);
                request.SecurityBookingId = securityBooking.Id;
            }
            else
            {
                description = $"purchase of additional security created and approved for {securityBooking.BookingType.ToString()} by {user.FullName}";
                securityBooking.Id = existingSecurity.Id;
                await _securityBookingRepository.UpdateAsync(securityBooking);
            }

            request.RequestStatus = RequestStatus.Approved;

            var journalTransactionCode = GenerateJournalPostId(securityBooking, st, product);
            request.JournalPostingReference = journalTransactionCode;
            st.JournalPostingReference = journalTransactionCode;

            var portfolioAccountDetails = await _repoPortfolioCategory.GetBy(c => c.Category == Portfolio_Type_Category.ThirdPartySoloTrade);
            if (portfolioAccountDetails is null)
            {
                throw new ValidationException($"Portfolio mapping not found for {Portfolio_Type_Category.ThirdPartySoloTrade}");
            }

            var ledgerAccountNumber = portfolioAccountDetails.DiscountConsiderationAccount;

            if (string.IsNullOrEmpty(ledgerAccountNumber))
            {
                throw new ValidationException($"Discount Consideration Account not configured for {Portfolio_Type_Category.ThirdPartySoloTrade}");
            }

            var customerPortfolio = await _customerPortfolioService.GetDetails(securityBooking.CustomerPortfolioId.Value);
            
            if (customerPortfolio?.Data == null)
                throw new ValidationException("Customer portfolio not found");

            var customerAccountNumber = model.CustomerAccountNo;

            st.TransactionId = journalTransactionCode;
            st.IsCompleted = false;
            st.IsJournalPosted = false;
            st.SecurityBookingRequestId = request.Id;
            st.SecurityBookingId = securityBooking.Id;
            st.DestinationCasaAccount = customerAccountNumber;
            st.Approved_By = user.FullName;
            st.Approved_By_Id = user.UserId;
            st.Approved_By_Branch_Id = user.BranchCode;
            st.ApprovedOn = DateTime.UtcNow;

            try
            {
                var tradeDirection = model.TradeDirection == TradeDirection.Buy ? TradeDirection.Buy : TradeDirection.Sell;

                var journalDetails = await _accountingEntry.HandleSoloTradeAccounting(
                    customerAccountNumber: customerAccountNumber,
                    bankInternalAccount: ledgerAccountNumber,
                    bankCommissionAccount: commissionAccount,
                    bankFmdqAccount: fmdqAccount,
                    consideration: st.Consideration,
                    commission: st.Commission,
                    fmdqCharge: st.FMDQCharge ?? 0,
                    tradeDirection: tradeDirection,
                    securityName: st.SecurityName,
                    isInterestBearing: false,
                    transactionReference: journalTransactionCode,
                    user: user,
                    currency: st.Currency
                );


                if (journalDetails != null)
                {
                    st.CommissionJournalRemarks = journalDetails.CommissionJournalRemarks;
                    st.CommissionDebitNarration = journalDetails.CommissionDebitNarration;
                    st.CommissionCreditNarration = journalDetails.CommissionCreditNarration;

                    st.FmdqJournalRemarks = journalDetails.FmdqJournalRemarks;
                    st.FmdqDebitNarration = journalDetails.FmdqDebitNarration;
                    st.FmdqCreditNarration = journalDetails.FmdqCreditNarration;

                    st.ConsiderationJournalRemarks = journalDetails.ConsiderationJournalRemarks;
                    st.ConsiderationDebitNarration = journalDetails.ConsiderationDebitNarration;
                    st.ConsiderationCreditNarration = journalDetails.ConsiderationCreditNarration;

                    st.CustomerAccountNumber = journalDetails.CustomerAccountNumber;
                    st.BankInternalAccount = journalDetails.BankInternalAccount;
                    st.BankCommissionAccount = journalDetails.BankCommissionAccount;
                    st.BankFmdqAccount = journalDetails.BankFmdqAccount;
                    st.TransactionId = journalDetails.TransactionId;

                    var allJournalPayloads = new List<string>();
                    var allJournalResponses = new List<string>();

                    if (!string.IsNullOrEmpty(journalDetails.CommissionJournalPayload))
                        allJournalPayloads.Add($"Commission: {journalDetails.CommissionJournalPayload}");
                    if (!string.IsNullOrEmpty(journalDetails.CommissionJournalResponse))
                        allJournalResponses.Add($"Commission: {journalDetails.CommissionJournalResponse}");

                    if (!string.IsNullOrEmpty(journalDetails.ConsiderationJournalPayload))
                        allJournalPayloads.Add($"Consideration: {journalDetails.ConsiderationJournalPayload}");
                    if (!string.IsNullOrEmpty(journalDetails.ConsiderationJournalResponse))
                        allJournalResponses.Add($"Consideration: {journalDetails.ConsiderationJournalResponse}");

                    st.JournalPayload = string.Join(" | ", allJournalPayloads);
                    st.JournalResponse = string.Join(" | ", allJournalResponses);
                }
                st.IsCompleted = true;
                st.IsJournalPosted = true;
            }
            catch (Exception ex)
            {
                await _securityBookingRepository.DeleteAsync(securityBooking);
                throw new ValidationException($"Error in BookDiscountInstrumentForSoloTrade : {ex.Message}");
            }

            await _repoTransaction.AddAsync(st);
            return journalTransactionCode;
        }

        //private async Task ApproveSettlement(SecurityBookingRequest request, AppUser user, string token)
        //{
        //This contains the logic for settlement of securities

        //check for profit and loss booking for Settlement

        //If Sell Contribution amount is greater than Buy Contribution amount, thats a PROFIT
        //If Profit (debit Pool account and credit customers account)
        //debit customer account for charges
        //debit customers account for commission

        //If BUY Contribution amount is greater than SELL Contribution amount, thats a LOSS
        //If loss (debit customers account and credit Pool account)
        //debit customer account for charges
        //debit customers account for commission

        //make API call to chart of account to fetch the Pool account for the security booking
        //TBD by Ugo //make API call to fetch charges for the security booking
        //make API call to Journal Posting to debit and credit the accounts

        private async Task ApproveSettlement(SecurityBookingRequest request, AppUser user, string token)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var model = JsonSerializer.Deserialize<NewBookingModel>(request.MetaInfo, options);

            if (model.ProductId is null)
                throw new ValidationException("No product selected");

            SecurityBooking securityBooking = new();
            securityBooking.MapToBooking(model);

            var product = await _repoProduct.GetByIdAsync(securityBooking.ProductId);
            if (product is null)
                throw new ValidationException("Product selected for this booking not found");

            if (product.ProductType == ProductType.NonInterestBearing)
            {
                if (model.DiscountRate is null)
                    throw new ValidationException("Discount rate is required");

                //if (model.DiscountValue is null)
                //throw new ValidationException("Discount Value is required");

            }

            securityBooking.SecurityCode = product.SecurityCode;
            securityBooking.SecurityName = product.SecurityName;
            securityBooking.Issuer = product.Issuer;
            securityBooking.MaturityDate = product.MaturityDate;

            var description = "";
            bool existed = false;

            var existingSecurity = await _securityBookingRepository.GetBy(c => c.SecurityCode == product.SecurityCode && c.Portfolio_Type_Category == model.Portfolio_Type_Category);
            if (existingSecurity is null)
            {
                description = $"Security purchase created and approved for {securityBooking.BookingType.ToString()} by {user.FullName}";
                securityBooking.Created_By = request.Created_By;
                securityBooking.Created_By_Id = request.Created_By_Id;
                securityBooking.Created_By_Branch = request.Created_By_Branch;
                securityBooking.Created_By_BranchName = request.Created_By_BranchName;
                securityBooking.SecurityBookingRequestId = request.Id;
                securityBooking.ApprovedOn = DateTime.UtcNow;
                securityBooking.Approved_By = user.FullName;
                securityBooking.Approved_By_Id = user.UserId;
                securityBooking.Approved_By_Branch_Id = user.BranchCode;
            }
            else
            {
                existed = true;
                securityBooking = existingSecurity;
            }

            //call charge engine to fetch charges and commission
            var (fmdqAccount, commissionAccount) = await FetchChargesAndCommissionParallel(product.SecAndFmdqCharge, product.Commsission, token);

            if (securityBooking.ProductType == ProductType.InterestBearing)
                await BookInterestBearingInstrumentForTPSettlementTrade(request, user, token, model, securityBooking, product, description, existed, existingSecurity, fmdqAccount, commissionAccount);

            else
                await BookDiscountInstrumentForTPSettlementTrade(request, user, token, model, securityBooking, product, description, existed, existingSecurity, fmdqAccount, commissionAccount);

            await _repo.UpdateAsync(request);

            await _activitylogService.AddLog(new() { Description = "Third Party Settlement approved successfully", SecurityBookingRequestId = request.Id });

        }

        private async Task<string> BookInterestBearingInstrumentForTPSettlementTrade(SecurityBookingRequest request, AppUser user, string token, NewBookingModel model, SecurityBooking securityBooking, Product product, string description, bool existed, SecurityBooking existingSecurity, string fmdqAccount, string commissionAccount)
        {
            SecurityTransaction st = new();

            //st.BookingType = model.BookingType.Value;
            st.BookingTransactionType = model.BookingTransactionType;
            st.CustomerTransactionType = model.BookingTransactionType;
            st.Consideration = model.Consideration ?? 0;
            st.ValueDate = model.ValueDate.Value;
            st.TradeDate = model.TradeDate.Value;
            //st.CustodyFee = model.CustodyFee;
            st.FMDQCharge = model.FMDQCharge;
            st.Yield = model.Yield ?? 0;
            st.Price = model.Price ?? 0;
            st.FaceValue = model.FaceValue.Value;
            st.SecurityCode = product.SecurityCode;
            st.SecurityName = product.SecurityName;
            st.Currency = product.Currency;
            st.Commission = model.Commission ?? 0;
            st.SellConsideration = model.SellConsideration ?? 0;
            st.BuyConsideration = model.BuyConsideration ?? 0;
            st.BuyCounterParty = model.BuyCounterParty;
            st.SellCounterParty = model.SellCounterParty;
            st.BuyPrice = model.BuyPrice ?? 0;
            st.SellPrice = model.SellPrice ?? 0;
            st.BuyYield = model.BuyYield ?? 0;
            st.SellYield = model.SellYield ?? 0;
            st.NetSettlement = model.NetSettlement ?? 0;
            st.BuyDiscountRate = model.BuyDiscountRate ?? 0;
            st.SellDiscountRate = model.SellDiscountRate ?? 0;

            if (product.CouponRate.HasValue)
                st.CouponRate = product.CouponRate.Value;

            st.CustomerPortfolioId = securityBooking.CustomerPortfolioId.ToString();
            st.OwnerId = securityBooking.CounterPartyId;
            st.CustomerTransactionType = BookingTransactionType.Settlement;

            //no longer in use : instead the account no provided by frontend is used instead
            //await SubAccountChecks(model.SubAccountId.Value, st.Consideration, st.BookingType, st.BookingTransactionType);

            if (!existed)
            {
                //if (model.Price ?? 0 is null)
                //    throw new ValidationException("Price is null");

                //if (model.TradeDirection == TradeDirection.Buy)
                //{
                //    securityBooking.FaceValue = model.FaceValue.Value;
                //    securityBooking.Position = model.FaceValue.Value;
                //    securityBooking.Consideration = model.Consideration.Value;
                //    securityBooking.Commission = model.Commission.Value;

                //}
                //else
                //{
                //    securityBooking.FaceValue = (-model.FaceValue.Value);
                //    securityBooking.Position = (-model.FaceValue.Value);
                //    securityBooking.Consideration = (-model.Consideration.Value);
                //    securityBooking.Commission = (-model.Commission.Value);

                //    st.FaceValue = (-model.FaceValue.Value);
                //    st.Consideration = (-model.Consideration.Value);
                //    st.Commission = (-model.Commission.Value);
                //}

                st.FaceValue = (model.FaceValue.Value);
                st.Consideration = (model.Consideration ?? 0);
                st.Commission = (model.Commission.Value);

                securityBooking.FaceValue = model.FaceValue.Value;
                securityBooking.Position = model.FaceValue.Value;
                securityBooking.Consideration = model.Consideration ?? 0;
                securityBooking.Commission = model.Commission.Value;

                securityBooking.Price = model.Price ?? 0;
                securityBooking.DirtyPrice = model.DirtyPrice.Value;
                securityBooking.AccruedInterest = model.AccruedInterest.Value;
                await _securityBookingRepository.AddAsync(securityBooking);
                request.SecurityBookingId = securityBooking.Id;

                //await _repo.UpdateAsync(request);
            }
            else
            {
                description = $"purchase of additional security created and approved for {securityBooking.BookingType.ToString()} by {user.FullName}";
                securityBooking.Id = existingSecurity.Id;
                await _securityBookingRepository.UpdateAsync(securityBooking);
            }

            request.RequestStatus = RequestStatus.Approved;

            var transactionCount = await _repoTransaction.Count(c => c.Deleted == false);
            var journalTransactionCode = GenerateJournalPostIdTPSTrade(securityBooking, st, product, transactionCount);
            request.JournalPostingReference = journalTransactionCode;
            st.JournalPostingReference = journalTransactionCode;

            var portfolioAccountDetails = await _repoPortfolioCategory.GetBy(c => c.Category == Portfolio_Type_Category.ThirdPartySettlement);

            if (portfolioAccountDetails is null)
                throw new ValidationException($"Portfolio mapping not found for {Portfolio_Type_Category.ThirdPartySettlement}");

            var ledgerAccountNumber = portfolioAccountDetails.InterestBearingNetSettlementAccount;

            if (string.IsNullOrEmpty(ledgerAccountNumber))
                throw new ValidationException($"Interest Bearing Net Settlement Account not configured for {Portfolio_Type_Category.ThirdPartySettlement}");

            var customerPortfolio = await _customerPortfolioService.GetDetails(securityBooking.CustomerPortfolioId.Value);

            if (customerPortfolio?.Data == null)
                throw new ValidationException("Customer portfolio not found");

            var customerAccountNumber = model.CustomerAccountNo;

            st.TransactionId = journalTransactionCode;
            st.IsCompleted = false;
            st.IsJournalPosted = false;
            st.SecurityBookingRequestId = request.Id;
            st.SecurityBookingId = securityBooking.Id;
            st.DestinationCasaAccount = customerAccountNumber;
            st.Approved_By = user.FullName;
            st.Approved_By_Id = user.UserId;
            st.Approved_By_Branch_Id = user.BranchCode;
            st.ApprovedOn = DateTime.UtcNow;

            try
            {
                TPSTradeJournalDetails journalDetails = null;

                journalDetails = await _accountingEntry.HandleTPSettlementTradeAccounting(
                    customerAccountNumber: customerAccountNumber,
                    bankInternalAccount: ledgerAccountNumber,
                    bankCommissionAccount: commissionAccount,
                    bankFmdqAccount: fmdqAccount,
                    consideration: st.Consideration,
                    commission: st.Commission,
                    fmdqCharge: st.FMDQCharge ?? 0,
                    buyConsideration: st.BuyConsideration,
                    sellConsideration: st.SellConsideration,
                    //tradeDirection: TradeDirection.Sell,
                    securityName: st.SecurityName,
                    isInterestBearing: true,
                    transactionReference: journalTransactionCode,
                    user: user,
                    currency: st.Currency
                    );

                if (journalDetails != null)
                {
                    st.CommissionJournalRemarks = journalDetails.CommissionJournalRemarks;
                    st.CommissionDebitNarration = journalDetails.CommissionDebitNarration;
                    st.CommissionCreditNarration = journalDetails.CommissionCreditNarration;

                    st.FmdqJournalRemarks = journalDetails.FmdqJournalRemarks;
                    st.FmdqDebitNarration = journalDetails.FmdqDebitNarration;
                    st.FmdqCreditNarration = journalDetails.FmdqCreditNarration;

                    st.ConsiderationJournalRemarks = journalDetails.ConsiderationJournalRemarks;
                    st.ConsiderationDebitNarration = journalDetails.ConsiderationDebitNarration;
                    st.ConsiderationCreditNarration = journalDetails.ConsiderationCreditNarration;

                    st.CustomerAccountNumber = journalDetails.CustomerAccountNumber;
                    st.BankInternalAccount = journalDetails.BankInternalAccount;
                    st.BankCommissionAccount = journalDetails.BankCommissionAccount;
                    st.BankFmdqAccount = journalDetails.BankFmdqAccount;
                    st.TransactionId = journalDetails.TransactionId;

                    var allJournalPayloads = new List<string>();
                    var allJournalResponses = new List<string>();

                    if (!string.IsNullOrEmpty(journalDetails.CommissionJournalPayload))
                        allJournalPayloads.Add($"Commission: {journalDetails.CommissionJournalPayload}");
                    if (!string.IsNullOrEmpty(journalDetails.CommissionJournalResponse))
                        allJournalResponses.Add($"Commission: {journalDetails.CommissionJournalResponse}");

                    if (!string.IsNullOrEmpty(journalDetails.FmdqJournalPayload))
                        allJournalPayloads.Add($"FMDQ: {journalDetails.FmdqJournalPayload}");
                    if (!string.IsNullOrEmpty(journalDetails.FmdqJournalResponse))
                        allJournalResponses.Add($"FMDQ: {journalDetails.FmdqJournalResponse}");

                    if (!string.IsNullOrEmpty(journalDetails.ConsiderationJournalPayload))
                        allJournalPayloads.Add($"Consideration: {journalDetails.ConsiderationJournalPayload}");
                    if (!string.IsNullOrEmpty(journalDetails.ConsiderationJournalResponse))
                        allJournalResponses.Add($"Consideration: {journalDetails.ConsiderationJournalResponse}");

                    st.JournalPayload = string.Join(" | ", allJournalPayloads);
                    st.JournalResponse = string.Join(" | ", allJournalResponses);
                }

                st.IsCompleted = true;
                st.IsJournalPosted = true;
            }
            catch (Exception ex)
            {

                await _securityBookingRepository.DeleteAsync(securityBooking);

                throw new ValidationException($"Error in BookInterestBearingInstrumentForTPSettlementTrade : {ex.Message}");

            }

            await _repoTransaction.AddAsync(st);
            return journalTransactionCode;
        }

        private async Task<string> BookDiscountInstrumentForTPSettlementTrade(SecurityBookingRequest request, AppUser user, string token, NewBookingModel model, SecurityBooking securityBooking, Product product, string description, bool existed, SecurityBooking existingSecurity, string fmdqAccount, string commissionAccount)
        {
            SecurityTransaction st = new();

            //st.BookingType = model.BookingType.Value;
            st.BookingTransactionType = model.BookingTransactionType;
            st.CustomerTransactionType = model.BookingTransactionType;
            st.Consideration = model.Consideration ?? 0;
            st.ValueDate = model.ValueDate.Value;
            st.TradeDate = model.TradeDate.Value;
            // st.CustodyFee = model.CustodyFee;
            st.FMDQCharge = model.FMDQCharge;
            st.Price = model.Price ?? 0;
            st.FaceValue = model.FaceValue.Value;
            st.SecurityCode = product.SecurityCode;
            st.SecurityName = product.SecurityName;
            st.Currency = product.Currency;
            st.Commission = model.Commission ?? 0;
            st.SellConsideration = model.SellConsideration ?? 0;
            st.BuyConsideration = model.BuyConsideration ?? 0;
            st.BuyCounterParty = model.BuyCounterParty;
            st.SellCounterParty = model.SellCounterParty;
            st.BuyPrice = model.BuyPrice ?? 0;
            st.SellPrice = model.SellPrice ?? 0;
            st.BuyYield = model.BuyYield ?? 0;
            st.SellYield = model.SellYield;
            st.NetSettlement = model.NetSettlement ?? 0;
            st.BuyDiscountRate = model.BuyDiscountRate ?? 0;
            st.SellDiscountRate = model.SellDiscountRate ?? 0;


            st.CustomerPortfolioId = securityBooking.CustomerPortfolioId.ToString();
            st.OwnerId = securityBooking.CounterPartyId?.ToString();
            st.CustomerTransactionType = BookingTransactionType.Settlement;

            //no longer in use : instead the account no provided by frontend is used instead
            //await SubAccountChecks(model.SubAccountId.Value, st.Consideration, st.BookingType, st.BookingTransactionType);

            if (!existed)
            {
                //if (model.Price is null)
                //    throw new ValidationException("Price is null");

                //if (model.TradeDirection == TradeDirection.Buy)
                //{
                //    securityBooking.FaceValue = model.FaceValue.Value;
                //    securityBooking.Position = model.FaceValue.Value;
                //    securityBooking.Consideration = model.Consideration.Value;
                //    securityBooking.Commission = model.Commission.Value;
                //}
                //else
                //{
                //    securityBooking.FaceValue = (-model.FaceValue.Value);
                //    securityBooking.Position = (-model.FaceValue.Value);
                //    securityBooking.Consideration = (-model.Consideration.Value);
                //    securityBooking.Commission = (-model.Commission.Value);

                //    st.FaceValue = (-model.FaceValue.Value);
                //    st.Consideration = (-model.Consideration.Value);
                //    st.Commission = (-model.Commission.Value);
                //}

                st.FaceValue = (model.FaceValue.Value);
                st.Consideration = (model.Consideration.Value);

                securityBooking.FaceValue = model.FaceValue.Value;
                securityBooking.Position = model.FaceValue.Value;
                securityBooking.Consideration = model.Consideration.Value;
                securityBooking.Commission = model.Commission ?? 0;

                securityBooking.Price = model.Price ?? 0;
                securityBooking.DirtyPrice = model.DirtyPrice ?? 0;
                securityBooking.DiscountRate = model.DiscountRate ?? 0;
                await _securityBookingRepository.AddAsync(securityBooking);
                request.SecurityBookingId = securityBooking.Id;

                //await _repo.UpdateAsync(request);
            }
            else
            {
                description = $"purchase of additional security created and approved for {securityBooking.BookingType.ToString()} by {user.FullName}";
                securityBooking.Id = existingSecurity.Id;
                await _securityBookingRepository.UpdateAsync(securityBooking);
            }

            request.RequestStatus = RequestStatus.Approved;

            var transactionCount = await _repoTransaction.Count(c => c.Deleted == false);
            var journalTransactionCode = GenerateJournalPostIdTPSTrade(securityBooking, st, product, transactionCount);
            request.JournalPostingReference = journalTransactionCode;
            st.JournalPostingReference = journalTransactionCode;


            var portfolioAccountDetails = await _repoPortfolioCategory.GetBy(c => c.Category == Portfolio_Type_Category.ThirdPartySettlement);

            if (portfolioAccountDetails is null)
                throw new ValidationException($"Portfolio mapping not found for {Portfolio_Type_Category.ThirdPartySettlement}");

            var ledgerAccountNumber = portfolioAccountDetails.DiscountNetSettlementAccount;

            if (string.IsNullOrEmpty(ledgerAccountNumber))
                throw new ValidationException($"Discount Net Settlement Account not configured for {Portfolio_Type_Category.ThirdPartySettlement}");

            var customerPortfolio = await _customerPortfolioService.GetDetails(securityBooking.CustomerPortfolioId.Value);

            if (customerPortfolio?.Data == null)
                throw new ValidationException("Customer portfolio not found");

            var customerAccountNumber = model.CustomerAccountNo;

            st.TransactionId = journalTransactionCode;
            st.IsCompleted = false;
            st.IsJournalPosted = false;
            st.SecurityBookingRequestId = request.Id;
            st.SecurityBookingId = securityBooking.Id;
            st.DestinationCasaAccount = customerAccountNumber;
            st.Approved_By = user.FullName;
            st.Approved_By_Id = user.UserId;
            st.Approved_By_Branch_Id = user.BranchCode;
            st.ApprovedOn = DateTime.UtcNow;

            try
            {
                TPSTradeJournalDetails journalDetails = null;

                journalDetails = await _accountingEntry.HandleTPSettlementTradeAccounting(
                    customerAccountNumber: customerAccountNumber,
                    bankInternalAccount: ledgerAccountNumber,
                    bankCommissionAccount: commissionAccount,
                    bankFmdqAccount: fmdqAccount,
                    consideration: st.Consideration,
                    commission: st.Commission,
                    fmdqCharge: st.FMDQCharge ?? 0,
                    buyConsideration: st.BuyConsideration,
                    sellConsideration: st.SellConsideration,
                    //tradeDirection: TradeDirection.Sell,
                    securityName: st.SecurityName,
                    isInterestBearing: false,
                    transactionReference: journalTransactionCode,
                    user: user,
                    currency: st.Currency
                    );

                //if (model.TradeDirection == TradeDirection.Buy)
                //{
                //    await _accountingEntry.HandleSoloTradeAccounting(
                //        customerAccountNumber: customerAccountNumber,
                //        bankInternalAccount: portfolioAccountDetails.CBN_NostroAccount,
                //        bankCommissionAccount: portfolioAccountDetails.CBN_NostroAccount,
                //        bankFmdqAccount: portfolioAccountDetails.CBN_NostroAccount,
                //        consideration: st.Consideration,
                //        commission: st.Commission,
                //        fmdqCharge: fmdqCharge,
                //        tradeDirection: TradeDirection.Buy,
                //        securityName: st.SecurityName,
                //        isInterestBearing: false,
                //        transactionReference: journalTransactionCode,
                //        user: user,
                //        currency: st.Currency
                //    );
                //}
                //else
                //{
                //    await _accountingEntry.HandleSoloTradeAccounting(
                //        customerAccountNumber: customerAccountNumber,
                //        bankInternalAccount: portfolioAccountDetails.CBN_NostroAccount,
                //        bankCommissionAccount: portfolioAccountDetails.CBN_NostroAccount,
                //        bankFmdqAccount: portfolioAccountDetails.CBN_NostroAccount,
                //        consideration: st.Consideration,
                //        commission: st.Commission,
                //        fmdqCharge: fmdqCharge,
                //        tradeDirection: TradeDirection.Sell,
                //        securityName: st.SecurityName,
                //        isInterestBearing: false,
                //        transactionReference: journalTransactionCode,
                //        user: user,
                //        currency: st.Currency
                //    );
                //}

                if (journalDetails != null)
                {
                    st.CommissionJournalRemarks = journalDetails.CommissionJournalRemarks;
                    st.CommissionDebitNarration = journalDetails.CommissionDebitNarration;
                    st.CommissionCreditNarration = journalDetails.CommissionCreditNarration;

                    st.FmdqJournalRemarks = journalDetails.FmdqJournalRemarks;
                    st.FmdqDebitNarration = journalDetails.FmdqDebitNarration;
                    st.FmdqCreditNarration = journalDetails.FmdqCreditNarration;

                    st.ConsiderationJournalRemarks = journalDetails.ConsiderationJournalRemarks;
                    st.ConsiderationDebitNarration = journalDetails.ConsiderationDebitNarration;
                    st.ConsiderationCreditNarration = journalDetails.ConsiderationCreditNarration;

                    st.CustomerAccountNumber = journalDetails.CustomerAccountNumber;
                    st.BankInternalAccount = journalDetails.BankInternalAccount;
                    st.BankCommissionAccount = journalDetails.BankCommissionAccount;
                    st.BankFmdqAccount = journalDetails.BankFmdqAccount;
                    st.TransactionId = journalDetails.TransactionId;

                    var allJournalPayloads = new List<string>();
                    var allJournalResponses = new List<string>();

                    if (!string.IsNullOrEmpty(journalDetails.CommissionJournalPayload))
                        allJournalPayloads.Add($"Commission: {journalDetails.CommissionJournalPayload}");
                    if (!string.IsNullOrEmpty(journalDetails.CommissionJournalResponse))
                        allJournalResponses.Add($"Commission: {journalDetails.CommissionJournalResponse}");

                    if (!string.IsNullOrEmpty(journalDetails.FmdqJournalPayload))
                        allJournalPayloads.Add($"FMDQ: {journalDetails.FmdqJournalPayload}");
                    if (!string.IsNullOrEmpty(journalDetails.FmdqJournalResponse))
                        allJournalResponses.Add($"FMDQ: {journalDetails.FmdqJournalResponse}");

                    if (!string.IsNullOrEmpty(journalDetails.ConsiderationJournalPayload))
                        allJournalPayloads.Add($"Consideration: {journalDetails.ConsiderationJournalPayload}");
                    if (!string.IsNullOrEmpty(journalDetails.ConsiderationJournalResponse))
                        allJournalResponses.Add($"Consideration: {journalDetails.ConsiderationJournalResponse}");

                    st.JournalPayload = string.Join(" | ", allJournalPayloads);
                    st.JournalResponse = string.Join(" | ", allJournalResponses);
                }

                st.IsCompleted = true;
                st.IsJournalPosted = true;
            }
            catch (Exception ex)
            {

                await _securityBookingRepository.DeleteAsync(securityBooking);

                throw new ValidationException($"Error in BookDiscountInstrumentForTPSettlementTrade : {ex.Message}");
            }

            await _repoTransaction.AddAsync(st);
            return journalTransactionCode;
        }

        private string GenerateJournalPostId2(SecurityBooking booking, SecurityTransaction transaction, Product product, int count)
        {
            var transactiontypeCode = GetTransactType(transaction.BookingTransactionType);
            var bearingtypeCode = GenerateBearingTypeCode(product.ProductType);
            var instrumentCode = InstrumentCode(product.InterestBearingInstrumentType.ToString());
            var counterparyCode = "";
            if (transaction.BookingType == BookingType.CouterParty)
                counterparyCode = FirstLetters(booking.CounterPartyName);
            else
                counterparyCode = FirstLetters(booking.CustomerPortfolioId.ToString());

            var dateCode = $"{DateTime.Now.Day.ToString("D2")}{DateTime.Now.Month.ToString("D2")}{DateTime.Now.Day.ToString("D2")}";

            //TODO: check for possible duplicates
            var postingref = $"TPS-{transactiontypeCode}-{bearingtypeCode}-{instrumentCode}-{counterparyCode}-{dateCode}-{count.ToString("D5")}";

            return postingref;
        }

        private async Task<string> BookDiscountInstrument(SecurityBookingRequest request, AppUser user, string token, NewBookingModel model, SecurityBooking securityBooking, Product product, string description, bool existed, SecurityBooking existingSecurity)
        {
            var calc = _discountCalc.AllTreasuryBillCalculation(new()
            {
                FaceValue = model.FaceValue,
                DiscountInstrumentType = DiscountInstrubmentType.NIGPN,// product.InterestBearingInstrumentType,
                Basis = product.CountBasis,
                DiscountRate = model.DiscountRate.Value,
                ValueDate = model.ValueDate.Value,
                MaturityDate = product.MaturityDate,
            }).Data;

            model.AccruedInterest = calc.AccruedInterest;
            model.DirtyPrice = calc.DirtyPrice;
            model.Yield = calc.YieldRate;
            model.Consideration = calc.TotalConsideration;//.BondConsideration;

            SecurityTransaction st = new();

            st.IsCompleted = false;
            st.IsJournalPosted = false;

            st.AccruedInterest = calc.AccruedInterest;
            st.BookingType = model.BookingType.Value;
            st.BookingTransactionType = model.BookingTransactionType;
            st.CustomerTransactionType = model.BookingTransactionType;
            st.Consideration = calc.TotalConsideration;
            st.ValueDate = model.ValueDate.Value;
            st.TradeDate = model.TradeDate.Value;
            st.CustodyFee = model.CustodyFee;
            st.DirtyPrice = calc.DirtyPrice;
            st.FMDQCharge = model.FMDQCharge;
            st.WithHoldingTax = model.WithHoldingTax;
            st.Yield = calc.YieldRate;
            st.Price = model.Price.Value;
            st.FaceValue = model.FaceValue.Value;
            st.SecurityCode = product.SecurityCode;
            st.SecurityName = product.SecurityName;
            st.Discount_Premium = model.DiscountValue.Value;
            st.Currency = product.Currency;
            (st.BuyDiscountRate, st.SellDiscountRate) = model.BookingTransactionType == BookingTransactionType.Buy
                                            ? (model.DiscountRate, st.SellDiscountRate)
                                            : (st.BuyDiscountRate, model.DiscountRate);

            if (product.CouponRate.HasValue)
                st.CouponRate = product.CouponRate.Value;

            if (model.BookingType == BookingType.Customer)
            {
                st.CustomerPortfolioId = securityBooking.CustomerPortfolioId.ToString();
                st.OwnerId = securityBooking.CustomerPortfolioId?.ToString();
                st.SubAccountId = model.SubAccountId?.ToString();
                if (st.BookingTransactionType == BookingTransactionType.Sell)
                    st.CustomerTransactionType = BookingTransactionType.Sell;
                else
                    st.CustomerTransactionType = BookingTransactionType.Buy;

                await SubAccountChecks(model.SubAccountId.Value, st.Consideration, st.BookingType, st.BookingTransactionType);
            }
            else
            {
                st.OwnerId = securityBooking.CounterPartyId;
            }

            if (!existed)
            {
                if (model.DirtyPrice is null)
                    throw new ValidationException("Dirty price is null");
                if (model.AccruedInterest is null)
                    throw new ValidationException("Accrued interest is null");
                if (model.Price is null)
                    throw new ValidationException("Price is null");

                if (model.BookingType == BookingType.CouterParty)
                {
                    if (model.BookingTransactionType == BookingTransactionType.Buy)
                    {
                        securityBooking.FaceValue = model.FaceValue.Value;
                        securityBooking.Position = model.FaceValue.Value;
                        securityBooking.Consideration = model.Consideration.Value;
                    }
                    else
                    {
                        securityBooking.FaceValue = (-model.FaceValue.Value);
                        securityBooking.Position = (-model.FaceValue.Value);
                        securityBooking.Consideration = (-model.Consideration.Value);

                        st.FaceValue = (-model.FaceValue.Value);
                        st.Consideration = (-model.Consideration.Value);
                    }
                }
                else
                {
                    securityBooking.FaceValue -= model.FaceValue.Value;
                    securityBooking.Position -= model.FaceValue.Value;
                    securityBooking.Consideration -= model.Consideration.Value;
                }
                // securityBooking.Discount_Premium = calc.DiscountPremiumAmount;
                securityBooking.Price = model.Price.Value;
                securityBooking.DirtyPrice = model.DirtyPrice.Value;
                securityBooking.AccruedInterest = model.AccruedInterest.Value;
                //   st.Discount_Premium = calc.DiscountPremiumAmount;

                await _securityBookingRepository.AddAsync(securityBooking);
                request.SecurityBookingId = securityBooking.Id;
            }
            else
            {
                description = $"purchase of additional security created and approved for {securityBooking.BookingType.ToString()} by {user.FullName}";
                securityBooking.Id = existingSecurity.Id;

                await _securityBookingRepository.UpdateAsync(securityBooking);
            }

            request.RequestStatus = RequestStatus.Approved;

            await SetJournalReference(request, securityBooking, product, st);

            switch (model.BookingTransactionType)
            {
                case BookingTransactionType.Buy:

                    if (existingSecurity is null)
                    {
                        try
                        {
                            switch (model.Portfolio_Type_Category)
                            {
                                case Portfolio_Type_Category.FVPL:
                                    await _discountAccountEntry.LongBuy(securityBooking.Id, request.Id, user, st, token, model);
                                    break;
                                case Portfolio_Type_Category.FVOCI:
                                    await _discountAccountEntry.Fvoci_LongBuy(securityBooking.Id, request.Id, user, st, token, model);
                                    break;
                                case Portfolio_Type_Category.Amortized_Cost:
                                    await _discountAccountEntry.Amortised_Buy(securityBooking.Id, request.Id, user, st, token, model);
                                    break;
                                default:
                                    break;
                            }
                            st.IsCompleted = true;
                            st.IsJournalPosted = true;
                        }
                        catch (Exception ex)
                        {
                            if (!existed)
                                await _securityBookingRepository.DeleteAsync(securityBooking);

                            throw new ValidationException($"Error in BookDiscountInstrument Buy : {ex.Message}");
                        }

                        break;
                    }

                    if (existingSecurity.FaceValue < 0)
                    {
                        try
                        {
                            var newFaceValues = 0m;

                            if (st.BookingType == BookingType.CouterParty)
                                newFaceValues = st.FaceValue + existingSecurity.FaceValue;
                            else
                                newFaceValues = existingSecurity.FaceValue - st.FaceValue;

                            if (newFaceValues < 0)
                            {
                                if (st.BookingType == BookingType.CouterParty)
                                    await _accountingEntry.ShortBuy_TB(securityBooking.Id, request.Id, user, st.ValueDate, st.Price, st.FaceValue, 0, st, token);
                                else
                                    await _accountingEntry.ShortSale_TB(securityBooking.Id, model, user, st, token);

                                securityBooking.ShortBuyBalancing(st);

                                break;
                            }
                            if (newFaceValues >= 0)
                            {
                                await _accountingEntry.OverBuyingTopUp_TB(securityBooking.Id, model, user, st, token);

                                securityBooking.OverBuyingTopUpBalancing(st);

                                break;
                            }
                            st.IsCompleted = true;
                            st.IsJournalPosted = true;
                        }
                        catch (Exception ex)
                        {
                            if (!existed)
                                await _securityBookingRepository.DeleteAsync(securityBooking);

                            throw new ValidationException($"Error in BookDiscountInstrument Buy (existingSecurity.FaceValue < 0) : {ex.Message}");
                        }
                    }
                    else
                    {
                        try
                        {
                            if (st.BookingType == BookingType.CouterParty)
                            {
                                await _accountingEntry.TopUp_TB(securityBooking.Id, model, user, st, token);

                                //switch (model.Portfolio_Type_Category)
                                //{
                                //    case Portfolio_Type_Category.FVPL:
                                //        await _accountingEntry.TopUp_TB(securityBooking.Id, request.Id, user, DateOnly.FromDateTime(DateTime.Now.Date), st.FaceValue, st.Price, st, token);
                                //        break;
                                //    case Portfolio_Type_Category.FVOCI:
                                //        await _accountingEntry.Fvoci_AdditionalPurchase_TB(securityBooking.Id, request.Id, user, st, token);
                                //        break;
                                //    //case Portfolio_Type_Category.Amortized_Cost:
                                //    //    await _accountingEntry.Amortised_Buy(securityBooking.Id, request.Id, user, st, token);
                                //    //    break;
                                //    default:
                                //        break;
                                //}
                            }
                            else
                            {
                                await _accountingEntry.LongplusSell_TB(securityBooking.Id, request.Id, user, st, token, model);
                            }

                            securityBooking.TopUpBalancing(st);
                            st.IsCompleted = true;
                            st.IsJournalPosted = true;
                        }
                        catch (Exception ex)
                        {
                            if (!existed)
                                await _securityBookingRepository.DeleteAsync(securityBooking);

                            throw new ValidationException($"Error in BookDiscountInstrument Buy (else block) : {ex.Message}");
                        }
                    }

                    await _securityBookingRepository.UpdateAsync(securityBooking);
                    break;


                case BookingTransactionType.Sell:

                    if (existingSecurity is null)
                    {
                        // 🔹 No existing position = Short Sale
                        try
                        {
                            await _accountingEntry.ShortSale_TB(securityBooking.Id, model, user, st, token);

                            securityBooking.DirtyPrice = (securityBooking.Consideration / securityBooking.FaceValue) * 100;
                            st.IsCompleted = true;
                            st.IsJournalPosted = true;
                        }
                        catch (Exception ex)
                        {
                            if (!existed)
                                await _securityBookingRepository.DeleteAsync(securityBooking);

                            throw new ValidationException($"Error in BookDiscountInstrument Sell (ShortSale): {ex.Message}");
                        }
                        break;
                    }

                    // 🔹 We have an existing security
                    var newFaceValue = st.FaceValue - existingSecurity.FaceValue;

                    if (newFaceValue < 0)
                    {
                        // 🔹 Oversell (selling more than held)
                        try
                        {
                            await _accountingEntry.OverSell_TB(securityBooking.Id, model, user, st, token);

                            //switch (model.Portfolio_Type_Category)
                            //{
                            //    case Portfolio_Type_Category.FVPL:
                            //        await _accountingEntry.OverSell_TB(securityBooking.Id, model, user, st, token);
                            //        break;
                            //    case Portfolio_Type_Category.FVOCI:
                            //        await _accountingEntry.Fvoci_OverSell_TB(securityBooking.Id, request.Id, st, user, token);
                            //        break;
                            //}

                            securityBooking.OverSellBalancing(st);

                            st.IsCompleted = true;
                            st.IsJournalPosted = true;
                        }
                        catch (Exception ex)
                        {
                            if (!existed)
                                await _securityBookingRepository.DeleteAsync(securityBooking);

                            throw new ValidationException($"Error in BookDiscountInstrument Sell (Oversell): {ex.Message}");
                        }
                    }
                    else if (newFaceValue == 0)
                    {
                        // 🔹 Full liquidation (selling everything)
                        try
                        {
                            await _accountingEntry.LongplusSell_TB(securityBooking.Id, request.Id, user, st, token, model);

                            //switch (model.Portfolio_Type_Category)
                            //{
                            //    case Portfolio_Type_Category.FVPL:
                            //        await _accountingEntry.LongplusSell_TB(securityBooking.Id, request.Id, user, st, token, model);
                            //        break;
                            //    case Portfolio_Type_Category.FVOCI:
                            //        await _accountingEntry.Fvoci_LongplusSell_TB(securityBooking.Id, request.Id, user, st, token);
                            //        break;
                            //    case Portfolio_Type_Category.Amortized_Cost:
                            //        // Handle amortized cost if needed
                            //        break;
                            //}

                            securityBooking.LongSellBalancing(st);

                            st.IsCompleted = true;
                            st.IsJournalPosted = true;
                        }
                        catch (Exception ex)
                        {
                            if (!existed)
                                await _securityBookingRepository.DeleteAsync(securityBooking);

                            throw new ValidationException($"Error in BookDiscountInstrument Sell (Full Sell): {ex.Message}");
                        }
                    }
                    else // newFaceValue > 0
                    {
                        // 🔹 Partial sell (still holding some balance)
                        try
                        {

                            if (st.BookingType == BookingType.CouterParty)
                            {
                                await _accountingEntry.LongplusSell_TB(securityBooking.Id, request.Id, user, st, token, model);

                                //switch (model.Portfolio_Type_Category)
                                //{
                                //    case Portfolio_Type_Category.FVPL:
                                //        await _accountingEntry.LongplusSell_TB(securityBooking.Id, request.Id, user, st, token,model);
                                //        break;
                                //    case Portfolio_Type_Category.FVOCI:
                                //        await _accountingEntry.Fvoci_LongplusSell_TB(securityBooking.Id, request.Id, user, st, token);
                                //        break;
                                //}
                            }
                            else
                            {
                                st.OwnerId = securityBooking.CustomerPortfolioId?.ToString();
                                st.SubAccountId = model.SubAccountId?.ToString();

                                await SubAccountChecks(model.SubAccountId.Value, st.Consideration, st.BookingType, st.BookingTransactionType);

                                await _accountingEntry.AdditionalPurchase_TB(securityBooking.Id, request.Id, user, st, token);

                                //switch (model.Portfolio_Type_Category)
                                //{
                                //    case Portfolio_Type_Category.FVPL:
                                //        await _accountingEntry.AdditionalPurchase_TB(securityBooking.Id, request.Id, user, st, token);
                                //        break;
                                //    case Portfolio_Type_Category.FVOCI:
                                //        await _accountingEntry.Fvoci_AdditionalPurchase_TB(securityBooking.Id, request.Id, user, st, token);
                                //        break;
                                //}
                            }

                            securityBooking.Discount_Premium = st.Discount_Premium;
                            securityBooking.LongSellBalancing(st);

                            st.IsCompleted = true;
                            st.IsJournalPosted = true;
                        }
                        catch (Exception ex)
                        {
                            if (!existed)
                                await _securityBookingRepository.DeleteAsync(securityBooking);

                            throw new ValidationException($"Error in BookDiscountInstrument Sell (Partial Sell): {ex.Message}");
                        }
                    }

                    break;
            }


            await _repo.UpdateAsync(request);

            st.SecurityBookingId = securityBooking.Id;
            st.SecurityBookingRequestId = request.Id;
            st.SetSettlementNarration();
            await _repoTransaction.AddAsync(st);
            await _securityBookingRepository.UpdateAsync(securityBooking);

            if (model.BookingType != BookingType.CouterParty)
                await UpdateSubAccount(model.SubAccountId.Value, st.FaceValue, model.BookingType.Value, model.BookingTransactionType);

            if (product.ProductType == ProductType.InterestBearing && !existed)
                await CreateCouponSchedule(securityBooking, product, model.Portfolio_Type_Category.Value);


            if (model.BookingType == BookingType.Customer)
                await UpdateCustomerSecurityPosition(st);

            await _activitylogService.AddLog(new() { Description = description, SecurityBookingId = securityBooking.Id, SecurityBookingRequestId = request.Id });
            return description;
        }

        private async Task<string> BookInterestBearingInstrument(SecurityBookingRequest request, AppUser user, string token, NewBookingModel model, SecurityBooking securityBooking, Product product, string description, bool existed, SecurityBooking existingSecurity)
        {
            var calc = _calculator.AllBondCalc(new()
            {
                CleanPrice = model.Price.Value,
                FaceValue = model.FaceValue.Value,
                CouponRate = product.CouponRate,
                Interval = product.CouponFrequency,
                ValueDate = model.ValueDate.Value,
                MaturityDate = product.MaturityDate,
            }).Data;

            model.AccruedInterest = calc.AccruedInterest;
            model.DirtyPrice = calc.DirtyPrice;
            model.Yield = calc.YieldRate;
            model.Consideration = calc.BondConsideration;

            SecurityTransaction securityTransaction = new();
            securityTransaction.IsCompleted = false;
            securityTransaction.IsJournalPosted = false;
            securityTransaction.AccruedInterest = calc.AccruedInterest;
            //securityTransaction.AccruedInterest = model.AccruedInterest.Value;

            securityTransaction.BookingType = model.BookingType.Value;
            securityTransaction.BookingTransactionType = model.BookingTransactionType;
            securityTransaction.CustomerTransactionType = model.BookingTransactionType;
            securityTransaction.Consideration = calc.BondConsideration;
            //securityTransaction.Consideration = model.Consideration.Value;

            securityTransaction.ValueDate = model.ValueDate.Value;
            securityTransaction.TradeDate = model.TradeDate.Value;
            securityTransaction.CustodyFee = model.CustodyFee;
            securityTransaction.DirtyPrice = calc.DirtyPrice;
            //securityTransaction.DirtyPrice = model.DirtyPrice.Value;

            securityTransaction.FMDQCharge = model.FMDQCharge;
            securityTransaction.WithHoldingTax = model.WithHoldingTax;
            securityTransaction.Yield = calc.YieldRate;
            //securityTransaction.Yield = model.Yield.Value;

            securityTransaction.Price = model.Price.Value;
            securityTransaction.FaceValue = model.FaceValue.Value;
            securityTransaction.SecurityCode = product.SecurityCode;
            securityTransaction.SecurityName = product.SecurityName;
            securityTransaction.Currency = product.Currency;
            securityTransaction.Created_By = user.FullName;
            securityTransaction.Created_By_Id = user.UserId;
            securityTransaction.Created_By_Branch = user.BranchCode;
            securityTransaction.Approved_By = user.FullName;
            securityTransaction.Approved_By_Id = user.UserId;
            securityTransaction.Approved_By_Branch_Id = user.BranchCode;
            securityTransaction.ApprovedOn = DateTime.UtcNow;

            if (product.CouponRate.HasValue)
                securityTransaction.CouponRate = product.CouponRate.Value;

            if (model.BookingType == BookingType.Customer)
            {
                //st.CustomerPortfolioId = securityBooking.CustomerPortfolioId.ToString();
                securityTransaction.CustomerPortfolioId = model.CustomerPortfolioId.ToString();
                securityTransaction.OwnerId = securityBooking.CustomerPortfolioId?.ToString();
                securityTransaction.SubAccountId = model.SubAccountId?.ToString();

                securityTransaction.CustomerTransactionType = securityTransaction.BookingTransactionType == BookingTransactionType.Sell ? BookingTransactionType.Sell : BookingTransactionType.Buy;

                //check customer account balance from subAccounts table
                await SubAccountChecks(model.SubAccountId.Value, securityTransaction.Consideration, securityTransaction.BookingType, securityTransaction.BookingTransactionType);
            }
            else
            {
                securityTransaction.OwnerId = securityBooking.CounterPartyId;
            }

            if (!existed)
            {
                if (model.DirtyPrice is null)
                    throw new ValidationException("Dirty price is null");
                if (model.AccruedInterest is null)
                    throw new ValidationException("Accrued interest is null");
                if (model.Price is null)
                    throw new ValidationException("Price is null");

                if (model.BookingType == BookingType.CouterParty)
                {
                    if (model.BookingTransactionType == BookingTransactionType.Buy)
                    {
                        securityBooking.FaceValue = model.FaceValue.Value;
                        securityBooking.Position = model.FaceValue.Value;
                        securityBooking.Consideration = model.Consideration.Value;

                        securityTransaction.FaceValue = model.FaceValue.Value;
                        securityTransaction.Consideration = model.Consideration.Value;
                    }
                    else
                    {
                        securityBooking.FaceValue = -model.FaceValue.Value;
                        securityBooking.Position = -model.FaceValue.Value;
                        securityBooking.Consideration = -model.Consideration.Value;
                        securityTransaction.FaceValue = -model.FaceValue.Value;
                        securityTransaction.Consideration = -model.Consideration.Value;
                    }
                }
                else //Booking type is customer
                {
                    securityBooking.FaceValue -= model.FaceValue.Value;
                    securityBooking.Position -= model.FaceValue.Value;
                    securityBooking.Consideration -= model.Consideration.Value;
                }

                securityBooking.Discount_Premium = calc.DiscountPremiumAmount;
                //securityBooking.Discount_Premium = model.DiscountValue ?? 0M;
                securityBooking.Price = model.Price.Value;
                securityBooking.DirtyPrice = model.DirtyPrice.Value;
                securityBooking.AccruedInterest = model.AccruedInterest.Value;
                securityTransaction.Discount_Premium = calc.DiscountPremiumAmount;
                //securityTransaction.Discount_Premium = model.DiscountValue ?? 0M;

                await _securityBookingRepository.AddAsync(securityBooking);

                request.SecurityBookingId = securityBooking.Id;
            }
            else
            {
                description = $"purchase of additional security created and approved for {securityBooking.BookingType.ToString()} by {user.FullName}";
                securityBooking.Id = existingSecurity.Id;

                await _securityBookingRepository.UpdateAsync(securityBooking);
            }

            //request.RequestStatus = RequestStatus.Approved;

            await SetJournalReference(request, securityBooking, product, securityTransaction);

            /*
            Customer BUY
                Booking does exist(Bank sells what they don't have)
                        Bank ShortSale
                        FVPL: FVOCI: Armotized

                Booking exist(bank sells what they have)
	            	 new faceValue < 0
                     Bank ShortSale

	            	 new faceValue >= 0
                     Bank Long+Sale(normal sale)
             */

            switch (model.BookingTransactionType)
            {
                case BookingTransactionType.Buy:

                    if (existingSecurity is null && model.BookingType == BookingType.CouterParty) // Booking does not exist and Bank buys new instrument
                    {
                        try
                        {
                            switch (model.Portfolio_Type_Category)
                            {
                                case Portfolio_Type_Category.FVPL:
                                    await _accountingEntry.LongBuy(securityBooking.Id, request.Id, user, securityTransaction, token, calc);
                                    break;
                                case Portfolio_Type_Category.FVOCI:
                                    await _accountingEntry.Fvoci_LongBuy(securityBooking.Id, request.Id, user, securityTransaction, token, calc);
                                    break;
                                case Portfolio_Type_Category.Amortized_Cost:
                                    await _accountingEntry.Amortised_Buy(securityBooking.Id, request.Id, user, securityTransaction, token, calc);
                                    break;
                                default:
                                    break;
                            }
                            securityTransaction.IsCompleted = true;
                            securityTransaction.IsJournalPosted = true;
                        }
                        catch (Exception ex)
                        {
                            if (!existed)
                                await _securityBookingRepository.DeleteAsync(securityBooking);

                            throw new ValidationException($"Error in BookInterestBearingInstrument Buy : {ex.Message}");
                        }

                        break;
                    }

                    else if (existingSecurity is null && model.BookingType == BookingType.Customer) //Booking does exist (Bank sells what they don't have to customer)
                    {
                        try
                        {
                            switch (model.Portfolio_Type_Category)
                            {
                                case Portfolio_Type_Category.FVPL:
                                    await _accountingEntry.ShortSale(securityBooking.Id, request.Id, securityTransaction, user, token, calc);
                                    break;

                                case Portfolio_Type_Category.FVOCI:
                                    await _accountingEntry.Fvoci_ShortSale(securityBooking.Id, request.Id, securityTransaction, user, token, calc);
                                    break;
                                default:
                                    break;
                            }

                            securityTransaction.IsCompleted = true;
                            securityTransaction.IsJournalPosted = true;

                            securityBooking.ShortSellBalancing(securityTransaction);

                            break;
                        }
                        catch (Exception ex)
                        {
                            if (!existed)
                                await _securityBookingRepository.DeleteAsync(securityBooking);

                            throw new ValidationException($"Error in BookInterestBearingInstrument Buy (existing security is null and bookingType is counter Party) : {ex.Message}");
                        }

                    }

                    else if (existingSecurity is not null && existingSecurity.FaceValue < 0)
                    {
                        try
                        {
                            var newFaceValue = 0m;

                            if (securityTransaction.BookingType == BookingType.CouterParty)
                                newFaceValue = existingSecurity.FaceValue + securityTransaction.FaceValue;  // - 2,000,000 + (+1,000,000) = - 1,000,000 || bank is buying
                            else
                                newFaceValue = existingSecurity.FaceValue - securityTransaction.FaceValue;  // - 2,000,000 - (+1,000,000) = - 3,000,000 || bank is selling

                            if (newFaceValue < 0)
                            {
                                switch (model.Portfolio_Type_Category)
                                {
                                    case Portfolio_Type_Category.FVPL:
                                        if (securityTransaction.BookingType == BookingType.CouterParty)
                                            await _accountingEntry.ShortBuy(securityBooking.Id, request.Id, user, securityTransaction.ValueDate, securityTransaction, 0, token);
                                        else
                                            await _accountingEntry.ShortSale(securityBooking.Id, request.Id, securityTransaction, user, token, calc);
                                        break;
                                    case Portfolio_Type_Category.FVOCI:
                                        if (securityTransaction.BookingType == BookingType.CouterParty)
                                            await _accountingEntry.Fvoci_ShortplusBuy(securityBooking.Id, request.Id, user, securityTransaction, token);
                                        else
                                            await _accountingEntry.Fvoci_ShortSale(securityBooking.Id, request.Id, securityTransaction, user, token, calc);
                                        break;
                                    default:
                                        break;
                                }

                                if (securityTransaction.BookingType == BookingType.CouterParty)
                                    securityBooking.ShortBuyBalancing(securityTransaction);

                                if (securityTransaction.BookingType == BookingType.Customer)
                                    securityBooking.ShortSellBalancing(securityTransaction);

                                break;
                            }
                            if (newFaceValue >= 0) //Bank Top Up or OverBuy || Bank sells from what they have, customer buys
                            {
                                switch (model.Portfolio_Type_Category)
                                {
                                    case Portfolio_Type_Category.FVPL:
                                        if (securityTransaction.BookingType == BookingType.CouterParty)
                                            await _accountingEntry.OverBuyingTopUp(securityBooking.Id, request.Id, user, securityTransaction.ValueDate, securityTransaction, 0, token);
                                        else
                                            await _accountingEntry.LongplusSell(securityBooking.Id, request.Id, user, securityTransaction, token);
                                        break;
                                    case Portfolio_Type_Category.FVOCI:
                                        if (securityTransaction.BookingType == BookingType.CouterParty)
                                            await _accountingEntry.Fvoci_OverBuyingTopUp(securityBooking.Id, request.Id, user, securityTransaction, token);
                                        else
                                            await _accountingEntry.Fvoci_LongplusSell(securityBooking.Id, request.Id, user, securityTransaction, token);
                                        break;
                                    default:
                                        break;
                                }

                                if (securityTransaction.BookingType == BookingType.CouterParty)
                                    securityBooking.OverBuyingTopUpBalancing(securityTransaction);

                                if (securityTransaction.BookingType == BookingType.Customer)
                                    securityBooking.LongSellBalancing(securityTransaction);

                                break;
                            }

                            securityTransaction.IsCompleted = true;
                            securityTransaction.IsJournalPosted = true;
                        }
                        catch (Exception ex)
                        {
                            if (!existed)
                                await _securityBookingRepository.DeleteAsync(securityBooking);

                            throw new ValidationException($"Error in BookInterestBearingInstrument Buy (existingSecurity.FaceValue < 0) : {ex.Message}");
                        }
                    }
                    else
                    {
                        try
                        {
                            if (securityTransaction.BookingType == BookingType.CouterParty)
                            {
                                switch (model.Portfolio_Type_Category)
                                {
                                    case Portfolio_Type_Category.FVPL:
                                        await _accountingEntry.TopUp(securityBooking.Id, request.Id, user, DateOnly.FromDateTime(DateTime.Now.Date), securityTransaction, token, calc);
                                        break;
                                    case Portfolio_Type_Category.FVOCI:
                                        await _accountingEntry.Fvoci_AdditionalPurchase(securityBooking.Id, request.Id, user, securityTransaction, token, calc);
                                        break;
                                    case Portfolio_Type_Category.Amortized_Cost:
                                        await _accountingEntry.Amortised_Buy(securityBooking.Id, request.Id, user, securityTransaction, token, calc);
                                        break;
                                    default:
                                        break;
                                }
                            }
                            else
                            {
                                //sell to customer
                                await _accountingEntry.LongplusSell(securityBooking.Id, request.Id, user, securityTransaction, token);
                            }

                            securityBooking.TopUpBalancing(securityTransaction);

                            securityTransaction.IsCompleted = true;
                            securityTransaction.IsJournalPosted = true;
                        }
                        catch (Exception ex)
                        {
                            if (!existed)
                                await _securityBookingRepository.DeleteAsync(securityBooking);

                            throw new ValidationException($"Error in BookInterestBearingInstrument Buy (else block) : {ex.Message}");
                        }
                    }

                    await _securityBookingRepository.UpdateAsync(securityBooking);

                    break;


                case BookingTransactionType.Sell:

                    if (existingSecurity is null)
                    {
                        try
                        {
                            switch (model.Portfolio_Type_Category)
                            {
                                case Portfolio_Type_Category.FVPL:
                                    await _accountingEntry.ShortSale(securityBooking.Id, request.Id, securityTransaction, user, token, calc);
                                    break;
                                case Portfolio_Type_Category.FVOCI:
                                    await _accountingEntry.Fvoci_ShortSale(securityBooking.Id, request.Id, securityTransaction, user, token, calc);
                                    break;
                                default:
                                    break;
                            }

                            securityBooking.DirtyPrice = (securityBooking.Consideration / securityBooking.FaceValue) * 100;

                            securityTransaction.IsCompleted = true;
                            securityTransaction.IsJournalPosted = true;
                        }
                        catch (Exception ex)
                        {
                            if (!existed)
                                await _securityBookingRepository.DeleteAsync(securityBooking);

                            throw new ValidationException($"Error in BookInterestBearingInstrument Sell : {ex.Message}");
                        }

                        break;
                    }
                    else
                    {
                        var newfacevalue = existingSecurity.FaceValue - securityTransaction.FaceValue;

                        if (newfacevalue < 0)
                        {
                            //over sell a long position
                            try
                            {
                                switch (model.Portfolio_Type_Category)
                                {
                                    case Portfolio_Type_Category.FVPL:
                                        await _accountingEntry.OverSell(securityBooking.Id, request.Id, securityTransaction, user, token);

                                        break;
                                    case Portfolio_Type_Category.FVOCI:
                                        await _accountingEntry.Fvoci_OverSell(securityBooking.Id, request.Id, securityTransaction, user, token);
                                        break;
                                    default:
                                        break;
                                }
                                securityBooking.OverSellBalancing(securityTransaction);
                                break;
                            }
                            catch (Exception ex)
                            {
                                if (!existed)
                                    await _securityBookingRepository.DeleteAsync(securityBooking);

                                throw new ValidationException($"Error in BookInterestBearingInstrument Sell : {ex.Message}");
                            }
                        }

                        else
                        {
                            try
                            {
                                if (securityTransaction.BookingType == BookingType.CouterParty)
                                {
                                    switch (model.Portfolio_Type_Category)
                                    {
                                        case Portfolio_Type_Category.FVPL:
                                            await _accountingEntry.LongplusSell(securityBooking.Id, request.Id, user, securityTransaction, token);
                                            break;
                                        case Portfolio_Type_Category.FVOCI:
                                            await _accountingEntry.Fvoci_LongplusSell(securityBooking.Id, request.Id, user, securityTransaction, token);
                                            break;
                                        case Portfolio_Type_Category.Amortized_Cost:
                                            break;
                                        default:
                                            break;
                                    }
                                }
                                else
                                {
                                    securityTransaction.OwnerId = securityBooking.CustomerPortfolioId?.ToString();
                                    securityTransaction.SubAccountId = model.SubAccountId?.ToString();

                                    await SubAccountChecks(model.SubAccountId.Value, securityTransaction.Consideration, securityTransaction.BookingType, securityTransaction.BookingTransactionType);

                                    switch (model.Portfolio_Type_Category)
                                    {
                                        case Portfolio_Type_Category.FVPL:
                                            await _accountingEntry.AdditionalPurchase(securityBooking.Id, request.Id, user, securityTransaction, token, calc);
                                            break;
                                        case Portfolio_Type_Category.FVOCI:
                                            await _accountingEntry.Fvoci_AdditionalPurchase(securityBooking.Id, request.Id, user, securityTransaction, token, calc);
                                            break;
                                    }
                                }

                                securityBooking.Discount_Premium = securityTransaction.Discount_Premium;

                                securityBooking.LongSellBalancing(securityTransaction);
                            }
                            catch (Exception ex)
                            {
                                if (!existed)
                                {
                                    await _securityBookingRepository.DeleteAsync(securityBooking);
                                }

                                throw new ValidationException($"Error in BookInterestBearingInstrument Buy : {ex.Message}");
                            }
                        }

                        securityTransaction.IsCompleted = true;
                        securityTransaction.IsJournalPosted = true;
                    }

                    break;
                default:
                    break;
            }

            request.RequestStatus = RequestStatus.Approved;

            await _repo.UpdateAsync(request);

            securityTransaction.SecurityBookingId = securityBooking.Id;
            securityTransaction.SecurityBookingRequestId = request.Id;
            securityTransaction.SetSettlementNarration();
            await _repoTransaction.AddAsync(securityTransaction);

            await _securityBookingRepository.UpdateAsync(securityBooking);

            if (model.BookingType == BookingType.Customer)
            {
                await UpdateSubAccount(model.SubAccountId.Value, securityTransaction.FaceValue, model.BookingType.Value, model.BookingTransactionType);
                await UpdateCustomerSecurityPosition(securityTransaction);
            }

            if (product.ProductType == ProductType.InterestBearing && !existed)
                await CreateCouponSchedule(securityBooking, product, model.Portfolio_Type_Category.Value);

            await _activitylogService.AddLog(new() { Description = description, SecurityBookingId = securityBooking.Id, SecurityBookingRequestId = request.Id });

            return description;
        }

        private async Task SetJournalReference(SecurityBookingRequest request, SecurityBooking securityBooking, Product product, SecurityTransaction st)
        {
            var journalTransactionCode = GenerateJournalPostId(securityBooking, st, product);
            request.JournalPostingReference = journalTransactionCode;
            st.JournalPostingReference = journalTransactionCode;
        }

        private async Task ApproveModification(SecurityBookingRequest request, AppUser user)
        {
            if (request.SecurityBookingId is null)
                throw new ValidationException("No security booking attached to this request");

            var securityBooking = await _securityBookingRepository.GetByIdAsync(request.SecurityBookingId.Value);
            if (securityBooking is null)
                throw new ValidationException("Security booking not found");

            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var model = JsonSerializer.Deserialize<NewBookingModel>(request.MetaInfo, options);

            securityBooking.MapToBooking(model);

            var description = $"{securityBooking.BookingType.ToString()} modification approved by {user.FullName}";
            request.LastComment = description;
            request.RequestStatus = RequestStatus.Approved;

            await _securityBookingRepository.UpdateAsync(securityBooking);
            await _repo.UpdateAsync(request);

            await _activitylogService.AddLog(new() { Description = description, SecurityBookingId = securityBooking.Id, SecurityBookingRequestId = request.Id });
        }

        private static string Approvemsg(RequestStatus status)
        {
            if (status == RequestStatus.InIssue)
                return "Rejected";
            if (status == RequestStatus.Approved)
                return "Approved";

            return "";
        }

        async Task<SubAccount> SubAccountChecks(Guid subaccountId, decimal amount, BookingType bookingType, BookingTransactionType bookingTransactionType)
        {
            var record = await _repoSubAccount.GetBy(c => c.Id == subaccountId);
            if (record is null)
                throw new ValidationException("Sub Account not found");

            if (bookingTransactionType == BookingTransactionType.Sell && bookingType == BookingType.Customer)
                amount = (amount * (-1));

            var balance = (record.Amount + amount);
            if (balance < 0)
                throw new ValidationException($"Insufficient balance in subaccount {record.Name},{record.Currency} {record.Amount}");

            return record;
        }

        async Task UpdateSubAccount(Guid subaccountId, decimal amount, BookingType bookingType, BookingTransactionType bookingTransactionType)
        {
            if (bookingType == BookingType.CouterParty)
                return;

            var subAccount = await SubAccountChecks(subaccountId, amount, bookingType, bookingTransactionType);

            if (bookingTransactionType == BookingTransactionType.Sell && bookingType == BookingType.Customer)
                amount = (amount * (-1));

            subAccount.Amount += amount;
            await _repoSubAccount.UpdateAsync(subAccount);


        }

        private async Task CreateCouponSchedule(SecurityBooking bookinig, Product product, Portfolio_Type_Category portfolio_Type_Category)
        {
            List<CouponSchedule> couponDates = new List<CouponSchedule>();

            int compInterestInterval;

            switch (product.CouponFrequency)
            {
                case SecurityPurchaseIntervals.SemiAnnually:
                    compInterestInterval = 2;
                    break;
                case SecurityPurchaseIntervals.Annually:
                    compInterestInterval = 1;
                    break;
                case SecurityPurchaseIntervals.Quaterly:
                    compInterestInterval = 4;
                    break;
                case SecurityPurchaseIntervals.Monthly:
                    compInterestInterval = 12;
                    break;
                default:
                    compInterestInterval = 0;
                    break;
            }

            TimeOnly time = new TimeOnly(0, 0, 0);
            DateOnly valueDate = bookinig.ValueDate;
            while (valueDate < bookinig.MaturityDate)
            {

                DateTime nextCouponDate = COUPNCDCalc(valueDate.ToDateTime(time), bookinig.MaturityDate.ToDateTime(time), compInterestInterval);

                var securityCouponDates = new CouponSchedule
                {
                    SecurityBookingId = bookinig.Id,
                    CouponDate = DateOnly.FromDateTime(nextCouponDate),
                    Portfolio_Type_Category = portfolio_Type_Category,
                    SecurityCode = bookinig.SecurityCode,
                    CouponFrequency = product.CouponFrequency.Value,
                    Currency = bookinig.Currency,
                    CouponRate = product.CouponRate.Value,
                    DayCountBasis = product.CountBasis,
                };

                couponDates.Add(securityCouponDates);
                valueDate = DateOnly.FromDateTime(nextCouponDate);
            }

            await _securityCouponDates.AddManyAsync(couponDates);
        }

        public static DateTime COUPNCDCalc(DateTime valueDate, DateTime maturityDate, int interval)
        {
            var nextCouponDate = Financial.CoupNCD(valueDate, maturityDate, (Frequency)interval, (DayCountBasis)1);

            return nextCouponDate;

        }

        private async Task UpdateCustomerSecurityPosition(SecurityTransaction securityTransaction)
        {
            CustomerSecurityBooking booking = null;

            //string portofolioIdString = transaction.CustomerPortfolioId.ToString();

            //var existingbooking = await _customerBooking.GetBy(c => c.SecurityBookingId == transaction.SecurityBookingId && portofolioIdString == transaction.CustomerPortfolioId);

            var existingbooking = await _customerBooking.GetBy(c => c.SecurityBookingId == securityTransaction.SecurityBookingId);

            if (existingbooking is not null)
                booking = existingbooking;

            else
            {
                booking = new();
                booking.SecurityBookingId = securityTransaction.SecurityBookingId;
                booking.CustomerPortfolioId = Guid.Parse(securityTransaction.CustomerPortfolioId);
            }

            if (securityTransaction.BookingTransactionType == BookingTransactionType.Buy)
                booking.Position += securityTransaction.FaceValue;
            else
                booking.Position -= securityTransaction.FaceValue;

            if (existingbooking is not null)
                await _customerBooking.UpdateAsync(booking);
            else
                await _customerBooking.AddAsync(booking);
        }

        private async Task ApprovePledgeCreation(SecurityBookingRequest request, AppUser user, string token)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var model = JsonSerializer.Deserialize<NewBookingModel>(request.MetaInfo, options);

            if (model.ProductId is null)
                throw new ValidationException("No product selected");


            PledgeInstrument pledgeinstrumentbooking = new();
            //  pledgeinstrumentbooking.ProductType = model.ProductType ?? ProductType.InterestBearing;
            pledgeinstrumentbooking.ProductId = model.ProductId ?? Guid.Empty;
            pledgeinstrumentbooking.BookingType = model.BookingType ?? BookingType.CouterParty;
            pledgeinstrumentbooking.Portfolio_Type_Category = model.Portfolio_Type_Category ?? Portfolio_Type_Category.FVPL;
            pledgeinstrumentbooking.Portfolio_Type_Sub_Category = model.Portfolio_Type_Sub_Category ?? Portfolio_Sub.Sub1;

            pledgeinstrumentbooking.FaceValue = model.FaceValue.Value;

            pledgeinstrumentbooking.Narration = model.Narration;

            pledgeinstrumentbooking.CustomerPortfolioId = model.CustomerPortfolioId;
            pledgeinstrumentbooking.SubAccountId = model.SubAccountId;
            pledgeinstrumentbooking.CounterPartyId = model.CounterPartyId;
            pledgeinstrumentbooking.CounterPartyName = model.CounterPartyName;
            // pledgeinstrumentbooking.MapToBooking(model);

            var product = await _repoProduct.GetByIdAsync(pledgeinstrumentbooking.ProductId);
            if (product is null)
                throw new ValidationException("Product selected for this pledge not found");



            pledgeinstrumentbooking.SecurityCode = product.SecurityCode;
            pledgeinstrumentbooking.SecurityName = product.SecurityName;


            var description = "";


            var existingSecurity = await _securityBookingRepository.GetBy(c => c.SecurityCode == product.SecurityCode);
            if (existingSecurity is null)
                throw new ValidationException(description = $"Pledge creation failed, security not found");

            description = $"Norminate pledge of {pledgeinstrumentbooking.BookingType.ToString()} by {user.FullName}";
            pledgeinstrumentbooking.Created_By = request.Created_By;
            pledgeinstrumentbooking.Created_By_Id = request.Created_By_Id;
            pledgeinstrumentbooking.Created_By_Branch = request.Created_By_Branch;
            pledgeinstrumentbooking.Created_By_BranchName = request.Created_By_BranchName;
            pledgeinstrumentbooking.RequestId = request.Id;
            pledgeinstrumentbooking.ApprovedOn = DateTime.UtcNow;
            pledgeinstrumentbooking.Approved_By = user.FullName;
            pledgeinstrumentbooking.Approved_By_Id = user.UserId;
            pledgeinstrumentbooking.Approved_By_Branch_Id = user.BranchCode;

            await _repoPledgeInstruments.AddAsync(pledgeinstrumentbooking);

            request.RequestStatus = RequestStatus.Approved;
            await _repo.UpdateAsync(request);


            await _activitylogService.AddLog(new() { Description = description, SecurityBookingRequestId = request.Id });






        }

        private string GenerateJournalPostId(SecurityBooking booking, SecurityTransaction transaction, Product product)
        {
            var transactiontypeCode = GetTransactType(transaction.BookingTransactionType);
            var bearingtypeCode = GenerateBearingTypeCode(product.ProductType);
            var instrumentCode = InstrumentCode(product.InterestBearingInstrumentType.ToString());
            var counterparyCode = "";

            if (transaction.BookingType == BookingType.CouterParty)
                counterparyCode = FirstLetters(booking.CounterPartyName);
            else
                counterparyCode = FirstLetters(booking.CustomerPortfolioId.ToString());

            return $"{product.InterestBearingInstrumentType?.ToString()}-{transactiontypeCode}-{bearingtypeCode}-{counterparyCode}-{DateTime.Now.ToString("yyyyMMddHHmmss")}";
        }
        private string GenerateJournalPostIdSoloTrade(SecurityBooking booking, SecurityTransaction transaction, Product product, int count)
        {
            var type = product.ProductType == ProductType.InterestBearing ? "IB" : "DI";
            var instrumentName = product.ProductName.Replace(" ", "");
            var counterParty = FirstLetters(booking.CounterPartyName);
            var maturityDate = product.MaturityDate.ToString("MMMMyyyy");
            var sequenceNumber = (1 + count).ToString();

            var postingRef = $"STTPS-{type}-{instrumentName}-{counterParty}-{maturityDate}-{sequenceNumber}";

            return postingRef;
        }

        private string GenerateJournalPostIdTPSTrade(SecurityBooking booking, SecurityTransaction transaction, Product product, int count)
        {
            var transactiontypeCode = GetTransactType(transaction.BookingTransactionType);
            var type = GenerateBearingTypeCode(product.ProductType);
            var instrumentName = product.ProductName.Replace(" ", "");
            var counterParty = FirstLetters(booking.CounterPartyName);
            var maturityDate = product.MaturityDate.ToString("MMMMyyyy");
            var sequenceNumber = (1 + count).ToString("D5");

            var postingRef = $"{transactiontypeCode}-{type}-{instrumentName}-{booking.BuyCounterParty}-{booking.SellCounterParty}-{maturityDate}-{sequenceNumber}";

            return postingRef;
        }
        private static string GetTransactType(BookingTransactionType transactionType)
        {
            var typecode = "";
            switch (transactionType)
            {
                case BookingTransactionType.Buy:
                    typecode = "B";
                    break;
                case BookingTransactionType.Sell:
                    typecode = "S";
                    break;
                case BookingTransactionType.Pledge:
                    typecode = "P";
                    break;
                case BookingTransactionType.Settlement:
                    typecode = "TPS";
                    break;
                default:
                    break;
            }

            return typecode;
        }

        private static string GenerateBearingTypeCode(ProductType bearingType)
        {
            var code = "";
            switch (bearingType)
            {
                case ProductType.InterestBearing:
                    code = "IB";
                    break;
                case ProductType.NonInterestBearing:
                    code = "DI";
                    break;
            }
            return code;

        }

        static string InstrumentCode(string instrument)
        {
            if (string.IsNullOrWhiteSpace(instrument))
                return string.Empty;

            string[] words = instrument.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

            if (words.Length == 0)
                return string.Empty;

            string result = words[0];

            for (int i = 1; i < words.Length; i++)
            {
                result += words[i][0];
            }

            return result;
        }

        static string FirstLetters(string phrase)
        {
            if (string.IsNullOrWhiteSpace(phrase))
                return string.Empty;

            string[] words = phrase.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            string initials = "";

            foreach (string word in words)
            {
                initials += word[0];
            }

            return initials.ToUpper(); // Optional: ensure the result is in uppercase
        }

        public async Task<(string Charges, string Commission)> FetchChargesAndCommissionParallel(Guid chargeId, Guid commissionId, string token)
        {
            var chargeTask = await FetchChargesAndCommissionInfo(chargeId, token);
            var commissionTask = await FetchChargesAndCommissionInfo(commissionId, token);


            return (chargeTask.LedgerCode, commissionTask.LedgerCode);
        }

        public async Task<ProductCommissionAndFMDQChareges> FetchChargesAndCommissionInfo(Guid id, string token)
        {
            var baseUrl = Environment.GetEnvironmentVariable(EnvNames.TaxandCharges)
                ?? throw new ValidationException($"Missing environment variable: {EnvNames.TaxandCharges}");

            //https://product-mgt-api.dev.bepeerless.co/v1/charges/2d14246a-a4ba-49ca-a073-f5c4074c7fc3/entities
            var url = $"{baseUrl}/v1/charges/{id}/entities";

            var data = await _htppHelper.GetData<ChargeEngineResponse>(url, token, nameof(FetchChargesAndCommissionInfo));

            if (data == null)
                throw new ValidationException("No response received from charge engine.");

            if (data.status?.Equals("success", StringComparison.OrdinalIgnoreCase) == true && data.data != null)
            {
                var firstLedger = data.data.charge_impacted_ledgers?.FirstOrDefault();
                var firstCharge = data.data.charge_value?.FirstOrDefault();

                var ledgerCode = firstLedger?.ledger_code ?? string.Empty;

                decimal chargeAmount = 0m;
                if (decimal.TryParse(firstCharge?.charge_amount, out var parsedCharge))
                {
                    chargeAmount = parsedCharge;
                }

                return new ProductCommissionAndFMDQChareges
                {
                    LedgerCode = ledgerCode,
                    Charge = chargeAmount
                };
            }

            var errorMessage = !string.IsNullOrWhiteSpace(data?.message)
                ? data.message
                : "Unknown error fetching charge and commission info.";

            throw new ValidationException($"Error fetching charge and commission info: {errorMessage}");
        }

    }
}



/* case BookingTransactionType.Sell:

                         if (existingSecurity is null)
                         {
                             try
                             {
                                 await _accountingEntry.ShortSale_TB(securityBooking.Id, request.Id, st.FaceValue, st.Consideration, st.Price, user, st, token);

                                 securityBooking.DirtyPrice = (securityBooking.Consideration / securityBooking.FaceValue) * 100;

                                 st.IsCompleted = true;
                                 st.IsJournalPosted = true;
                             }
                             catch (Exception ex)
                             {
                                 if (!existed)
                                     await _securityBookingRepository.DeleteAsync(securityBooking);

                                 throw new ValidationException($"Error in BookDiscountInstrument Sell : {ex.Message}");
                             }

                             break;
                         }
                         else
                         {
                             var newfacevalue = existingSecurity.FaceValue - st.FaceValue;

                             if (newfacevalue < 0)
                             {
                                 await _accountingEntry.ShortSale_TB(securityBooking.Id, request.Id, st.FaceValue, st.Consideration, st.Price, user, st, token);
                             }

                             else if (newfacevalue >= 0)
                             {
                                 //over sell top up or Top Up
                                 //over sell a long position
                                 try
                                 {
                                     switch (model.Portfolio_Type_Category)
                                     {
                                         case Portfolio_Type_Category.FVPL:
                                             await _accountingEntry.OverSell_TB(securityBooking.Id, request.Id, st.FaceValue, st.Consideration, st.Price, 0, user, st, token);
                                             break;
                                         case Portfolio_Type_Category.FVOCI:
                                             await _accountingEntry.Fvoci_OverSell_TB(securityBooking.Id, request.Id, st, user, token);
                                             break;
                                         default:
                                             break;
                                     }

                                     securityBooking.OverSellBalancing(st);

                                     st.IsCompleted = true;
                                     st.IsJournalPosted = true;
                                 }
                                 catch (Exception ex)
                                 {
                                     if (!existed)
                                         await _securityBookingRepository.DeleteAsync(securityBooking);

                                     throw new ValidationException($"Error in BookDiscountInstrument Sell : {ex.Message}");
                                 }

                                 break;
                             }

                             else
                             {
                                 try
                                 {
                                     if (st.BookingType == BookingType.CouterParty)
                                     {
                                         switch (model.Portfolio_Type_Category)
                                         {
                                             case Portfolio_Type_Category.FVPL:
                                                 await _accountingEntry.LongplusSell_TB(securityBooking.Id, request.Id, user, st, token);
                                                 break;
                                             case Portfolio_Type_Category.FVOCI:
                                                 await _accountingEntry.Fvoci_LongplusSell_TB(securityBooking.Id, request.Id, user, st, token);
                                                 break;
                                             case Portfolio_Type_Category.Amortized_Cost:
                                                 break;
                                             default:
                                                 break;
                                         }
                                     }
                                     else
                                     {
                                         st.OwnerId = securityBooking.CustomerPortfolioId?.ToString();
                                         st.SubAccountId = model.SubAccountId?.ToString();

                                         await SubAccountChecks(model.SubAccountId.Value, st.Consideration, st.BookingType, st.BookingTransactionType);
                                         switch (model.Portfolio_Type_Category)
                                         {
                                             case Portfolio_Type_Category.FVPL:
                                                 await _accountingEntry.AdditionalPurchase_TB(securityBooking.Id, request.Id, user, st, token);
                                                 break;
                                             case Portfolio_Type_Category.FVOCI:
                                                 await _accountingEntry.Fvoci_AdditionalPurchase_TB(securityBooking.Id, request.Id, user, st, token);
                                                 break;
                                         }
                                     }

                                     securityBooking.Discount_Premium = st.Discount_Premium;
                                     securityBooking.LongSellBalancing(st);

                                     st.IsCompleted = true;
                                     st.IsJournalPosted = true;
                                 }
                                 catch (Exception ex)
                                 {
                                     if (!existed)
                                         await _securityBookingRepository.DeleteAsync(securityBooking);

                                     throw new ValidationException($"Error in BookDiscountInstrument Sell : {ex.Message}");
                                 }
                             }
                         }

                         break;
                     default:
                         break; */