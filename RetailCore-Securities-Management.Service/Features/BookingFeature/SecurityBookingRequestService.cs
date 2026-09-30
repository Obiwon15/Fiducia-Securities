using Excel.FinancialFunctions;
using Microsoft.Extensions.Logging;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Domain.Models;
using Microsoft.EntityFrameworkCore;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.AccountEntryFeature;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature;
using RetailCore_Securities_Management.Service.Features.CustomerTradeFeature;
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
        // SEC-288: shared scoped DbContext used to make the whole approval atomic (see ApproveRequest).
        private readonly SecurityDbContext _dbContext;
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
        private readonly IGenericRepository<MarkToMarketInstrument> _mtmInstrumentRepo;
        private readonly ICustomerPortfolioService _customerPortfolioService;
        private readonly IHttpHelper _htppHelper;
        private readonly ILogger<SecurityBookingRequestService> _logger;
        private readonly ICustomerTradeService _customerTradeService;

        /// <summary>
        /// Trade capture depends on a broad slice of the system, so those collaborators are
        /// injected as a single <see cref="SecurityBookingRequestServiceDependencies"/> rather
        /// than as twenty individual parameters. The container resolves the same registered
        /// types either way, so this is a readability change with no behavioural difference.
        /// </summary>
        public SecurityBookingRequestService(SecurityBookingRequestServiceDependencies dependencies)
        {
            ArgumentNullException.ThrowIfNull(dependencies);

            _securityBookingRepository = dependencies.SecurityBookingRepository;
            _repo = dependencies.SecurityBookingRequestRepository;
            _activitylogService = dependencies.ActivityLogService;
            _repoProduct = dependencies.RepoProduct;
            _accountingEntry = dependencies.AccountingEntry;
            _calculator = dependencies.Calculator;
            _repoTransaction = dependencies.RepoTransaction;
            _repoSubAccount = dependencies.RepoSubAccount;
            _securityCouponDates = dependencies.SecurityCouponDates;
            _customerBooking = dependencies.CustomerBooking;
            _discountCalc = dependencies.DiscountCalc;
            _repoPledgeInstruments = dependencies.RepoPledgeInstruments;
            _journalPostService = dependencies.JournalPostService;
            _repoPortfolioCategory = dependencies.RepoPortfolioCategory;
            _customerPortfolioService = dependencies.CustomerPortfolioService;
            _discountAccountEntry = dependencies.DiscountAccountEntry;
            _htppHelper = dependencies.HttpHelper;
            _logger = dependencies.Logger;
            _customerTradeService = dependencies.CustomerTradeService;
            _dbContext = dependencies.DbContext;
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

            // SEC-288: make the whole approval atomic. The booking (position), any split-sale
            // transactions, the request status and sub-account moves are otherwise committed piecemeal
            // (GenericRepository calls SaveChanges per operation), so a valid error part-way through left
            // phantom data at the Portfolio / Sub-Portfolio / Instrument / Trade levels with no matching
            // GL. Wrapping the approval in a single transaction rolls every write back together on any
            // exception. NOTE: the GL post is an external call and cannot be rolled back — but for a valid
            // error the GL is never posted, so the rollback correctly leaves nothing recorded; and on the
            // rare path where the GL posts and a later DB write fails, we roll back the local records only.
            // Only a relational provider supports transactions; unit tests run against a non-relational
            // (in-memory) provider with mocked repositories, so the transaction is skipped there.
            await using var tx = _dbContext.Database.IsRelational()
                ? await _dbContext.Database.BeginTransactionAsync()
                : null;
            try
            {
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

                if (tx is not null) await tx.CommitAsync();
            }
            catch
            {
                if (tx is not null) await tx.RollbackAsync();
                throw;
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

            await _activitylogService.AddLog(new() { Description = $"Security booking withdrawn to draft by {user.FullName}", SecurityBookingId = record.SecurityBookingId, SecurityBookingRequestId = record.Id, MakerName = record.Created_By, MakerId = record.Created_By_Id });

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

            await _activitylogService.AddLog(new() { Description = rejectmsg, SecurityBookingId = rejectrecord?.SecurityBookingId, SecurityBookingRequestId = rejectrecord.Id, MakerName = rejectrecord.Created_By, MakerId = rejectrecord.Created_By_Id });

            return new AppResponse<bool>(true, $"Security booking {rejectrecord.RequestType.ToString()} rejected", null);
        }

        private async Task ApproveCreation(SecurityBookingRequest request, AppUser user, string token)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var model = JsonSerializer.Deserialize<NewBookingModel>(request.MetaInfo, options);

            if (model.IsCasaInterestBearingCustomerTrade())
            {
                await _customerTradeService.ApproveFromBookingRequestAsync(request, user, token);
                request.RequestStatus = RequestStatus.Approved;
                request.ApprovedOn = DateTime.UtcNow;
                await _repo.UpdateAsync(request);
                return;
            }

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

            var existingSecurity = await _securityBookingRepository.GetBy(c => c.SecurityCode == product.SecurityCode && c.Portfolio_Type_Category == model.Portfolio_Type_Category && c.SubPortfolioId == model.SubPortfolioId);
            //if (existingSecurity is null || securityBooking.SettlementStatus == SettlementStatus.UnSettled)

            // Consolidate future (unsettled) INTEREST-BEARING buys into the existing position rather
            // than fragmenting the holding into a separate booking per lot. The pending quantity is
            // tracked in SecurityBooking.UnsettledFaceValue and moved into the live position by the
            // settlement engine when it settles. Discount instruments keep their prior behaviour.
            if (existingSecurity is null
                || (securityBooking.SettlementStatus == SettlementStatus.UnSettled
                    && product.ProductType != ProductType.InterestBearing))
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

            var fmdqAccount = string.Empty;
            var secAndFmdqAccount = string.Empty;
            var commissionAccount = string.Empty;
            var custodyFeeAccount = string.Empty;

            if (product.FmdqCharge != null && product.FmdqCharge != Guid.Empty && (model.FMDQCharge > 0 || model.ApplyFmdqCharge.ToUpper() == "Y"))
            {
                var fmdqChargeAcct = await FetchChargesAndCommissionInfo(product.FmdqCharge.Value, token);
                fmdqAccount = fmdqChargeAcct.LedgerCode;
            }

            if (product.SecAndFmdqCharge != Guid.Empty && (model.SecAndFMDQCharge > 0 || model.ApplySecAndFmdqCharge.ToUpper() == "Y"))
            {
                var secAndFmdqChargeAcct = await FetchChargesAndCommissionInfo(product.SecAndFmdqCharge, token);
                secAndFmdqAccount = secAndFmdqChargeAcct.LedgerCode;
            }

            if (product.Commsission != Guid.Empty && (model.Commission > 0 || model.ApplyCommission.ToUpper() == "Y"))
            {
                var commissionChargeAccount = await FetchChargesAndCommissionInfo(product.Commsission, token);
                commissionAccount = commissionChargeAccount.LedgerCode;
            }

            if (product.CustodyCharge != null && product.CustodyCharge != Guid.Empty && (model.TakeCustodyCharge || model.CustodyFee > 0))
            {
                var custodyChargeLedger = await FetchChargesAndCommissionInfo(product.Commsission, token);
                custodyFeeAccount = custodyChargeLedger.LedgerCode;
            }

            if (securityBooking.ProductType == ProductType.InterestBearing)
                await BookInterestBearingInstrumentForSoloTrade(request, user, token, model, securityBooking, product, description, existed, existingSecurity, fmdqAccount, commissionAccount, custodyFeeAccount, secAndFmdqAccount);
            else
                await BookDiscountInstrumentForSoloTrade(request, user, token, model, securityBooking, product, description, existed, existingSecurity, fmdqAccount, commissionAccount, custodyFeeAccount, secAndFmdqAccount);

            // request.RequestStatus = RequestStatus.Approved;
            request.LastComment = $"Solo Trade approved by {user.FullName}";
            await _repo.UpdateAsync(request);

            await _activitylogService.AddLog(new() { Description = description, SecurityBookingId = securityBooking.Id, SecurityBookingRequestId = request.Id, MakerName = request.Created_By, MakerId = request.Created_By_Id });
        }

        private async Task<string> BookInterestBearingInstrumentForSoloTrade(SecurityBookingRequest request, AppUser user, string token, NewBookingModel model, SecurityBooking securityBooking, Product product, string description, bool existed, SecurityBooking existingSecurity, string fmdqAccount, string commissionAccount, string custodyChargeAccount, string secAndFmdqAccount)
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

            if (securityBooking.CustomerPortfolioId is null)
                throw new ValidationException("Customer portfolio not found");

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
                var custodyCharges = model.CustodyChargeObjects.Where(x => x.Charge > 0).ToList();
                decimal secAndFmdqCharge = model.SecAndFMDQCharge ?? 0;

                var journalDetails = await _accountingEntry.HandleSoloTradeAccounting(customerPortfolio.Data, customerAccountNumber, ledgerAccountNumber, commissionAccount, fmdqAccount, st.Consideration, st.Commission, st.FMDQCharge ?? 0, tradeDirection, st.SecurityName, true, journalTransactionCode, user, custodyCharges, custodyChargeAccount, secAndFmdqAccount, secAndFmdqCharge, st.Currency);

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

        private async Task<string> BookDiscountInstrumentForSoloTrade(SecurityBookingRequest request, AppUser user, string token, NewBookingModel model, SecurityBooking securityBooking, Product product, string description, bool existed, SecurityBooking existingSecurity, string fmdqAccount, string commissionAccount, string custodyChargeAccount, string secAndFmdqAccount)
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

            if (securityBooking.CustomerPortfolioId is null)
                throw new ValidationException("Customer portfolio not found");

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
                var custodyCharges = model.CustodyChargeObjects.Where(x => x.Charge > 0).ToList();
                decimal secAndFmdqCharge = model.SecAndFMDQCharge ?? 0;

                var journalDetails = await _accountingEntry.HandleSoloTradeAccounting(customerPortfolio.Data, customerAccountNumber, ledgerAccountNumber, commissionAccount, fmdqAccount, st.Consideration, st.Commission, st.FMDQCharge ?? 0, tradeDirection, st.SecurityName, false, journalTransactionCode, user, custodyCharges, custodyChargeAccount, secAndFmdqAccount, secAndFmdqCharge, st.Currency);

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

            var fmdqAccount = string.Empty;
            var secAndFmdqAccount = string.Empty;
            var commissionAccount = string.Empty;   

            if (product.FmdqCharge != null && product.FmdqCharge != Guid.Empty)
            {
                var fmdqChargeAcct = await FetchChargesAndCommissionInfo(product.FmdqCharge.Value, token);
                fmdqAccount = fmdqChargeAcct.LedgerCode;
            }

            if (product.SecAndFmdqCharge != null && product.SecAndFmdqCharge != Guid.Empty)
            {
                var secAndFmdqChargeAcct = await FetchChargesAndCommissionInfo(product.SecAndFmdqCharge, token);
                secAndFmdqAccount = secAndFmdqChargeAcct.LedgerCode;
            }

            if (product.Commsission != null && product.Commsission != Guid.Empty)
            {
                var commissionChargeAccount = await FetchChargesAndCommissionInfo(product.Commsission, token);
                commissionAccount = commissionChargeAccount.LedgerCode;
            }

            if (securityBooking.ProductType == ProductType.InterestBearing)
                await BookInterestBearingInstrumentForTPSettlementTrade(request, user, token, model, securityBooking, product, description, existed, existingSecurity, fmdqAccount, commissionAccount, secAndFmdqAccount);

            else
                await BookDiscountInstrumentForTPSettlementTrade(request, user, token, model, securityBooking, product, description, existed, existingSecurity, fmdqAccount, commissionAccount, secAndFmdqAccount);

            await _repo.UpdateAsync(request);

            await _activitylogService.AddLog(new() { Description = "Third Party Settlement approved successfully", SecurityBookingRequestId = request.Id, MakerName = request.Created_By, MakerId = request.Created_By_Id });

        }

        private async Task<string> BookInterestBearingInstrumentForTPSettlementTrade(SecurityBookingRequest request, AppUser user, string token, NewBookingModel model, SecurityBooking securityBooking, Product product, string description, bool existed, SecurityBooking existingSecurity, string fmdqAccount, string commissionAccount, string secAndFmdqAccount)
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
            st.FMDQCharge = model.FMDQCharge ?? 0;
            st.Commission = model.Commission ?? 0;

            if (product.CouponRate.HasValue)
                st.CouponRate = product.CouponRate.Value;

            st.CustomerPortfolioId = securityBooking.CustomerPortfolioId.ToString();
            st.OwnerId = securityBooking.CounterPartyId;
            st.CustomerTransactionType = BookingTransactionType.Settlement;

            if (!existed)
            {
                st.FaceValue = (model.FaceValue.Value);
                st.Consideration = (model.Consideration ?? 0);
                st.Commission = (model.Commission.Value);

                securityBooking.FaceValue = model.FaceValue.Value;
                securityBooking.Position = model.FaceValue.Value;
                securityBooking.Consideration = model.Consideration ?? 0;
                securityBooking.Commission = model.Commission.Value;
                securityBooking.Price = model.Price ?? 0;
                securityBooking.DirtyPrice = model.DirtyPrice ?? 0;
                securityBooking.AccruedInterest = model.AccruedInterest ?? 0;
               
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

            if (securityBooking.CustomerPortfolioId is null)
                throw new ValidationException("Customer portfolio not found");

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
                TPSTradeJournalDetails journalDetails = await _accountingEntry.HandleTPSettlementTradeAccounting(customerPortfolio.Data, customerAccountNumber, ledgerAccountNumber, commissionAccount, fmdqAccount, st.Consideration, st.Commission, st.FMDQCharge ?? 0m, model.SecAndFMDQCharge ?? 0m, secAndFmdqAccount, st.BuyConsideration, st.SellConsideration, st.SecurityName, true, journalTransactionCode, user, st.Currency);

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

        private async Task<string> BookDiscountInstrumentForTPSettlementTrade(SecurityBookingRequest request, AppUser user, string token, NewBookingModel model, SecurityBooking securityBooking, Product product, string description, bool existed, SecurityBooking existingSecurity, string fmdqAccount, string commissionAccount, string secAndFmdqAccount)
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
            st.FMDQCharge = model.FMDQCharge ?? 0;
            st.Commission = model.Commission ?? 0;


            if (!existed)
            {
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

            if (securityBooking.CustomerPortfolioId is null)
                throw new ValidationException("Customer portfolio not found");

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
                TPSTradeJournalDetails journalDetails = await _accountingEntry.HandleTPSettlementTradeAccounting(customerPortfolio.Data, customerAccountNumber, ledgerAccountNumber, commissionAccount, fmdqAccount, st.Consideration, st.Commission, st.FMDQCharge ?? 0m, model.SecAndFMDQCharge ?? 0m, secAndFmdqAccount, st.BuyConsideration, st.SellConsideration, st.SecurityName, false, journalTransactionCode, user, st.Currency);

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
            }, isSystem: true).Data;

            model.AccruedInterest = calc.AccruedInterest;
            model.DirtyPrice = calc.DirtyPrice;
            model.Yield = calc.YieldRate;
            model.Consideration = calc.TotalConsideration;//.BondConsideration;

            SecurityTransaction securityTransaction = new();

            securityTransaction.IsCompleted = false;
            securityTransaction.IsJournalPosted = false;

            securityTransaction.AccruedInterest = calc.AccruedInterest;
            securityTransaction.BookingType = model.BookingType.Value;
            securityTransaction.BookingTransactionType = model.BookingTransactionType;
            securityTransaction.CustomerTransactionType = model.BookingTransactionType;
            securityTransaction.Consideration = calc.TotalConsideration;
            securityTransaction.ValueDate = model.ValueDate.Value;
            securityTransaction.TradeDate = model.TradeDate.Value;
            securityTransaction.CustodyFee = model.CustodyFee;
            securityTransaction.DirtyPrice = calc.DirtyPrice;
            securityTransaction.FMDQCharge = model.FMDQCharge;
            securityTransaction.WithHoldingTax = model.WithHoldingTax;
            securityTransaction.Yield = calc.YieldRate;
            securityTransaction.Price = model.Price.Value;
            securityTransaction.FaceValue = model.FaceValue.Value;
            securityTransaction.SecurityCode = product.SecurityCode;
            securityTransaction.SecurityName = product.SecurityName;
            securityTransaction.Discount_Premium = model.DiscountValue.Value;
            securityTransaction.Currency = product.Currency;
            (securityTransaction.BuyDiscountRate, securityTransaction.SellDiscountRate) = model.BookingTransactionType == BookingTransactionType.Buy
                                            ? (model.DiscountRate, securityTransaction.SellDiscountRate)
                                            : (securityTransaction.BuyDiscountRate, model.DiscountRate);
            securityTransaction.SettlementStatus = model.ValueDate > DateOnly.FromDateTime(DateTime.Now.Date)
                           ? SettlementStatus.UnSettled
                           : SettlementStatus.Settled;
            securityTransaction.IsFutureTransaction = model.ValueDate > DateOnly.FromDateTime(DateTime.Now.Date) ? true : false;


            if (product.CouponRate.HasValue)
                securityTransaction.CouponRate = product.CouponRate.Value;

            if (model.BookingType == BookingType.Customer)
            {
                securityTransaction.CustomerPortfolioId = securityBooking.CustomerPortfolioId.ToString();
                securityTransaction.OwnerId = securityBooking.CustomerPortfolioId?.ToString();
                securityTransaction.SubAccountId = model.SubAccountId?.ToString();
                if (securityTransaction.BookingTransactionType == BookingTransactionType.Sell)
                    securityTransaction.CustomerTransactionType = BookingTransactionType.Sell;
                else
                    securityTransaction.CustomerTransactionType = BookingTransactionType.Buy;

                await SubAccountChecks(model.SubAccountId.Value, securityTransaction.Consideration, securityTransaction.BookingType, securityTransaction.BookingTransactionType);
            }
            else
            {
                securityTransaction.OwnerId = securityBooking.CounterPartyId;
            }

            if (!existed || securityTransaction.IsFutureTransaction)
            {
                if (model.DirtyPrice is null)
                    throw new ValidationException("Dirty price is null");
                if (model.AccruedInterest is null)
                    throw new ValidationException("Accrued interest is null");
                if (model.Price is null)
                    throw new ValidationException("Price is null");

                //if (!securityTransaction.IsFutureTransaction)
                //{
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

                            securityTransaction.FaceValue = (-model.FaceValue.Value);
                            securityTransaction.Consideration = (-model.Consideration.Value);
                        }
                    }
                    else
                    {
                        securityBooking.FaceValue -= model.FaceValue.Value;
                        securityBooking.Position -= model.FaceValue.Value;
                        securityBooking.Consideration -= model.Consideration.Value;
                    }
                //}

                    //securityBooking.Discount_Premium = calc.DiscountPremiumAmount;
                    securityBooking.Price = model.Price.Value;
                    securityBooking.DirtyPrice = model.DirtyPrice.Value;
                    securityBooking.AccruedInterest = model.AccruedInterest.Value;
                //st.Discount_Premium = calc.DiscountPremiumAmount;

                //if (securityTransaction.IsFutureTransaction)
                //    securityBooking.Id = new Guid();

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

            await SetJournalReference(request, securityBooking, product, securityTransaction);

            // Future-dated trades: skip GL journal posting at booking time.
            // The settlement processor picks these up on value date via the
            // !IsJournalPosted filter and posts the journal then — identical
            // to how it handles same-day settled trades.
            if (securityTransaction.IsFutureTransaction)
            {
                securityTransaction.IsCompleted = true;
                // IsJournalPosted intentionally left false — owned by settlement processor
            }

            else switch (model.BookingTransactionType)
            {
                case BookingTransactionType.Buy:

                    if (existingSecurity is null)
                    {
                        try
                        {
                            switch (model.Portfolio_Type_Category)
                            {
                                case Portfolio_Type_Category.FVPL:
                                    await _discountAccountEntry.LongBuy(securityBooking.Id, request.Id, user, securityTransaction, token, model);
                                    break;
                                case Portfolio_Type_Category.FVOCI:
                                    await _discountAccountEntry.Fvoci_LongBuy(securityBooking.Id, request.Id, user, securityTransaction, token, model);
                                    break;
                                case Portfolio_Type_Category.Amortized_Cost:
                                    await _discountAccountEntry.Amortised_Buy(securityBooking.Id, request.Id, user, securityTransaction, token, model);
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

                            throw new ValidationException($"Error in BookDiscountInstrument Buy : {ex.Message}");
                        }

                        break;
                    }

                    if (existingSecurity.FaceValue < 0)
                    {
                        try
                        {
                            var newFaceValues = 0m;

                            if (securityTransaction.BookingType == BookingType.CouterParty)
                                newFaceValues = securityTransaction.FaceValue + existingSecurity.FaceValue;
                            else
                                newFaceValues = existingSecurity.FaceValue - securityTransaction.FaceValue;

                            if (newFaceValues < 0)
                            {
                                if (securityTransaction.BookingType == BookingType.CouterParty)
                                    await _accountingEntry.ShortBuy_TB(securityBooking.Id, request.Id, user, securityTransaction.ValueDate, securityTransaction.Price, securityTransaction.FaceValue, 0, securityTransaction, token);
                                else
                                    await _accountingEntry.ShortSale_TB(securityBooking.Id, model, user, securityTransaction, token);

                                if (!securityTransaction.IsFutureTransaction)
                                    securityBooking.porfolioUpdateForBuy(securityTransaction);

                                break;
                            }
                            if (newFaceValues >= 0)
                            {
                                await _accountingEntry.OverBuyingTopUp_TB(securityBooking.Id, model, user, securityTransaction, token);

                                securityBooking.porfolioUpdateForBuy(securityTransaction);

                                break;
                            }
                            securityTransaction.IsCompleted = true;
                            securityTransaction.IsJournalPosted = true;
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
                            if (securityTransaction.BookingType == BookingType.CouterParty)
                            {
                                await _accountingEntry.TopUp_TB(securityBooking.Id, model, user, securityTransaction, token);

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
                                await _accountingEntry.LongplusSell_TB(securityBooking.Id, request.Id, user, securityTransaction, token, model);
                            }
                            if (!securityTransaction.IsFutureTransaction)
                                securityBooking.porfolioUpdateForBuy(securityTransaction);

                            securityTransaction.IsCompleted = true;
                            securityTransaction.IsJournalPosted = true;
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
                            await _accountingEntry.ShortSale_TB(securityBooking.Id, model, user, securityTransaction, token);

                            securityBooking.DirtyPrice = (securityBooking.Consideration / securityBooking.FaceValue) * 100;
                            securityTransaction.IsCompleted = true;
                            securityTransaction.IsJournalPosted = true;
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
                    var newFaceValue = securityTransaction.FaceValue - existingSecurity.FaceValue;

                    if (newFaceValue < 0)
                    {
                        // 🔹 Oversell (selling more than held)
                        try
                        {
                            await _accountingEntry.OverSell_TB(securityBooking.Id, model, user, securityTransaction, token);

                            //switch (model.Portfolio_Type_Category)
                            //{
                            //    case Portfolio_Type_Category.FVPL:
                            //        await _accountingEntry.OverSell_TB(securityBooking.Id, model, user, st, token);
                            //        break;
                            //    case Portfolio_Type_Category.FVOCI:
                            //        await _accountingEntry.Fvoci_OverSell_TB(securityBooking.Id, request.Id, st, user, token);
                            //        break;
                            //}

                            if (!securityTransaction.IsFutureTransaction)
                                securityBooking.porfolioUpdateForSell(securityTransaction);

                            securityTransaction.IsCompleted = true;
                            securityTransaction.IsJournalPosted = true;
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
                            await _accountingEntry.LongplusSell_TB(securityBooking.Id, request.Id, user, securityTransaction, token, model);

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

                            if (!securityTransaction.IsFutureTransaction)
                                securityBooking.porfolioUpdateForSell(securityTransaction);

                            securityTransaction.IsCompleted = true;
                            securityTransaction.IsJournalPosted = true;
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

                            if (securityTransaction.BookingType == BookingType.CouterParty)
                            {
                                await _accountingEntry.LongplusSell_TB(securityBooking.Id, request.Id, user, securityTransaction, token, model);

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
                                securityTransaction.OwnerId = securityBooking.CustomerPortfolioId?.ToString();
                                securityTransaction.SubAccountId = model.SubAccountId?.ToString();

                                await SubAccountChecks(model.SubAccountId.Value, securityTransaction.Consideration, securityTransaction.BookingType, securityTransaction.BookingTransactionType);

                                await _accountingEntry.AdditionalPurchase_TB(securityBooking.Id, request.Id, user, securityTransaction, token);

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

                            securityBooking.Discount_Premium = securityTransaction.Discount_Premium;

                            // This branch is only reached when securityTransaction.FaceValue exceeds
                            // existingSecurity.FaceValue (see the newFaceValue check above) — every sell
                            // reaching here closes the remaining long and crosses into (or extends) a
                            // short. porfolioUpdateForSell must never be handed a transaction larger than
                            // the position it is closing — it would zero Consideration/WeightedAverage/
                            // BookValue as if the position were merely closed instead of a new short being
                            // opened (see PortFolioBalancing.porfolioUpdateForSell). Split it the same way
                            // ProcessSellTransaction's SCENARIO 3 splits an interest-bearing long-into-short
                            // sell: close the remaining long to exactly zero, then open/extend the short
                            // through the dedicated short-handling methods so the short's own sale price
                            // and proceeds are recorded instead of wiped to 0. GL posting above is
                            // intentionally left as-is (unsplit) — only the position-state update is fixed
                            // here; splitting the GL entries too is a separate, larger change.
                            if (!securityTransaction.IsFutureTransaction)
                            {
                                // Capture the pre-sell face value BEFORE mutating the position: securityBooking
                                // and existingSecurity are the same object (see the existed=true assignment
                                // above), so the porfolioUpdateForSell call below overwrites
                                // existingSecurity.FaceValue too — reading it afterwards for excessFaceValue
                                // would silently use the already-zeroed value instead of the original holding.
                                var preSellFaceValue = existingSecurity.FaceValue;
                                if (preSellFaceValue > 0)
                                {
                                    securityBooking.porfolioUpdateForSell(new SecurityTransaction { FaceValue = preSellFaceValue });

                                    var excessFaceValue = securityTransaction.FaceValue - preSellFaceValue;
                                    securityBooking.porfolioUpdateForShortSale(new SecurityTransaction
                                    {
                                        FaceValue = excessFaceValue,
                                        Price = securityTransaction.Price,
                                        Consideration = securityTransaction.Consideration * (excessFaceValue / securityTransaction.FaceValue)
                                    });
                                }
                                else
                                {
                                    // Already flat or short — no long left to close; the whole sell extends the short.
                                    securityBooking.porfolioUpdateForExtendShort(securityTransaction);
                                }
                            }

                            securityTransaction.IsCompleted = true;
                            securityTransaction.IsJournalPosted = true;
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

            securityTransaction.SecurityBookingId = securityBooking.Id;
            securityTransaction.SecurityBookingRequestId = request.Id;
            securityTransaction.SetSettlementNarration();
            securityBooking.TransactionId = securityTransaction.TransactionId ?? "";

            await _repoTransaction.AddAsync(securityTransaction);
            await _securityBookingRepository.UpdateAsync(securityBooking);

            if (model.BookingType != BookingType.CouterParty && !securityTransaction.IsFutureTransaction)
                await UpdateSubAccount(model.SubAccountId.Value, securityTransaction.FaceValue, model.BookingType.Value, model.BookingTransactionType);

            if (product.ProductType == ProductType.InterestBearing && !existed && !securityTransaction.IsFutureTransaction)
                await CreateCouponSchedule(securityBooking, product, model.Portfolio_Type_Category.Value);


            if (model.BookingType == BookingType.Customer && !securityTransaction.IsFutureTransaction)
                await UpdateCustomerSecurityPosition(securityTransaction);

            await _activitylogService.AddLog(new() { Description = description, SecurityBookingId = securityBooking.Id, SecurityBookingRequestId = request.Id, MakerName = request.Created_By, MakerId = request.Created_By_Id });
            return description;
        }

        // Helper method to initialize security transaction
        private SecurityTransaction InitializeSecurityTransaction(NewBookingModel model, Product product, AppUser user, CalcInvestmentBondResponse calc, SecurityBooking securityBooking)
        {
            var today = DateOnly.FromDateTime(DateTime.Now.Date);
            var isFutureTransaction = model.ValueDate > today;

            var securityTransaction = new SecurityTransaction
            {
                IsCompleted = false,
                IsJournalPosted = false,
                AccruedInterest = calc.AccruedInterest,
                BookingType = model.BookingType.Value,
                BookingTransactionType = model.BookingTransactionType,
                CustomerTransactionType = model.BookingTransactionType,
                Consideration = calc.BondConsideration,
                ValueDate = model.ValueDate.Value,
                TradeDate = model.TradeDate.Value,
                CustodyFee = model.CustodyFee,
                DirtyPrice = calc.DirtyPrice,
                FMDQCharge = model.FMDQCharge,
                WithHoldingTax = model.WithHoldingTax,
                Yield = calc.YieldRate,
                Price = model.Price.Value,
                FaceValue = model.FaceValue.Value,
                SecurityCode = product.SecurityCode,
                SecurityName = product.SecurityName,
                Currency = product.Currency,
                Created_By = user.FullName,
                Created_By_Id = user.UserId,
                Created_By_Branch = user.BranchCode,
                Approved_By = user.FullName,
                Approved_By_Id = user.UserId,
                Approved_By_Branch_Id = user.BranchCode,
                ApprovedOn = DateTime.UtcNow,
                SettlementStatus = isFutureTransaction ? SettlementStatus.UnSettled : SettlementStatus.Settled,
                IsFutureTransaction = isFutureTransaction,
                CouponRate = (decimal)product.CouponRate
            };

            if (model.BookingType == BookingType.Customer)
            {
                securityTransaction.CustomerPortfolioId = model.CustomerPortfolioId.ToString();
                securityTransaction.OwnerId = securityBooking.CustomerPortfolioId?.ToString();
                securityTransaction.SubAccountId = model.SubAccountId?.ToString();
                securityTransaction.CustomerTransactionType = securityTransaction.BookingTransactionType == BookingTransactionType.Sell 
                    ? BookingTransactionType.Sell 
                    : BookingTransactionType.Buy;
            }
            else
            {
                securityTransaction.OwnerId = securityBooking.CounterPartyId;
            }

            return securityTransaction;
        }

        // Helper method to update booking values for new or future transactions
        //private void UpdateBookingForNewTransaction(NewBookingModel model, SecurityBooking securityBooking, SecurityTransaction securityTransaction, CalcInvestmentBondResponse calc)
        private void UpdateBookingForNewTransaction(NewBookingModel model, SecurityBooking securityBooking, SecurityTransaction securityTransaction, CalcInvestmentBondResponse calc, bool existed = false)
        {
            var faceValue = model.FaceValue.Value;
            var consideration = model.Consideration.Value;
            var cleanValue = faceValue * (model.Price.Value / 100m);

            // Always set transaction values (these are trade details, not portfolio state)
            securityTransaction.FaceValue = faceValue;
            securityTransaction.Consideration = consideration;
            securityTransaction.Discount_Premium = calc.DiscountPremiumAmount;

            if (model.Price == 100)
            {
                securityTransaction.BookValue = faceValue;
            }
            else if (model.Price < 100)
            {
                securityTransaction.BookValue = cleanValue;
                securityTransaction.Discount = faceValue - cleanValue;
            }
            else if (model.Price > 100)
            {
                securityTransaction.BookValue = cleanValue;
                securityTransaction.Premium = cleanValue - faceValue;
            }

            //// For future/unsettled transactions, DON'T update portfolio balances
            //if (securityTransaction.IsFutureTransaction)
            //{
            //    // Set booking to zero/pending state
            //    securityBooking.FaceValue = faceValue;
            //    securityBooking.Position = faceValue;
            //    securityBooking.Consideration = consideration;
            //    securityBooking.BookValue = securityTransaction.BookValue;
            //    securityBooking.WeightedAverage = 0;
            //    securityBooking.Premium = securityTransaction.Premium;
            //    securityBooking.Discount = securityTransaction.Discount;
            //    securityBooking.Discount_Premium = calc.DiscountPremiumAmount;

            //    // Store trade details for reference (but not as portfolio state)
            //    securityBooking.Price = model.Price.Value;
            //    securityBooking.DirtyPrice = model.DirtyPrice.Value;
            //    securityBooking.AccruedInterest = model.AccruedInterest.Value;
            //    securityBooking.SettlementStatus = SettlementStatus.UnSettled;

            //    return;  // Exit early - no portfolio update
            //}

            // Future/unsettled buy: record the PENDING quantity only. The live settled position
            // (FaceValue / BookValue / WeightedAverage) is advanced by the settlement engine when
            // the trade settles on its value date (SettlementProcessor.ApplyBuyToHolding), which
            // also moves the quantity out of UnsettledFaceValue. This is correct for both a brand-new
            // pending-only booking (settled FaceValue starts at 0) and a future lot added to an
            // existing settled position (the settled figures are left untouched here).
            if (securityTransaction.IsFutureTransaction)
            {
                // A brand-new booking whose first lot is a future buy has NOTHING settled yet, but
                // MapToBooking pre-set FaceValue/Position/Consideration to this lot's values. Reset the
                // SETTLED figures to 0 so FaceValue holds only the settled quantity and UnsettledFaceValue
                // holds only the pending quantity (no overlap, no settlement double-count). Settlement
                // advances the settled figures when the lot settles. For an EXISTING position, leave its
                // settled figures untouched — the new lot is added to UnsettledFaceValue only.
                if (!existed)
                {
                    securityBooking.FaceValue = 0m;
                    securityBooking.Position = 0m;
                    securityBooking.Consideration = 0m;
                    securityBooking.BookValue = 0m;
                    securityBooking.Premium = 0m;
                    securityBooking.Discount = 0m;
                    securityBooking.Discount_Premium = 0m;
                    securityBooking.WeightedAverage = 0m;
                }

                securityBooking.UnsettledFaceValue += faceValue;

                // Pending book value — mirrors UnsettledFaceValue so book/market value can be split the
                // same way (settlement moves this into the settled BookValue when the lot settles).
                securityBooking.UnsettledBookValue += securityTransaction.BookValue;

                // Store trade-detail refs so a brand-new pending-only position has something to show.
                securityBooking.Price = model.Price.Value;
                securityBooking.DirtyPrice = model.DirtyPrice.Value;
                securityBooking.AccruedInterest = model.AccruedInterest.Value;

                // Only mark the booking Unsettled when nothing has settled yet — never downgrade an
                // existing settled position that is merely taking on a pending lot.
                if (securityBooking.FaceValue == 0m)
                    securityBooking.SettlementStatus = SettlementStatus.UnSettled;

                return;  // Exit early - settled portfolio state is advanced at settlement
            }

            // For settled transactions, update portfolio balances
            if (model.BookingType == BookingType.CouterParty)
            {
                var multiplier = model.BookingTransactionType == BookingTransactionType.Buy ? 1 : -1;

                securityBooking.FaceValue = faceValue * multiplier;
                securityBooking.Position = faceValue * multiplier;
                securityBooking.Consideration = consideration * multiplier;

                if (model.Price == 100)
                {
                    securityBooking.BookValue = faceValue * multiplier;
                }
                else if (model.Price < 100)
                {
                    securityBooking.BookValue = cleanValue * multiplier;
                    securityBooking.Discount = faceValue - cleanValue;
                }
                else if (model.Price > 100)
                {
                    securityBooking.BookValue = cleanValue * multiplier;
                    securityBooking.Premium = cleanValue - faceValue;
                }
            }
            else
            {
                // Customer transaction - bank is on opposite side
                securityBooking.FaceValue -= faceValue;
                securityBooking.Position -= faceValue;
                securityBooking.Consideration -= consideration;
            }

            // Seed the holding's Discount_Premium in the BOOK convention: Premium − Discount =
            // BookValue − FaceValue (POSITIVE for a premium, NEGATIVE for a discount), which keeps the
            // invariant BookValue = FaceValue + Discount_Premium (see SecurityBookngService.Queries.cs:349,
            // PortFolioBalancing.cs, SettlementProcessor.cs, and InterestEngineService.cs which all write it
            // this way). calc.DiscountPremiumAmount is the OPPOSITE, GL-posting sign
            // (FaceValue − cleanValue, i.e. NEGATIVE for a premium) used only for DR/CR decisions — storing
            // it here flipped the day-0 "Premium/Discount Remaining" dashboard figure and the realized-P&L
            // cost basis (|FaceValue| + Discount_Premium) for a premium bond bought/settled and sold before
            // its first Interest Engine EOD. Using BookValue − FaceValue (not Premium − Discount) is also
            // correct for a short/sell position, where the invariant requires the negated sign.
            // The customer branch is left on the legacy value (CASA interest-bearing trades are diverted to
            // CustomerTradeService, so it is not the live proprietary path corrected here).
            securityBooking.Discount_Premium = model.BookingType == BookingType.CouterParty
                ? securityBooking.BookValue - securityBooking.FaceValue
                : calc.DiscountPremiumAmount;
            securityBooking.Price = model.Price.Value;
            securityBooking.DirtyPrice = model.DirtyPrice.Value;
            securityBooking.AccruedInterest = model.AccruedInterest.Value;
            securityBooking.WeightedAverage = model.Price.Value;
            securityBooking.SettlementStatus = SettlementStatus.Settled;
        }
       

        // Helper method to handle portfolio type accounting for buy operations
        private async Task ExecutePortfolioBuyAccounting(Portfolio_Type_Category portfolioType, Guid securityBookingId, Guid requestId, AppUser user, SecurityTransaction securityTransaction, string token, CalcInvestmentBondResponse calc)
        {
            switch (portfolioType)
            {
                case Portfolio_Type_Category.FVPL:
                    await _accountingEntry.LongBuy(securityBookingId, requestId, user, securityTransaction, token, calc);
                    break;
                case Portfolio_Type_Category.FVOCI:
                    await _accountingEntry.Fvoci_LongBuy(securityBookingId, requestId, user, securityTransaction, token, calc);
                    break;
                case Portfolio_Type_Category.Amortized_Cost:
                    await _accountingEntry.Amortised_Buy(securityBookingId, requestId, user, securityTransaction, token, calc);
                    break;
            }
        }

        // Helper method to handle portfolio type accounting for sell operations
        private async Task ExecutePortfolioSellAccounting(Portfolio_Type_Category portfolioType, Guid securityBookingId, Guid requestId, AppUser user, SecurityTransaction securityTransaction, string token, CalcInvestmentBondResponse calc)
        {
            switch (portfolioType)
            {
                case Portfolio_Type_Category.FVPL:
                    await _accountingEntry.ShortSale(securityBookingId, requestId, securityTransaction, user, token, calc);
                    break;
                case Portfolio_Type_Category.FVOCI:
                    await _accountingEntry.Fvoci_ShortSale(securityBookingId, requestId, securityTransaction, user, token, calc);
                    break;
                case Portfolio_Type_Category.Amortized_Cost:
                    throw new ValidationException("Short selling is not allowed for HTM (Amortised Cost) portfolios.");
            }
        }

        // Orphaned-trade guard. Every trade booked through this service creates a SecurityBooking, so its
        // SecurityBookingId must be non-empty — a trade persisted with Guid.Empty can never be joined to a
        // position and vanishes from every holdings screen. The historical cause (securityBooking.Id =
        // new Guid() for future trades) is fixed; this detects any regression loudly without breaking a
        // booking. (CASA customer trades legitimately have no SecurityBooking — they use
        // CustomerSecuritiesHolding via CustomerTradeService, a different path, and never reach here.)
        private async Task PersistSecurityTransactionGuarded(SecurityTransaction txn)
        {
            if (txn.SecurityBookingId == Guid.Empty)
                _logger.LogError(
                    "Orphaned-trade guard: SecurityTransaction {TxnId} ({Code}) is being saved with an EMPTY " +
                    "SecurityBookingId — it will not link to any position/holding. BookingType={BookingType}, " +
                    "TxnType={TxnType}, Future={Future}, RequestId={RequestId}.",
                    txn.Id, txn.SecurityCode, txn.BookingType, txn.BookingTransactionType,
                    txn.IsFutureTransaction, txn.SecurityBookingRequestId);

            await _repoTransaction.AddAsync(txn);
        }

        // Helper method to handle error cleanup
        private async Task HandleErrorCleanup(bool existed, SecurityBooking securityBooking, string context, Exception ex)
        {
            if (!existed)
                await _securityBookingRepository.DeleteAsync(securityBooking);
            throw new ValidationException($"Error in BookInterestBearingInstrument {context}: {ex.Message}");
        }

        // Helper method to process buy transaction scenarios
        private async Task ProcessBuyTransaction(SecurityBookingRequest request, SecurityBooking securityBooking, SecurityTransaction securityTransaction, NewBookingModel model, AppUser user, string token, CalcInvestmentBondResponse calc, bool existed, SecurityBooking existingSecurity)
        {
            // Future-dated trades: do NOT post GL journals at booking time.
            // The settlement processor picks up these trades on their value date
            // (via the !IsJournalPosted filter) and posts the journal then —
            // exactly as it does for same-day settled trades.
            if (securityTransaction.IsFutureTransaction)
            {
                securityTransaction.IsCompleted = true;
                // IsJournalPosted intentionally left false — owned by settlement processor
                return;
            }

            // New counter-party buy
            if (existingSecurity is null && model.BookingType == BookingType.CouterParty)
            {
                try
                {
                    await ExecutePortfolioBuyAccounting(model.Portfolio_Type_Category.Value, securityBooking.Id, request.Id, user, securityTransaction, token, calc);
                    securityTransaction.IsCompleted = true;
                    securityTransaction.IsJournalPosted = true;
                }
                catch (Exception ex)
                {
                    await HandleErrorCleanup(existed, securityBooking, "Buy (new counter-party)", ex);
                }
                return;
            }

            // Customer buy (bank short sale)
            if (existingSecurity is null && model.BookingType == BookingType.Customer)
            {
                try
                {
                    await ExecutePortfolioSellAccounting(model.Portfolio_Type_Category.Value, securityBooking.Id, request.Id, user, securityTransaction, token, calc);
                    securityTransaction.IsCompleted = true;
                    securityTransaction.IsJournalPosted = true;
                    // No existing position at all — this is a brand-new short, not a long being closed.
                    // porfolioUpdateForSell would zero Consideration/WeightedAverage as if the position
                    // were merely closed instead of recording the short's own sale price and proceeds.
                    // (Currently unreachable for InterestBearing products — NewBookingModel.
                    // IsCasaInterestBearingCustomerTrade routes Customer+InterestBearing Buy/Sell to
                    // CustomerTradeService before BookInterestBearingInstrument is ever called — but
                    // tightened for defense-in-depth in case that routing ever changes.)
                    if (!securityTransaction.IsFutureTransaction)
                        securityBooking.porfolioUpdateForShortSale(securityTransaction);
                }
                catch (Exception ex)
                {
                    await HandleErrorCleanup(existed, securityBooking, "Buy (customer short sale)", ex);
                }
                return;
            }

            // Existing short position
            if (existingSecurity is not null && existingSecurity.FaceValue < 0)
            {
                try
                {
                    var newFaceValue = securityTransaction.BookingType == BookingType.CouterParty
                        ? existingSecurity.FaceValue + securityTransaction.FaceValue
                        : existingSecurity.FaceValue - securityTransaction.FaceValue;

                    if (newFaceValue < 0)
                    {
                        // Still short
                        await ProcessShortPositionAccounting(request, securityBooking, securityTransaction, model, user, token, calc);
                        if (!securityTransaction.IsFutureTransaction)
                        {
                            if (securityTransaction.BookingType == BookingType.CouterParty)
                                securityBooking.porfolioUpdateForBuy(securityTransaction);
                            else
                                // Already short (existingSecurity.FaceValue < 0, guarded above) and this
                                // sell extends it further — no long to close, so porfolioUpdateForSell
                                // would wrongly zero the short's WeightedAverage/Consideration instead of
                                // blending them. porfolioUpdateForExtendShort is the dedicated method for
                                // "already short + more sell = more short" (mirrors ProcessSellTransaction's
                                // SCENARIO 1b). Same CASA-routing caveat as the branch above.
                                securityBooking.porfolioUpdateForExtendShort(securityTransaction);
                        }
                    }
                    else
                    {
                        // Top-up from short
                        var (coverLeg, longLeg) = await ProcessTopUpFromShort(request, securityBooking, securityTransaction, model, user, token, calc, existingSecurity);
                        if (!securityTransaction.IsFutureTransaction)
                        {
                            if (coverLeg is not null)
                            {
                                // Mirrors SCENARIO 3's split position update (Long -> Short): apply the cover
                                // leg first so it closes the short to exactly zero (CalculateWeightedAveragePrice's
                                // zero-crossing reset clears Premium/Discount/BookValue there), then the excess
                                // leg establishes the new long's cost basis fresh — never blended with the
                                // covered short's own sale price. Per the Short+Buy spec's "Weighted Average
                                // Cost Behaviour" (Short -> Zero -> Long): the previous short sale price "must
                                // not form part of the new long weighted-average cost". Applying porfolioUpdateForBuy
                                // to the whole (un-split) transaction here previously blended the two.
                                securityBooking.porfolioUpdateForBuy(coverLeg);
                                if (longLeg is not null)
                                    securityBooking.porfolioUpdateForBuy(longLeg);
                            }
                            else if (securityTransaction.BookingType == BookingType.CouterParty)
                                securityBooking.porfolioUpdateForBuy(securityTransaction);
                            else
                                securityBooking.porfolioUpdateForSell(securityTransaction);
                        }
                    }
                    securityTransaction.IsCompleted = true;
                    securityTransaction.IsJournalPosted = true;
                }
                catch (Exception ex)
                {
                    await HandleErrorCleanup(existed, securityBooking, "Buy (short position)", ex);
                }
                return;
            }

            // Top-up or additional purchase
            try
            {
                if (securityTransaction.BookingType == BookingType.CouterParty)
                {
                    switch (model.Portfolio_Type_Category.Value)
                    {
                        case Portfolio_Type_Category.FVPL:
                            await _accountingEntry.FVPL_AdditionalBuy(securityBooking.Id, request.Id, user, DateOnly.FromDateTime(DateTime.Now.Date), securityTransaction, token, calc);
                            break;
                        case Portfolio_Type_Category.FVOCI:
                            await _accountingEntry.Fvoci_AdditionalBuy(securityBooking.Id, request.Id, user, securityTransaction, token, calc);
                            break;
                        case Portfolio_Type_Category.Amortized_Cost:
                            await _accountingEntry.Amortised_AdditionalBuy(securityBooking.Id, request.Id, user, securityTransaction, token, calc);
                            break;
                    }
                }
                else
                {
                    // Customer additional buy: bank side is a sell entry
                    switch (model.Portfolio_Type_Category.Value)
                    {
                        case Portfolio_Type_Category.FVPL:
                            await _accountingEntry.LongplusSell(securityBooking.Id, request.Id, user, securityTransaction, token, securityBooking);
                            break;
                        case Portfolio_Type_Category.FVOCI:
                            await _accountingEntry.Fvoci_LongplusSell(securityBooking.Id, request.Id, user, securityTransaction, token, securityBooking);
                            break;
                        case Portfolio_Type_Category.Amortized_Cost:
                            await _accountingEntry.Amortised_LongplusSell(securityBooking.Id, request.Id, user, securityTransaction, token, securityBooking);
                            break;
                    }
                }

                if (!securityTransaction.IsFutureTransaction)
                    securityBooking.porfolioUpdateForBuy(securityTransaction);

                securityTransaction.IsCompleted = true;
                securityTransaction.IsJournalPosted = true;
            }
            catch (Exception ex)
            {
                await HandleErrorCleanup(existed, securityBooking, "Buy (top-up)", ex);
            }
        }

        // Helper method to process short position accounting
        private async Task ProcessShortPositionAccounting(SecurityBookingRequest request, SecurityBooking securityBooking, SecurityTransaction securityTransaction, NewBookingModel model, AppUser user, string token, CalcInvestmentBondResponse calc)
        {
            switch (model.Portfolio_Type_Category.Value)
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
                case Portfolio_Type_Category.Amortized_Cost:
                    throw new ValidationException("Short positions are not allowed for HTM (Amortised Cost) portfolios.");
            }
        }

        // Helper method to process top-up from short position
        private async Task<(SecurityTransaction? CoverLeg, SecurityTransaction? LongLeg)> ProcessTopUpFromShort(SecurityBookingRequest request, SecurityBooking securityBooking, SecurityTransaction securityTransaction, NewBookingModel model, AppUser user, string token, CalcInvestmentBondResponse calc, SecurityBooking existingSecurity)
        {
            switch (model.Portfolio_Type_Category.Value)
            {
                case Portfolio_Type_Category.FVPL:
                    if (securityTransaction.BookingType == BookingType.CouterParty)
                    {
                        // SEC-284: a Buy that covers a short AND establishes a long must be split. The cover
                        // portion reverses the short (ShortBuy -> Dr Short Sale Face Value GL); only the
                        // excess is a normal long buy (LongBuy -> Dr Investment Securities Face Value GL). A
                        // single LongBuy for the whole quantity left the short liability stranded in the GL.
                        var coverFace = Math.Abs(existingSecurity?.FaceValue ?? 0m);                        // |outstanding short|
                        var longFace = securityTransaction.FaceValue - coverFace;                            // excess -> new long
                        var product = await _repoProduct.GetByIdAsync(securityBooking.ProductId);

                        SecurityTransaction? coverTxn = null;
                        SecurityTransaction? longTxn = null;

                        // Cover leg — reverse the outstanding short position via ShortBuy.
                        if (coverFace > 0)
                        {
                            coverTxn = CreateSplitTransaction(securityTransaction, coverFace, isLongPortion: false);
                            coverTxn.Price = model.Price.Value;
                            coverTxn.Consideration = _calculator.AllBondCalc(new()
                            {
                                CleanPrice = model.Price.Value, FaceValue = coverFace, CouponRate = product.CouponRate ?? 0,
                                Interval = product.CouponFrequency, ValueDate = model.ValueDate.Value, MaturityDate = product.MaturityDate, DayCountBasis = product.CountBasis
                            }, isSystem: true).Data.BondConsideration;
                            await _accountingEntry.ShortBuy(securityBooking.Id, request.Id, user, coverTxn.ValueDate, coverTxn, 0, token);

                            // Persist the cover child and link it to the parent. The parent transaction posts
                            // no journal of its own here — its GL lives on these split children — so without
                            // this, GetTradeDetails (which reads the parent's JournalPayload, then the split
                            // children by SplitShort/LongTransactionId) returns an empty glPosting. Mirrors the
                            // sale-into-short split in ProcessSellTransaction (Scenario 3).
                            coverTxn.SecurityBookingId = securityBooking.Id;
                            coverTxn.SecurityBookingRequestId = request.Id;
                            coverTxn.SetSettlementNarration();
                            await _repoTransaction.AddAsync(coverTxn);
                            securityTransaction.SplitShortTransactionId = coverTxn.Id;
                        }

                        // Long leg — normal buy for the excess that establishes the new long position.
                        if (longFace > 0)
                        {
                            longTxn = CreateSplitTransaction(securityTransaction, longFace, isLongPortion: true);
                            longTxn.Price = model.Price.Value;
                            var longCalc = _calculator.AllBondCalc(new()
                            {
                                CleanPrice = model.Price.Value, FaceValue = longFace, CouponRate = product.CouponRate ?? 0,
                                Interval = product.CouponFrequency, ValueDate = model.ValueDate.Value, MaturityDate = product.MaturityDate, DayCountBasis = product.CountBasis
                            }, isSystem: true).Data;
                            longTxn.Consideration = longCalc.BondConsideration;
                            longTxn.AccruedInterest = longCalc.AccruedInterest;
                            await _accountingEntry.LongBuy(securityBooking.Id, request.Id, user, longTxn, token, longCalc);

                            // Persist the long child and link it to the parent (see note on the cover leg).
                            longTxn.SecurityBookingId = securityBooking.Id;
                            longTxn.SecurityBookingRequestId = request.Id;
                            longTxn.SetSettlementNarration();
                            await _repoTransaction.AddAsync(longTxn);
                            securityTransaction.SplitLongTransactionId = longTxn.Id;
                        }

                        // Flag the parent as a split parent so the trade-details endpoint aggregates the
                        // children's GL instead of looking for a (non-existent) journal on the parent.
                        securityTransaction.TransactionSplitType = SplitType.None;

                        // Caller applies the position update per split leg (cover, then excess) instead
                        // of the whole (un-split) transaction — see the call site for why.
                        return (coverTxn, longTxn);
                    }
                    else
                        await _accountingEntry.LongplusSell(securityBooking.Id, request.Id, user, securityTransaction, token, securityBooking);
                    break;
                case Portfolio_Type_Category.FVOCI:
                    if (securityTransaction.BookingType == BookingType.CouterParty)
                        await _accountingEntry.Fvoci_OverBuyingTopUp(securityBooking.Id, request.Id, user, securityTransaction, token);
                    else
                        await _accountingEntry.Fvoci_LongplusSell(securityBooking.Id, request.Id, user, securityTransaction, token, securityBooking);
                    break;
            }
            // Seed a day-0 market price for a newly-booked FVPL/FVOCI instrument (auto-active) so its
            // FIRST Valuation EOD has a price to mark against instead of failing Failed_Missing_Price and
            // blocking Snapshot & Freeze. Idempotent — only when the instrument has no active price yet.
            //await SeedMarkToMarketPrice(securityBooking);
            return (null, null);
        }

        /// <summary>
        /// Seed a day-0 market price for a newly-booked FVPL/FVOCI instrument from its trade CLEAN price,
        /// so the instrument is never "unpriced" on its first Valuation EOD (unrealised movement ≈ 0 —
        /// correct for a fresh position; the trade price IS the fair value at acquisition). Auto-active
        /// (no maker-checker for the seed); a later approved market price supersedes it by RevaluationDate
        /// (newest-wins). Idempotent: only when the instrument has no active price yet — the market feed /
        /// manual uploads take over from there. Never breaks the booking (failure just leaves the
        /// pre-existing "upload a price first" behaviour).
        /// </summary>
        //private async Task SeedMarkToMarketPrice(SecurityBooking booking)
        //{
        //    if (booking is null) return;
        //    if (booking.Portfolio_Type_Category != Portfolio_Type_Category.FVPL &&
        //        booking.Portfolio_Type_Category != Portfolio_Type_Category.FVOCI)
        //        return;                                   // only FVPL/FVOCI are marked to market
        //    if (string.IsNullOrWhiteSpace(booking.SecurityName) || booking.Price <= 0)
        //        return;

        //    try
        //    {
        //        var existing = await _mtmInstrumentRepo.GetBy(m =>
        //            m.InstrumentName == booking.SecurityName && m.IsActive && !m.Deleted);
        //        if (existing != null) return;             // already priced — don't overwrite the market price

        //        await _mtmInstrumentRepo.AddAsync(new MarkToMarketInstrument
        //        {
        //            Id = Guid.NewGuid(),
        //            InstrumentName = booking.SecurityName, // matches Product.SecurityName — the MTM lookup key
        //            NewPrice = booking.Price,              // trade clean price = fair value at acquisition
        //            CurrentPrice = booking.Price,
        //            PreviousPrice = booking.Price,
        //            RevaluationDate = booking.ValueDate,
        //            ProductType = booking.ProductType,
        //            IsActive = true,                       // auto-active per the agreed policy
        //            Created_By = booking.Created_By
        //        });

        //        _logger.LogInformation(
        //            "Seeded day-0 MTM price for {Instrument} at {Price} from the trade — no prior active price.",
        //            booking.SecurityName, booking.Price);
        //    }
        //    catch (Exception ex)
        //    {
        //        _logger.LogError(ex, "Failed to seed day-0 MTM price for {Instrument}", booking.SecurityName);
        //    }
        //}

        #region ProcessSellTransaction - CORRECTED
        /// <summary>
        /// Processes sell transactions for Interest Bearing instruments according to Dome Doc specifications.
        ///
        /// Scenarios handled:
        /// 1. New Short Sale (no existing position) → ShortSale
        /// 2. Partial Sale (remains long) → LongplusSell
        /// 3. Sale into Short (exceeds position) → Split: LongplusSell + ShortSale
        ///
        /// Per Dome Doc:
        /// - "Long + Sale (Partial Sale)" - uses Moving WA, pro-rata Premium/Discount
        /// - "Long + Sale (into short Position)" - SPLIT is mandatory and explicit
        /// </summary>
        private async Task ProcessSellTransaction(SecurityBookingRequest request, SecurityBooking securityBooking, SecurityTransaction securityTransaction, NewBookingModel model, AppUser user, string token, CalcInvestmentBondResponse calc, bool existed, SecurityBooking existingSecurity)
        {
            // Shorts are only permitted in FVPL. Reject a counter-party sell that would create or extend
            // a short in FVOCI / HTM — you cannot short a hold-to-collect (Amortised) or OCI position.
            // Checked against the TOTAL held quantity (settled + pending buys) so selling against a lot
            // that is still settling is allowed, but a genuine net short is refused at booking time
            // instead of silently creating a negative-face position that only blocks the EOD freeze gate.
            if (securityTransaction.BookingType == BookingType.CouterParty
                && model.Portfolio_Type_Category != Portfolio_Type_Category.FVPL)
            {
                var heldQty = (existingSecurity?.FaceValue ?? 0m) + (existingSecurity?.UnsettledFaceValue ?? 0m);
                if (securityTransaction.FaceValue > heldQty)
                    throw new ValidationException(
                        $"Cannot short a {model.Portfolio_Type_Category} position. This sell of " +
                        $"{securityTransaction.FaceValue:N0} exceeds the held quantity of {heldQty:N0} " +
                        $"for {securityBooking.SecurityName}. Short positions are only allowed in FVPL.");
            }

            // Future-dated trades: do NOT post GL journals at booking time.
            // The settlement processor picks up these trades on their value date
            // (via the !IsJournalPosted filter) and posts the journal then.
            if (securityTransaction.IsFutureTransaction)
            {
                securityTransaction.IsCompleted = true;
                // IsJournalPosted intentionally left false — owned by settlement processor
                return;
            }

            // ═══════════════════════════════════════════════════════════════════════════
            // SCENARIO 1: New Short Sale (No existing position)
            // Per Dome Doc: Pure short sale - no long position to close
            // ═══════════════════════════════════════════════════════════════════════════
            if (existingSecurity is null)
            {
                try
                {
                    await ExecuteShortSale(model.Portfolio_Type_Category.Value, securityBooking.Id, request.Id, securityTransaction, user, token, calc);

                    if (securityBooking.FaceValue != 0)
                        securityBooking.DirtyPrice = (securityBooking.Consideration / securityBooking.FaceValue) * 100;

                    securityTransaction.IsCompleted = true;
                    securityTransaction.IsJournalPosted = true;
                }
                catch (Exception ex)
                {
                    await HandleErrorCleanup(existed, securityBooking, "Sell (new short)", ex);
                }
                return;
            }

            // ═══════════════════════════════════════════════════════════════════════════
            // SCENARIO 1b: Extend an EXISTING short position (already short → sell more)
            // There is no long to close, so this is a pure ADDITIONAL short sale — NOT a
            // long-into-short split. Must be handled before the newFaceValue / Scenario-3 logic
            // below, which assumes the existing position is long (it would treat the negative
            // existing face as a "long to close" and break — the reported "cannot short an
            // already-short position").
            // ═══════════════════════════════════════════════════════════════════════════
            if (existingSecurity.FaceValue < 0)
            {
                try
                {
                    await ExecuteShortSale(model.Portfolio_Type_Category.Value, securityBooking.Id, request.Id, securityTransaction, user, token, calc);

                    if (!securityTransaction.IsFutureTransaction)
                        securityBooking.porfolioUpdateForExtendShort(securityTransaction);  // -X -> -(X+Q)

                    securityTransaction.IsCompleted = true;
                    securityTransaction.IsJournalPosted = true;
                }
                catch (Exception ex)
                {
                    await HandleErrorCleanup(existed, securityBooking, "Sell (extend short)", ex);
                }
                return;
            }

            // Calculate remaining position after sale
            var newFaceValue = existingSecurity.FaceValue - securityTransaction.FaceValue;

            // ═══════════════════════════════════════════════════════════════════════════
            // SCENARIO 2: Partial Sale (Remains Long)
            // Per Dome Doc: "Long + Sale (Partial Sale)" - position stays positive
            // Uses Moving Weighted Average and pro-rata Premium/Discount allocation
            // ═══════════════════════════════════════════════════════════════════════════
            if (newFaceValue >= 0)
            {
                try
                {
                    await ExecuteLongPlusSell(model.Portfolio_Type_Category.Value, securityBooking.Id, request.Id, securityTransaction, model, user, token, existingSecurity);

                    //securityBooking.Discount_Premium = securityTransaction.Discount_Premium;

                    if (!securityTransaction.IsFutureTransaction)
                        securityBooking.porfolioUpdateForSell(securityTransaction);

                    securityTransaction.IsCompleted = true;
                    securityTransaction.IsJournalPosted = true;
                }
                catch (Exception ex)
                {
                    await HandleErrorCleanup(existed, securityBooking, "Sell (partial)", ex);
                }
                return;
            }

            // ═══════════════════════════════════════════════════════════════════════════
            // SCENARIO 3: Sale into Short Position (Exceeds Holding)
            // Per Dome Doc: "Long + Sale (into short Position)"
            //
            // CRITICAL: System must SPLIT the sale into two logical parts:
            // Part A: Long Sale Portion (closes existing position) → LongplusSell
            // Part B: Short Sale Portion (creates short position) → ShortSale
            //
            // "This split is mandatory and explicit. No single blended calculation is allowed."
            // ═══════════════════════════════════════════════════════════════════════════
            try
            {
                // Calculate the split
                var longSaleFaceValue = existingSecurity.FaceValue;  // Close entire long position
                var shortSaleFaceValue = securityTransaction.FaceValue - existingSecurity.FaceValue;  // Excess becomes short

                // Get product info for calculations
                var product = await _repoProduct.GetByIdAsync(securityBooking.ProductId);

                // ─────────────────────────────────────────────────────────────────────
                // PART A: Process Long Sale Portion (Close existing long position)
                // Per Dome Doc: Uses Moving WA, pro-rata Premium/Discount allocation
                // ─────────────────────────────────────────────────────────────────────
                var longSaleTransaction = CreateSplitTransaction(securityTransaction, longSaleFaceValue, true);

                // Calculate values for long portion
                var longCalc = _calculator.AllBondCalc(new()
                {
                    CleanPrice = model.Price.Value,
                    FaceValue = longSaleFaceValue,
                    CouponRate = product.CouponRate ?? 0,
                    Interval = product.CouponFrequency,
                    CurrentFaceValuePostition = existingSecurity.FaceValue,
                    CurrrentDiscountPremiumAmount = existingSecurity.Discount_Premium,
                    ValueDate = model.ValueDate.Value,
                    MaturityDate = product.MaturityDate,
                    DayCountBasis = product.CountBasis,
                }, isSystem: true).Data;

                longSaleTransaction.Consideration = longCalc.BondConsideration;
                longSaleTransaction.AccruedInterest = longCalc.AccruedInterest;
                longSaleTransaction.Price = model.Price.Value;

                await ExecuteLongPlusSell(model.Portfolio_Type_Category.Value, securityBooking.Id, request.Id, longSaleTransaction, model, user, token, existingSecurity);

                // Save the long portion transaction
                longSaleTransaction.SecurityBookingId = securityBooking.Id;
                longSaleTransaction.SecurityBookingRequestId = request.Id;
                longSaleTransaction.SetSettlementNarration();
                await _repoTransaction.AddAsync(longSaleTransaction);

                // After long portion: Premium and Discount are fully exhausted
                // Per Dome Doc: "Premium and discount are fully exhausted before shorting"

                // ─────────────────────────────────────────────────────────────────────
                // PART B: Process Short Sale Portion (Create short position)
                // Per Dome Doc: "No premium or discount is created for short positions"
                // "No weighted average applies to shorts"
                // ─────────────────────────────────────────────────────────────────────
                var shortSaleTransaction = CreateSplitTransaction(securityTransaction, shortSaleFaceValue, false);

                // Calculate values for short portion
                var shortCalc = _calculator.AllBondCalc(new()
                {
                    CleanPrice = model.Price.Value,
                    FaceValue = shortSaleFaceValue,
                    CouponRate = product.CouponRate ?? 0,
                    Interval = product.CouponFrequency,
                    ValueDate = model.ValueDate.Value,
                    MaturityDate = product.MaturityDate,
                    DayCountBasis = product.CountBasis,
                }, isSystem: true).Data;

                shortSaleTransaction.Consideration = shortCalc.BondConsideration;
                shortSaleTransaction.AccruedInterest = shortCalc.AccruedInterest;
                shortSaleTransaction.Price = model.Price.Value;

                await ExecuteShortSale(model.Portfolio_Type_Category.Value, securityBooking.Id, request.Id, shortSaleTransaction, user, token, shortCalc);

                // Save the short portion transaction
                shortSaleTransaction.SecurityBookingId = securityBooking.Id;
                shortSaleTransaction.SecurityBookingRequestId = request.Id;
                shortSaleTransaction.SetSettlementNarration();
                await _repoTransaction.AddAsync(shortSaleTransaction);

                // Update portfolio to reflect short position
                //if (!securityTransaction.IsFutureTransaction)
                //    securityBooking.porfolioUpdateForSell(securityTransaction);

                // ✅ CORRECT - Process LONG portion first (exhausts premium/discount)
                if (!securityTransaction.IsFutureTransaction)
                {
                    securityBooking.porfolioUpdateForSell(longSaleTransaction);  // Exhausts premium/discount
                    securityBooking.porfolioUpdateForShortSale(shortSaleTransaction);  // Sets short position
                }

                // Update original transaction with combined results
                securityTransaction.IsCompleted = true;
                securityTransaction.IsJournalPosted = true;

                // Store split transaction references for audit trail
                securityTransaction.SplitLongTransactionId = longSaleTransaction.Id;
                securityTransaction.SplitShortTransactionId = shortSaleTransaction.Id;
                securityTransaction.TransactionSplitType = SplitType.None; // Parent transaction
            }
            catch (Exception ex)
            {
                await HandleErrorCleanup(existed, securityBooking, "Sell (into short)", ex);
            }
        }

        #endregion

        #region Helper Methods for ProcessSellTransaction

        /// <summary>
        /// Creates a split transaction for Long+Sale into Short scenarios
        /// Per Dome Doc: "This split is mandatory and explicit"
        /// </summary>
        private SecurityTransaction CreateSplitTransaction(SecurityTransaction originalTransaction, decimal faceValue, bool isLongPortion)
        {
            return new SecurityTransaction
            {
                Id = Guid.NewGuid(),
                FaceValue = faceValue,
                Price = originalTransaction.Price,
                ValueDate = originalTransaction.ValueDate,
                BookingType = originalTransaction.BookingType,
                BookingTransactionType = originalTransaction.BookingTransactionType,
                IsFutureTransaction = originalTransaction.IsFutureTransaction,
                OwnerId = originalTransaction.OwnerId,
                SubAccountId = originalTransaction.SubAccountId,
                JournalPostingReference = $"{originalTransaction.JournalPostingReference}-{(isLongPortion ? "LONG" : "SHORT")}",
                ParentTransactionId = originalTransaction.Id,
                TransactionSplitType = isLongPortion ? SplitType.LongPortion : SplitType.ShortPortion
                //Created_At = DateTime.UtcNow,
                //Created_By = originalTransaction.Created_By
            };
        }

        /// <summary>
        /// Executes LongplusSell accounting based on portfolio type
        /// Per Dome Doc: Uses Moving WA, pro-rata Premium/Discount allocation
        /// </summary>
        private async Task ExecuteLongPlusSell(Portfolio_Type_Category portfolioType, Guid securityBookingId, Guid requestId, SecurityTransaction transaction, NewBookingModel model, AppUser user, string token, SecurityBooking existingSecurity)
        {
            if (transaction.BookingType == BookingType.CouterParty)
            {
                switch (portfolioType)
                {
                    case Portfolio_Type_Category.FVPL:
                        await _accountingEntry.LongplusSell(securityBookingId, requestId, user, transaction, token, existingSecurity);
                        break;
                    case Portfolio_Type_Category.FVOCI:
                        await _accountingEntry.Fvoci_LongplusSell(securityBookingId, requestId, user, transaction, token, existingSecurity);
                        break;
                    case Portfolio_Type_Category.Amortized_Cost:
                        await _accountingEntry.Amortised_LongplusSell(securityBookingId, requestId, user, transaction, token, existingSecurity);
                        break;
                }
            }
            else // Customer
            {
                transaction.OwnerId = model.CustomerPortfolioId?.ToString();
                transaction.SubAccountId = model.SubAccountId?.ToString();

                if (model.SubAccountId.HasValue)
                {
                    await SubAccountChecks(
                        model.SubAccountId.Value,
                        transaction.Consideration,
                        transaction.BookingType,
                        transaction.BookingTransactionType);
                }

                switch (portfolioType)
                {
                    case Portfolio_Type_Category.FVPL:
                        await _accountingEntry.LongplusSell(securityBookingId, requestId, user, transaction, token, existingSecurity);
                        break;
                    case Portfolio_Type_Category.FVOCI:
                        await _accountingEntry.Fvoci_LongplusSell(securityBookingId, requestId, user, transaction, token, existingSecurity);
                        break;
                    case Portfolio_Type_Category.Amortized_Cost:
                        await _accountingEntry.Amortised_LongplusSell(securityBookingId, requestId, user, transaction, token, existingSecurity);
                        break;
                }
            }
        }

        /// <summary>
        /// Executes ShortSale accounting based on portfolio type
        /// Per Dome Doc:
        /// - No premium or discount is created for short positions
        /// - No weighted average applies to shorts
        /// - Accrued interest is PAYABLE (not receivable)
        /// </summary>
        private async Task ExecuteShortSale(Portfolio_Type_Category portfolioType, Guid securityBookingId, Guid requestId, SecurityTransaction transaction, AppUser user, string token, CalcInvestmentBondResponse calc)
        {
            switch (portfolioType)
            {
                case Portfolio_Type_Category.FVPL:
                    await _accountingEntry.ShortSale(securityBookingId, requestId, transaction, user, token, calc);
                    break;
                case Portfolio_Type_Category.FVOCI:
                    await _accountingEntry.Fvoci_ShortSale(securityBookingId, requestId, transaction, user, token, calc);
                    break;
                case Portfolio_Type_Category.Amortized_Cost:
                    throw new ValidationException("Short selling is not allowed for HTM (Amortised Cost) portfolios.");
            }
        }

        #endregion

        private async Task<string> BookInterestBearingInstrument(SecurityBookingRequest request, AppUser user, string token, NewBookingModel model, SecurityBooking securityBooking, Product product, string description, bool existed, SecurityBooking existingSecurity)
        {
            // Calculate bond values
            var calc = _calculator.AllBondCalc(new()
            {
                CleanPrice = model.Price.Value,
                FaceValue = model.FaceValue.Value,
                CouponRate = product.CouponRate,
                Interval = product.CouponFrequency,
                ValueDate = model.ValueDate.Value,
                MaturityDate = product.MaturityDate,
                DayCountBasis = product.CountBasis,
            }, isSystem: true).Data;

            // Update model with calculated values
            model.AccruedInterest = calc.AccruedInterest;
            model.DirtyPrice = calc.DirtyPrice;
            model.Yield = calc.YieldRate;
            model.Consideration = calc.BondConsideration;

            // Initialize security transaction
            var securityTransaction = InitializeSecurityTransaction(model, product, user, calc, securityBooking);

            // Handle customer sub-account checks
            if (model.BookingType == BookingType.Customer)
            {
                await SubAccountChecks(model.SubAccountId.Value, securityTransaction.Consideration, securityTransaction.BookingType, securityTransaction.BookingTransactionType);
            }

            /*
            // Handle new booking or future transaction
            if (!existed || securityTransaction.IsFutureTransaction)
            {
                if (model.DirtyPrice is null || model.AccruedInterest is null || model.Price is null)
                    throw new ValidationException("Required pricing values (DirtyPrice, AccruedInterest, Price) cannot be null");

                UpdateBookingForNewTransaction(model, securityBooking, securityTransaction, calc);
                await _securityBookingRepository.AddAsync(securityBooking);
                request.SecurityBookingId = securityBooking.Id;
            }
            */

            // Handle: (a) a brand-new booking, (b) a future buy added to an existing position, or
            // (c) an additional settled buy on an existing position.
            if (!existed)
            {
                if (model.DirtyPrice is null || model.AccruedInterest is null || model.Price is null)
                    throw new ValidationException("Required pricing values (DirtyPrice, AccruedInterest, Price) cannot be null");
                
                UpdateBookingForNewTransaction(model, securityBooking, securityTransaction, calc, existed);
                
                await _securityBookingRepository.AddAsync(securityBooking);
                request.SecurityBookingId = securityBooking.Id;
            }
            else if (securityTransaction.IsFutureTransaction)
            {
                // Future buy into an existing position: accumulate the pending quantity on the
                // existing booking (UpdateBookingForNewTransaction's future branch); the settled
                // position is advanced at settlement. The booking is persisted by the UpdateAsync
                // calls below — no AddAsync (it already exists).
                if (model.DirtyPrice is null || model.AccruedInterest is null || model.Price is null)
                    throw new ValidationException("Required pricing values (DirtyPrice, AccruedInterest, Price) cannot be null");

                description = $"future purchase added to existing position for {securityBooking.BookingType} by {user.FullName}";
                securityBooking.Id = existingSecurity.Id;
                //UpdateBookingForNewTransaction(model, securityBooking, securityTransaction, calc);
                UpdateBookingForNewTransaction(model, securityBooking, securityTransaction, calc, existed);
                request.SecurityBookingId = securityBooking.Id;
            }

            else
            {
                description = $"purchase of additional security created and approved for {securityBooking.BookingType} by {user.FullName}";
                securityBooking.Id = existingSecurity.Id;
                //await _securityBookingRepository.UpdateAsync(securityBooking);
            }

            await SetJournalReference(request, securityBooking, product, securityTransaction);

            // Process buy or sell transaction
            switch (model.BookingTransactionType)
            {
                case BookingTransactionType.Buy:
                    await ProcessBuyTransaction(request, securityBooking, securityTransaction, model, user, token, calc, existed, existingSecurity);

                    // Recompute Portfolio EIR after successful buy settlement (not for future transactions)
                    if (!securityTransaction.IsFutureTransaction
                        && securityTransaction.BookingType == BookingType.CouterParty
                        && securityBooking.FaceValue > 0
                        && product.CouponRate.HasValue
                        && product.CouponFrequency.HasValue
                        && product.MaturityDate > (model.ValueDate ?? DateOnly.FromDateTime(DateTime.Now)))
                    {
                        try
                        {
                            var valuationDate = model.ValueDate ?? DateOnly.FromDateTime(DateTime.Now);
                            securityBooking.PortfolioEIR = Securities.Functions.Features.Bonds.BondsCalculator.ComputePortfolioEir(
                                securityBooking.BookValue,
                                securityBooking.FaceValue,
                                product.CouponRate.Value,
                                valuationDate,
                                product.MaturityDate,
                                (int)product.CouponFrequency.Value,
                                (int)product.CountBasis);
                        }
                        catch (InvalidOperationException ex)
                        {
                            _logger.LogError(ex, "Portfolio EIR validation failed for booking {BookingId}. EIR not persisted.", securityBooking.Id);
                            // Do not persist PortfolioEIR - leave as previous value
                        }
                    }

                    await _securityBookingRepository.UpdateAsync(securityBooking);
                    break;


                case BookingTransactionType.Sell:
                    await ProcessSellTransaction(request, securityBooking, securityTransaction, model, user, token, calc, existed, existingSecurity);
                    break;
                default:
                    break;
            }

            request.RequestStatus = RequestStatus.Approved;
            await _repo.UpdateAsync(request);

            securityTransaction.SecurityBookingId = securityBooking.Id;
            securityTransaction.SecurityBookingRequestId = request.Id;
            securityTransaction.SetSettlementNarration();
            securityBooking.TransactionId = securityTransaction.TransactionId ?? "";

            await _repoTransaction.AddAsync(securityTransaction);
            await _securityBookingRepository.UpdateAsync(securityBooking);

            if (model.BookingType == BookingType.Customer && !securityTransaction.IsFutureTransaction)
            {
                await UpdateSubAccount(model.SubAccountId.Value, securityTransaction.FaceValue, model.BookingType.Value, model.BookingTransactionType);
                await UpdateCustomerSecurityPosition(securityTransaction);
            }

            if (product.ProductType == ProductType.InterestBearing && !existed)
                await CreateCouponSchedule(securityBooking, product, model.Portfolio_Type_Category.Value);

            await _activitylogService.AddLog(new() { Description = description, SecurityBookingId = securityBooking.Id, SecurityBookingRequestId = request.Id, MakerName = request.Created_By, MakerId = request.Created_By_Id });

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

            await _activitylogService.AddLog(new() { Description = description, SecurityBookingId = securityBooking.Id, SecurityBookingRequestId = request.Id, MakerName = request.Created_By, MakerId = request.Created_By_Id });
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
                // Both call sites reach here only for BookingType.Customer, so a missing or
                // malformed portfolio id is a data-integrity fault rather than an absent
                // optional value. Surface it as a validation error instead of letting
                // Guid.Parse throw a raw FormatException/ArgumentNullException out of approval.
                if (!Guid.TryParse(securityTransaction.CustomerPortfolioId, out var customerPortfolioId))
                    throw new ValidationException(
                        $"Customer portfolio id is missing or invalid for transaction {securityTransaction.Id}; cannot update the customer security position.");

                booking = new();
                booking.SecurityBookingId = securityTransaction.SecurityBookingId;
                booking.CustomerPortfolioId = customerPortfolioId;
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


            await _activitylogService.AddLog(new() { Description = description, SecurityBookingRequestId = request.Id, MakerName = request.Created_By, MakerId = request.Created_By_Id });
        }

        private string GenerateJournalPostId(SecurityBooking booking, SecurityTransaction transaction, Product product)
        {
            var identifierName = transaction.BookingType == BookingType.CouterParty
                ? booking.CounterPartyName
                : booking.CustomerPortfolioId.ToString();

            return GenerateJournalPostId(transaction.BookingTransactionType, product, identifierName);
        }

        // Extracted so other flows that don't have a SecurityBooking to hand (e.g. CASA customer trades,
        // which post against a treasury booking that isn't tied to the customer) can still produce a
        // reference in the exact same format — just supplying their own identifierName (fed through
        // FirstLetters the same way booking.CounterPartyName is above) instead of reading it off a booking.
        public static string GenerateJournalPostId(BookingTransactionType transactionType, Product product, string identifierName)
        {
            var transactiontypeCode = GetTransactType(transactionType);
            var bearingtypeCode = GenerateBearingTypeCode(product.ProductType);
            var identifierCode = FirstLetters(identifierName);

            return $"{product.InterestBearingInstrumentType?.ToString()}-{transactiontypeCode}-{bearingtypeCode}-{identifierCode}-{DateTime.Now.ToString("yyyyMMddHHmmss")}";
        }
        private string GenerateJournalPostIdSoloTrade(SecurityBooking booking, SecurityTransaction transaction, Product product, int count)
        {
            var type = product.ProductType == ProductType.InterestBearing ? "IB" : "DI";
            var instrumentName = StripSpaces(product.ProductName);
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
            var instrumentName = StripSpaces(product.ProductName);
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

        /// <summary>
        /// Removes spaces for use inside a journal posting reference. Returns empty for a
        /// missing name rather than throwing: a reference segment is descriptive only, and a
        /// product with no name must not be able to abort an otherwise valid approval.
        /// </summary>
        static string StripSpaces(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            return value.Replace(" ", "");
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

        public async Task<string> FetchCustodyChargeLedger(Guid chargeId, string token)
        {
            var chargeTask = await FetchChargesAndCommissionInfo(chargeId, token);

            return chargeTask.LedgerCode;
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

        public async Task<SecurityBooking> HandleBulkTPSBookingApproval(SecurityBookingRequest request, List<Product> products, AppUser user, string token)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var model = JsonSerializer.Deserialize<NewBookingModel>(request.MetaInfo, options);

            if (model?.ProductId == null)
                throw new ValidationException("No product selected");

            SecurityBooking securityBooking = new();
            securityBooking.MapToBooking(model);

            var product = products.FirstOrDefault(p => p.Id == securityBooking.ProductId);
            if (product is null)
                throw new ValidationException("Product selected for this booking not found");

            if (product.ProductType == ProductType.NonInterestBearing && model.DiscountRate == null)
                throw new ValidationException("Discount rate is required");

            securityBooking.SecurityCode = product.SecurityCode;
            securityBooking.SecurityName = product.SecurityName;
            securityBooking.Issuer = product.Issuer;
            securityBooking.MaturityDate = product.MaturityDate;
            securityBooking.ProductId = product.Id;
            securityBooking.ProductType = product.ProductType;

            var description = "";
            bool existed = false;

            var existingSecurity = await _securityBookingRepository.GetBy(c => c.SecurityCode == product.SecurityCode && c.Portfolio_Type_Category == model.Portfolio_Type_Category);

            if (existingSecurity is null)
            {
                description = $"Security purchase created and approved for {securityBooking.BookingType} by {user.FullName}";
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
                securityBooking.Id = existingSecurity.Id;
            }

            await HandleTPSBulkTransactionsUpload(request, user, model, securityBooking, product, description, existed, existingSecurity);
            await _activitylogService.AddLog(new() { Description = "Third Party Settlement approved successfully (Pending posting)", SecurityBookingRequestId = request.Id, MakerName = request.Created_By, MakerId = request.Created_By_Id });

            return securityBooking;
        }

        private async Task HandleTPSBulkTransactionsUpload(SecurityBookingRequest request,AppUser user,NewBookingModel model,SecurityBooking securityBooking,Product product,string description,bool existed,SecurityBooking existingSecurity)
        {
            SecurityTransaction st = new();
            st.Id = Guid.NewGuid();
            st.BookingTransactionType = model.BookingTransactionType;
            st.CustomerTransactionType = model.BookingTransactionType;
            st.Consideration = model.Consideration ?? 0m;
            st.ValueDate = model.ValueDate.Value;
            st.TradeDate = model.TradeDate.Value;
            st.FMDQCharge = model.FMDQCharge ?? 0m;
            st.Yield = model.Yield ?? 0m;
            st.Price = model.Price ?? 0m;
            st.FaceValue = model.FaceValue ?? 0m;
            st.SecurityCode = product.SecurityCode;
            st.SecurityName = product.SecurityName;
            st.Currency = product.Currency;
            st.Commission = model.Commission ?? 0m;
            st.SellConsideration = model.SellConsideration ?? 0m;
            st.BuyConsideration = model.BuyConsideration ?? 0m;
            st.BuyCounterParty = model.BuyCounterParty;
            st.SellCounterParty = model.SellCounterParty;
            st.BuyPrice = model.BuyPrice ?? 0m;
            st.SellPrice = model.SellPrice ?? 0m;
            st.BuyYield = model.BuyYield ?? 0m;
            st.SellYield = model.SellYield ?? 0m;
            st.NetSettlement = model.NetSettlement ?? 0m;
            st.BuyDiscountRate = model.BuyDiscountRate ?? 0m;
            st.SellDiscountRate = model.SellDiscountRate ?? 0m;
            st.SecAndFMDQCharge = model.SecAndFMDQCharge ?? 0m;
            st.GroupIdentifier = model.GroupIdentifier;

            if (product.CouponRate.HasValue)
                st.CouponRate = product.CouponRate.Value;

            st.CustomerPortfolioId = securityBooking.CustomerPortfolioId?.ToString();
            st.OwnerId = securityBooking.CounterPartyId;
            st.CustomerTransactionType = BookingTransactionType.Settlement;

            if (!existed)
            {
                st.FaceValue = model.FaceValue ?? 0m;
                st.Consideration = model.Consideration ?? 0m;
                st.Commission = model.Commission ?? 0m;

                securityBooking.FaceValue = model.FaceValue ?? securityBooking.FaceValue;
                securityBooking.Position = model.FaceValue ?? securityBooking.Position;
                securityBooking.Consideration = model.Consideration ?? securityBooking.Consideration;
                securityBooking.Commission = model.Commission ?? securityBooking.Commission;
                securityBooking.Price = model.Price ?? securityBooking.Price;
                securityBooking.DirtyPrice = model.DirtyPrice ?? securityBooking.DirtyPrice;
                securityBooking.AccruedInterest = model.AccruedInterest ?? securityBooking.AccruedInterest;

                await _securityBookingRepository.AddAsync(securityBooking);
                request.SecurityBookingId = securityBooking.Id;
            }
            else
            {
                description = $"purchase of additional security created and approved for {securityBooking.BookingType.ToString()} by {user.FullName}";
                securityBooking.Id = existingSecurity.Id;
                await _securityBookingRepository.UpdateAsync(securityBooking);               
            }

            st.JournalPostingReference = null;
            st.IsCompleted = false;
            st.IsJournalPosted = false;
            st.SecurityBookingRequestId = request.Id;
            st.SecurityBookingId = securityBooking.Id;
            st.DestinationCasaAccount = model.CustomerAccountNo;
            st.Approved_By = user.FullName;
            st.Approved_By_Id = user.UserId;
            st.Approved_By_Branch_Id = user.BranchCode;
            st.ApprovedOn = DateTime.UtcNow;

            request.RequestStatus = RequestStatus.Approved;
            request.JournalPostingReference = null;
            await _repo.UpdateAsync(request);

            await _repoTransaction.AddAsync(st);
        }

        public async Task<(string, string)> PostApprovedTPSSettlements(List<SecurityBooking> securityBookings, List<Product> products, List<CustomerPortfolio> customerPortfolios, AppUser user, string token)
        {
            string defaultGroup = "SetA";
            if (securityBookings == null || !securityBookings.Any())
                return ("0 record processed", "No approved unposted TPS settlements found.");

            // The grouping key below dereferences CustomerPortfolioId, and it runs outside the
            // per-group try/catch — so a single booking with no portfolio id would abort the
            // entire batch. Set those aside as errors and post the rest, matching how every
            // other per-group failure is handled here.
            var unassigned = securityBookings.Where(x => x.CustomerPortfolioId is null).ToList();
            securityBookings = securityBookings.Where(x => x.CustomerPortfolioId is not null).ToList();

            if (!securityBookings.Any())
                return ("0 record processed",
                    $"No postable TPS settlements found; {unassigned.Count} booking(s) have no customer portfolio id.");

            var grouped = securityBookings
                .GroupBy(x => new
                {
                    CustomerPortfolioId = x.CustomerPortfolioId.Value,
                    GroupIdentifier = string.IsNullOrWhiteSpace(x.GroupIdentifier)
                                ? defaultGroup
                                : x.GroupIdentifier.Trim().ToUpper(),
                    ProductType = x.ProductType
                    
                })
                .ToList();

            // Logger grouped booking
            _logger.LogInformation("Grouped bookings: {@Summary}", grouped.Select(g => new
                                                 {
                                                     g.Key.CustomerPortfolioId,
                                                     g.Key.ProductType,
                                                     g.Key.GroupIdentifier,
                                                     Count = g.Count()
                                                 }));

            int groupsPosted = 0;
            var errors = new List<string>();

            foreach (var booking in unassigned)
                errors.Add($"Skipped booking {booking.Id} ({booking.SecurityCode}): no customer portfolio id.");

            foreach (var group in grouped)
            {
                try
                {
                    // Consolidate totals across bookings in the group
                    decimal totalBuy = group.Sum(g => g.BuyConsideration ?? 0m);
                    decimal totalSell = group.Sum(g => g.SellConsideration ?? 0m);
                    decimal totalCommission = group.Sum(g => g.Commission ?? 0m);
                    decimal totalFmdq = group.Sum(g => g.FMDQCharge ?? 0m);
                    decimal totalSec = group.Sum(g => g.SecAndFMDQCharge ?? 0m);

                    decimal netSettlement = totalSell - totalBuy;

                    var firstBooking = group.First();

                    var customerPortfolio = customerPortfolios.FirstOrDefault(x => x.Id == firstBooking.CustomerPortfolioId.Value);
                    if (customerPortfolio == null)
                    {
                        errors.Add($"Customer portfolio not found for id {firstBooking.CustomerPortfolioId.Value}");
                        continue;
                    }

                    var groupIdentifier = firstBooking.GroupIdentifier;

                    // Build journal code 
                    //var transactionCount = await _repoTransaction.Count(c => c.Deleted == false);
                    var transactiontypeCode = GetTransactType(BookingTransactionType.Settlement);
                    var type = GenerateBearingTypeCode(firstBooking.ProductType);
                    var instrumentName = (firstBooking.SecurityName ?? "INST").Replace(" ", "");
                    var maturityDate = firstBooking.MaturityDate.ToString("MMMMyyyy");
                    var sequenceNumber = (1200 + groupsPosted).ToString("D5");
                    var journalTransactionCode = $"{transactiontypeCode}-{type}-{instrumentName}-GRP-{group.Key.GroupIdentifier}-{firstBooking.BuyCounterParty ?? "N/A"}-{firstBooking.SellCounterParty ?? "N/A"}-{maturityDate}-{sequenceNumber}";

                    // Fetch account ledgers for charges/commissions from product mapping (here we pick first product in group)
                    var product = products.FirstOrDefault(x => x.SecurityCode == firstBooking.SecurityCode);
                    var fmdqAccount = string.Empty;
                    var secAndFmdqAccount = string.Empty;
                    var commissionAccount = string.Empty;

                    if (product != null)
                    {
                        if (product.FmdqCharge != null && product.FmdqCharge != Guid.Empty)
                        {
                            var fmdqChargeAcct = await FetchChargesAndCommissionInfo(product.FmdqCharge.Value, token);
                            fmdqAccount = fmdqChargeAcct?.LedgerCode ?? string.Empty;
                        }

                        if (product.SecAndFmdqCharge != null && product.SecAndFmdqCharge != Guid.Empty)
                        {
                            var secAndFmdqChargeAcct = await FetchChargesAndCommissionInfo(product.SecAndFmdqCharge, token);
                            secAndFmdqAccount = secAndFmdqChargeAcct?.LedgerCode ?? string.Empty;
                        }

                        if (product.Commsission != null && product.Commsission != Guid.Empty) // keep original property name
                        {
                            var commissionChargeAccount = await FetchChargesAndCommissionInfo(product.Commsission, token);
                            commissionAccount = commissionChargeAccount?.LedgerCode ?? string.Empty;
                        }
                    }

                    // Portfolio-level net settlement ledger
                    var portfolioAccountDetails = await _repoPortfolioCategory.GetBy(c => c.Category == Portfolio_Type_Category.ThirdPartySettlement);
                    if (portfolioAccountDetails is null)
                        throw new ValidationException($"Portfolio mapping not found for {Portfolio_Type_Category.ThirdPartySettlement}");

                    bool isInterestBearing = firstBooking.ProductType == ProductType.InterestBearing;
                    var ledgerAccountNumber = isInterestBearing
                        ? portfolioAccountDetails.InterestBearingNetSettlementAccount
                        : portfolioAccountDetails.DiscountNetSettlementAccount;

                    if (string.IsNullOrEmpty(ledgerAccountNumber))
                        throw new ValidationException($"Net Settlement Account not configured for {Portfolio_Type_Category.ThirdPartySettlement}");

                    if (string.IsNullOrEmpty(customerPortfolio.AccountNumber))
                        throw new ValidationException($"Customer portfolio {customerPortfolio.PortfolioCode} has no account configured.");

                    TPSTradeJournalDetails journalDetails = await _accountingEntry.HandleTPSettlementTradeAccounting(
                        customerPortfolio,
                        customerPortfolio.AccountNumber,
                        ledgerAccountNumber,
                        commissionAccount,
                        fmdqAccount,
                        netSettlement,
                        totalCommission,
                        totalFmdq,
                        totalSec,
                        secAndFmdqAccount,
                        totalBuy,
                        totalSell,
                        $"TPS Group - Group {group.Key.GroupIdentifier} posting for Customer {customerPortfolio.PortfolioCode}",
                        isInterestBearing,
                        journalTransactionCode,
                        user,
                        groupIdentifier,
                        firstBooking.Currency ?? "NGN"
                    );

                    if (journalDetails != null)
                    {
                        // Update every booking/request/transaction in group to mark posting success
                        foreach (var booking in group)
                        {
                            if (booking.SecurityBookingRequestId.HasValue)
                            {
                                var req = await _repo.GetByIdAsync(booking.SecurityBookingRequestId.Value);
                                if (req != null)
                                {
                                    req.JournalPostingReference = journalTransactionCode;
                                    await _repo.UpdateAsync(req);
                                }
                            }

                            if (booking.SecurityBookingRequestId.HasValue)
                            {
                                SecurityTransaction txn = await _repoTransaction.GetBy(x => x.SecurityBookingRequestId == booking.SecurityBookingRequestId.Value);
                                if (txn != null)
                                {
                                    txn.CommissionJournalRemarks = journalDetails.CommissionJournalRemarks;
                                    txn.CommissionDebitNarration = journalDetails.CommissionDebitNarration;
                                    txn.CommissionCreditNarration = journalDetails.CommissionCreditNarration;

                                    txn.FmdqJournalRemarks = journalDetails.FmdqJournalRemarks;
                                    txn.FmdqDebitNarration = journalDetails.FmdqDebitNarration;
                                    txn.FmdqCreditNarration = journalDetails.FmdqCreditNarration;

                                    txn.ConsiderationJournalRemarks = journalDetails.ConsiderationJournalRemarks;
                                    txn.ConsiderationDebitNarration = journalDetails.ConsiderationDebitNarration;
                                    txn.ConsiderationCreditNarration = journalDetails.ConsiderationCreditNarration;

                                    txn.SecAndFmdqJournalRemarks = journalDetails.SecAndFmdqJournalRemarks;
                                    txn.SecAndFmdqDebitNarration = journalDetails.SecAndFmdqDebitNarration;
                                    txn.SecAndFmdqCreditNarration = journalDetails.SecAndFmdqCreditNarration;

                                    txn.CustomerAccountNumber = journalDetails.CustomerAccountNumber;
                                    txn.BankInternalAccount = journalDetails.BankInternalAccount;
                                    txn.BankCommissionAccount = journalDetails.BankCommissionAccount;
                                    txn.BankFmdqAccount = journalDetails.BankFmdqAccount;
                                    txn.TransactionId = journalDetails.TransactionId ?? txn.TransactionId ?? journalTransactionCode;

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

                                    if (!string.IsNullOrEmpty(journalDetails.SecAndFmdqJournalPayload))
                                        allJournalPayloads.Add($"FMDQ: {journalDetails.SecAndFmdqJournalPayload}");
                                    if (!string.IsNullOrEmpty(journalDetails.SecAndFmdqJournalResponse))
                                        allJournalResponses.Add($"FMDQ: {journalDetails.SecAndFmdqJournalResponse}");

                                    txn.JournalPayload = string.Join(" | ", allJournalPayloads);
                                    txn.JournalResponse = string.Join(" | ", allJournalResponses);

                                    txn.JournalPostingReference = journalTransactionCode;
                                    txn.IsJournalPosted = true;
                                    txn.IsCompleted = true;
                                    await _repoTransaction.UpdateAsync(txn);
                                }
                            }
                        }

                        groupsPosted++;
                    }
                    else
                    {
                        errors.Add($"Accounting service returned null journalDetails for group Customer {group.Key.CustomerPortfolioId}, ProductType {group.Key.ProductType}");
                    }
                }
                catch (Exception ex)
                {
                    errors.Add($"Error posting group Customer={group.Key.CustomerPortfolioId}, ProductType={group.Key.ProductType}: {ex.Message}");
                    await _activitylogService.AddLog(new() { Description = $"Error posting TPS group for CustomerPortfolioId={group.Key.CustomerPortfolioId}, ProductType={group.Key.ProductType}: {ex.Message}" });
                }
            }

            var msg = $"Posted {groupsPosted} TPS groups. Errors: {errors.Count}";
            var errorsSummary = errors.Any() ? string.Join(" | ", errors) : null;
            return (msg, errorsSummary);
        }       

    }
}

/*
//private void UpdateBookingForNewTransaction(NewBookingModel model, SecurityBooking securityBooking, SecurityTransaction securityTransaction, CalcInvestmentBondResponse calc)
//{
//    var faceValue = model.FaceValue.Value;
//    var consideration = model.Consideration.Value;
//    var cleanValue = faceValue * (model.Price.Value / 100m);

//    // Always set transaction values (these are trade details, not portfolio state)
//    securityTransaction.FaceValue = faceValue;
//    securityTransaction.Consideration = consideration;
//    securityTransaction.Discount_Premium = calc.DiscountPremiumAmount;

//    if (model.Price == 100)
//    {
//        securityTransaction.BookValue = faceValue;
//    }
//    else if (model.Price < 100)
//    {
//        securityTransaction.BookValue = cleanValue;
//        securityTransaction.Discount = faceValue - cleanValue;
//    }
//    else if (model.Price > 100)
//    {
//        securityTransaction.BookValue = cleanValue;
//        securityTransaction.Premium = cleanValue - faceValue;
//    }

//    // For future/unsettled transactions, DON'T update portfolio balances
//    if (securityTransaction.IsFutureTransaction)
//    {
//        // Set booking to zero/pending state
//        securityBooking.FaceValue = 0;
//        securityBooking.Position = 0;
//        securityBooking.Consideration = 0;
//        securityBooking.BookValue = 0;
//        securityBooking.WeightedAverage = 0;
//        securityBooking.Premium = 0;
//        securityBooking.Discount = 0;
//        securityBooking.Discount_Premium = 0;

//        // Store trade details for reference (but not as portfolio state)
//        securityBooking.Price = model.Price.Value;
//        securityBooking.DirtyPrice = model.DirtyPrice.Value;
//        securityBooking.AccruedInterest = model.AccruedInterest.Value;
//        securityBooking.SettlementStatus = SettlementStatus.UnSettled;

//        return;  // Exit early - no portfolio update
//    }

//    // For settled transactions, update portfolio balances
//    if (model.BookingType == BookingType.CouterParty)
//    {
//        var multiplier = model.BookingTransactionType == BookingTransactionType.Buy ? 1 : -1;

//        securityBooking.FaceValue = faceValue * multiplier;
//        securityBooking.Position = faceValue * multiplier;
//        securityBooking.Consideration = consideration * multiplier;

//        if (model.Price == 100)
//        {
//            securityBooking.BookValue = faceValue * multiplier;
//        }
//        else if (model.Price < 100)
//        {
//            securityBooking.BookValue = cleanValue * multiplier;
//            securityBooking.Discount = faceValue - cleanValue;
//        }
//        else if (model.Price > 100)
//        {
//            securityBooking.BookValue = cleanValue * multiplier;
//            securityBooking.Premium = cleanValue - faceValue;
//        }
//    }
//    else
//    {
//        // Customer transaction - bank is on opposite side
//        securityBooking.FaceValue -= faceValue;
//        securityBooking.Position -= faceValue;
//        securityBooking.Consideration -= consideration;
//    }

//    securityBooking.Discount_Premium = calc.DiscountPremiumAmount;
//    securityBooking.Price = model.Price.Value;
//    securityBooking.DirtyPrice = model.DirtyPrice.Value;
//    securityBooking.AccruedInterest = model.AccruedInterest.Value;
//    securityBooking.WeightedAverage = model.Price.Value;
//    securityBooking.SettlementStatus = SettlementStatus.Settled;
//}
//private void UpdateBookingForNewTransaction(NewBookingModel model, SecurityBooking securityBooking, SecurityTransaction securityTransaction, CalcInvestmentBondResponse calc)
//{
//    var faceValue = model.FaceValue.Value;
//    var consideration = model.Consideration.Value;

//    if (model.BookingType == BookingType.CouterParty)
//    {
//        var multiplier = model.BookingTransactionType == BookingTransactionType.Buy ? 1 : -1;
//        securityBooking.FaceValue = faceValue * multiplier;
//        securityBooking.Position = faceValue * multiplier;
//        securityBooking.Consideration = consideration * multiplier;
//        securityTransaction.FaceValue = faceValue;
//        securityTransaction.Consideration = consideration;

//        if (model.Price == 0)
//        {
//            securityBooking.BookValue = faceValue * multiplier;
//            securityTransaction.BookValue = faceValue * multiplier;
//        }

//        else if (model.Price < 100)
//        {
//            securityBooking.BookValue = faceValue - (faceValue - (faceValue * (model.Price.Value / 100))) * multiplier;
//            securityTransaction.BookValue = faceValue - (faceValue - (faceValue * (model.Price.Value / 100))) * multiplier;
//            securityBooking.Discount = faceValue - (faceValue * (model.Price.Value / 100));
//            securityTransaction.Discount = faceValue - (faceValue * (model.Price.Value / 100));
//        }

//        else if (model.Price > 100)
//        {
//            securityBooking.BookValue = faceValue + ((faceValue * (model.Price.Value / 100)) - faceValue) * multiplier;
//            securityTransaction.BookValue = faceValue + ((faceValue * (model.Price.Value / 100)) - faceValue) * multiplier;
//            securityBooking.Premium = (faceValue * (model.Price.Value / 100)) - faceValue;
//            securityTransaction.Premium = (faceValue * (model.Price.Value / 100)) - faceValue;
//        }
//    }
//    else
//    {
//        securityBooking.FaceValue -= faceValue;
//        securityBooking.Position -= faceValue;
//        securityBooking.Consideration -= consideration;
//    }

//    securityBooking.Discount_Premium = calc.DiscountPremiumAmount;
//    securityBooking.Price = model.Price.Value;
//    securityBooking.DirtyPrice = model.DirtyPrice.Value;
//    securityBooking.AccruedInterest = model.AccruedInterest.Value;
//    securityBooking.WeightedAverage = model.Price.Value;
//    securityBooking.SettlementStatus = securityTransaction.SettlementStatus;
//    securityTransaction.Discount_Premium = calc.DiscountPremiumAmount;
//}
*/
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

//call charge engine to fetch charges and commission
//var (fmdqAccount, commissionAccount) = await FetchChargesAndCommissionParallel(product.FmdqCharge.Value, product.Commsission, token);

//string custodyChargeAccount = string.Empty;

//if (request.TakeCustodyCharge && product.CustodyCharge != null)
//{
//    custodyChargeAccount = await FetchCustodyChargeLedger(product.CustodyCharge.Value, token);
//}

//string secAndFmdqAccount = await FetchCustodyChargeLedger(product.SecAndFmdqCharge, token);