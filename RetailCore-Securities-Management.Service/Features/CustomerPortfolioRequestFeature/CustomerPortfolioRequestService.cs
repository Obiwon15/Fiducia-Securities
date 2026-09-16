using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices.Models;
using RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.ComponentModel.DataAnnotations;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature.Model;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioRequestFeature.Model;
using Azure.Core;

namespace RetailCore_Securities_Management.Service.Features.CustomerPortfolioRequestFeature
{
    public partial class CustomerPortfolioRequestService : ICustomerPortfolioRequestService
    {
        private readonly IGenericRepository<CustomerPortfolio> _customerPortfolioRepository;
        private readonly IGenericRepository<CustomerPortfolioRequest> _requestRepo;
        private readonly IGenericRepository<SubAccount> _subAccountRepository;
        private readonly IGenericRepository<SubAccountRequest> _subRequestRepo;
        private readonly IPortfolioActivityLogService _activitylogService;

        public CustomerPortfolioRequestService(
            IGenericRepository<CustomerPortfolio> customerPortfolioRepository,
            IGenericRepository<CustomerPortfolioRequest> requestRepo,
            IGenericRepository<SubAccount> subAccountRepository,
            IGenericRepository<SubAccountRequest> subRequestRepo,
            IPortfolioActivityLogService activitylogService)
        {
            _customerPortfolioRepository = customerPortfolioRepository;
            _requestRepo = requestRepo;
            _subAccountRepository = subAccountRepository;
            _subRequestRepo = subRequestRepo;
            _activitylogService = activitylogService;
        }


        public async Task<AppResponse<bool>> Delete(Guid requestId, AppUser user)
        {

            var record = await _requestRepo.GetByIdAsync(requestId);
            if (record is null)
                throw new ValidationException("Request with id not found");

            if (record.RequestStatus == RequestStatus.Approved)
                throw new ValidationException("You cant delete a request that has been approved");

            record.Deleted = true;
            record.Deleted_At = DateTime.UtcNow;
            record.Deleted_By_Id = user.UserId;

            await _requestRepo.UpdateAsync(record);

            await _activitylogService.AddLog(new() { Description = $"Customer Portfolio request deleted by {user.FullName}", CustomerPortfolioId = record.CustomerPortfolioId, CustomerPortfolioRequestId = record.Id, InitiatorName = record.Created_By, InitiatorId = record.Created_By_Id });

            return new AppResponse<bool>(true, "Request has been deleted", null);
        }

        public async Task<AppResponse<bool>> ApproveRequest(Guid requestId, AppUser user)
        {
            var record = await _requestRepo.GetByIdAsync(requestId);

            if (record is null)
                throw new ValidationException("Request not found");

            if (record.RequestStatus == RequestStatus.Draft)
                throw new ValidationException("You cannot approve a request in draft");

            if (record.RequestStatus == RequestStatus.Approved || record.RequestStatus == RequestStatus.InIssue)
                throw new ValidationException($"This request has already been {Approvemsg(record.RequestStatus)}");

            var oldRecordValue = record;

            CustomerPortfolioMappers.RequestApprovalMapping(user, record);
            record.Updated_At = DateTime.UtcNow;



            switch (record.RequestType)
            {
                case RequestType.Create:
                    await ApproveCreation(record, user);
                    break;
                case RequestType.Modify:
                    await ApproveModification(record, user);
                    break;

            }

            return new AppResponse<bool>(true, $"Customer Portfolio {record.RequestType} approved", null);
        }

        public async Task<AppResponse<bool>> RejectRequest(Guid requestId, AppUser user, RejectRequestModel model)
        {

            var rejectrecord = await _requestRepo.GetByIdAsync(requestId);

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
                rejectmsg = $"Customer Portfolio creation rejected by {user.FullName} {routemsg}";

            if (rejectrecord.RequestType == RequestType.Modify)
                rejectmsg = $"Customer Portfolio modification rejected by {user.FullName} {routemsg}";



            rejectrecord.LastComment = rejectmsg;
            await _requestRepo.UpdateAsync(rejectrecord);

            await _activitylogService.AddLog(new() { Description = rejectmsg, CustomerPortfolioId = rejectrecord.CustomerPortfolioId, CustomerPortfolioRequestId = rejectrecord.Id, InitiatorName = rejectrecord.Created_By, InitiatorId = rejectrecord.Created_By_Id });

            return new AppResponse<bool>(true, $"Customer Portfolio {rejectrecord.RequestType} rejected", null);
        }


        private async Task ApproveDeactivation(CustomerPortfolioRequest request, AppUser user)
        {
            var metaInfo = JsonSerializer.Deserialize<DeactivationCustomerPortfolioRequestModel>(request.MetaInfo);
            var portfolioCustomer = await _customerPortfolioRepository.GetByIdAsync(metaInfo.CustomerPortfolioId);
            if (portfolioCustomer is null)
                throw new ValidationException("customer portfolio not found");


            var description = "";
            //portfolioCategory.State = ProductState.Inactive;
            description = $"{portfolioCustomer.FirstName} {portfolioCustomer.LastName} portfolio deactivation approved  by {user.FullName}";

            await _requestRepo.UpdateAsync(request);
            await _customerPortfolioRepository.UpdateAsync(portfolioCustomer);
            await _activitylogService.AddLog(new() { Description = description, CustomerPortfolioId = portfolioCustomer.Id, CustomerPortfolioRequestId = request.Id, InitiatorName = request.Created_By, InitiatorId = request.Created_By_Id });
        }

        private async Task ApproveReactivation(CustomerPortfolioRequest request, AppUser user)
        {
            if (request.CustomerPortfolioId is null)
                throw new ValidationException("No customer portfolio attached to this request");

            var custp = await _customerPortfolioRepository.GetByIdAsync(request.CustomerPortfolioId.Value);
            if (custp is null)
                throw new ValidationException("customer portfolio not found");


            var description = "";
            //portfolioCategory.State = ProductState.Active;
            description = $"{custp.FirstName} {custp.LastName} portfolio deactivation approved  by {user.FullName}";

            await _requestRepo.UpdateAsync(request);
            await _customerPortfolioRepository.UpdateAsync(custp);
            await _activitylogService.AddLog(new() { Description = description, CustomerPortfolioId = custp.Id, CustomerPortfolioRequestId = request.Id, InitiatorName = request.Created_By, InitiatorId = request.Created_By_Id });
        }

        private async Task ApproveCreation(CustomerPortfolioRequest request, AppUser user)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var model = JsonSerializer.Deserialize<CustomerPortfolioModel>(request.MetaInfo, options);

            if (model.IsSubAccount == true)
            {
                //if ( model.SubAccountId == Guid.Empty)
                //{
                //    throw new ArgumentException("SubAccountId is required for sub-account approval.");
                //}

                // Retrieve the existing SubAccount by ID
                var parentAccount = await _customerPortfolioRepository.GetByIdAsync(model.Id);

                if (parentAccount == null)
                {
                    throw new ValidationException($"Customer portfolio not found.");
                }
                var subAccountExists = await _subAccountRepository.GetBy(s => s.Name.ToLower().Trim() == model.SubName.ToLower().Trim() && s.CustomerPortfolioId == parentAccount.Id);

                if (subAccountExists is not null)
                {
                    throw new ValidationException($"A sub-account with the name '{model.SubName}' already exists.");
                }
                // Update SubAccount approval details
                var subAccount = new SubAccount() 
                { 
                    Name = model.SubName, 
                    Description = model.SubDescription
                };
                subAccount.ApprovedOn = DateTime.UtcNow;
                subAccount.Approved_By = user.FullName;
                subAccount.Approved_By_Branch_Id = user.BranchCode;
                subAccount.Approved_By_Id = user.UserId;
                //subAccount.Status = RequestStatus.Approved;
                subAccount.RequestId = request.RequestId;
                subAccount.CustomerPortfolioId = parentAccount.Id;

                // Save changes
                await _subAccountRepository.AddAsync(subAccount);

                //var customerPortfolio = new CustomerPortfolio();
                //customerPortfolio.MaptoSubAccount(model);

                //// Update customer portfolio approval details
                //customerPortfolio.ApprovedOn = DateTime.UtcNow;
                //customerPortfolio.Approved_By = user.FullName;
                //customerPortfolio.Approved_By_Branch_Id = user.BranchCode;
                //customerPortfolio.Approved_By_Id = user.UserId;
                //customerPortfolio.RequestId = request.RequestId;

                //await _customerPortfolioRepository.AddAsync(customerPortfolio);

                request.CustomerPortfolioId = model.Id;
                request.RequestStatus = RequestStatus.Approved;

                await _requestRepo.UpdateAsync(request);

                await _activitylogService.AddLog(new() { Description = $"Sub-account creation approved by {user.FullName}", CustomerPortfolioId = model.Id, CustomerPortfolioRequestId = request.Id, InitiatorName = request.Created_By, InitiatorId = request.Created_By_Id });

            }
            else
            {
                // Duplicate guard — a portfolio must not already exist for this account number / BVN.
                var existingPortfolio = await _customerPortfolioRepository.GetBy(x => x.AccountNumber == model.AccountNumber || x.CustomerBVN == model.CustomerBVN);

                if (existingPortfolio is not null)
                    throw new ValidationException("A portfolio has already been approved for this customer.");

                // Build the NEW portfolio from the approved request. (The previous code reused the
                // duplicate-check variable, which is null on the happy path — so mapping onto it threw
                // "customer portfolio cannot be null" and no portfolio could ever be approved.)
                var customerPortfolio = new CustomerPortfolio();
                customerPortfolio.MaptoCustomerPortfolio(model);

                // Update customer portfolio approval details
                customerPortfolio.Created_By = request.Created_By;
                customerPortfolio.Created_By_Branch = request.Created_By_Branch;
                customerPortfolio.Created_By_BranchName = request.Created_By_BranchName;
                customerPortfolio.Created_By_Id = request.Created_By_Id;
                customerPortfolio.ApprovedOn = DateTime.UtcNow;
                customerPortfolio.Approved_By = user.FullName;
                customerPortfolio.Approved_By_Branch_Id = user.BranchCode;
                customerPortfolio.Approved_By_Id = user.UserId;
                customerPortfolio.RequestId = request.RequestId;
                customerPortfolio.PortfolioCode= await GeneratePortfolioCode(customerPortfolio);

                await _customerPortfolioRepository.AddAsync(customerPortfolio);

                request.CustomerPortfolioId = customerPortfolio.Id;
                request.RequestStatus = RequestStatus.Approved;

                await _requestRepo.UpdateAsync(request);

                await _activitylogService.AddLog(new() { Description = $"Customer Portfolio creation approved by {user.FullName}", CustomerPortfolioId = customerPortfolio.Id, CustomerPortfolioRequestId = request.Id, InitiatorName = request.Created_By, InitiatorId = request.Created_By_Id });
            }
        }

        private async Task ApproveModification(CustomerPortfolioRequest request, AppUser user)
        {

            if (request.CustomerPortfolioId is null)
                throw new ValidationException("No customer portfolio attached to this request");

            var customerportfolio = await _customerPortfolioRepository.GetByIdAsync(request.CustomerPortfolioId.Value);
            if (customerportfolio is null)
                throw new ValidationException("customer portfolio not found");

            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

            var model = JsonSerializer.Deserialize<CustomerPortfolioModel>(request.MetaInfo, options);

            customerportfolio.MaptoCustomerPortfolio(model);

            var description = "";
            description = $"{customerportfolio.FirstName} {customerportfolio.LastName} portfolio modification approved  by {user.FullName}";
            request.LastComment = description;
            request.RequestStatus = RequestStatus.Approved;

            await _customerPortfolioRepository.UpdateAsync(customerportfolio);
            await _requestRepo.UpdateAsync(request);

            await _activitylogService.AddLog(new() { Description = description, CustomerPortfolioId = customerportfolio.Id, CustomerPortfolioRequestId = request.Id, InitiatorName = request.Created_By, InitiatorId = request.Created_By_Id });
        }

        //private async Task ApproveSubAccountModification(SubAccountRequest request, AppUser user)
        //{

        //    if (request.CustomerPortfolioId is null)
        //        throw new ValidationException("No Sub Account attached to this request");

        //    var subaccount = await _subAccountRepository.GetByIdAsync(request.CustomerPortfolioId.Value);
        //    if (subaccount is null)
        //        throw new ValidationException("Sub Account not found");

        //    var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        //    var model = JsonSerializer.Deserialize<SubAccountModel>(request.MetaInfo, options);

        //    subaccount.MaptoSubAccount(model);

        //    var description = "";
        //    description = $"{subaccount.Name} sub account modification approved  by {user.FullName}";
        //    request.LastComment = description;
        //    request.RequestStatus = RequestStatus.Approved;

        //    await _subAccountRepository.UpdateAsync(subaccount);
        //    await _subRequestRepo.UpdateAsync(request);


        //    //await _activitylogService.AddLog(new() { Description = description, PortfolioCategoryId = portfoliocategory.Id, PortfolioCategoryRequestId = request.Id });

        //}
        private static string Approvemsg(RequestStatus status)
        {
            if (status == RequestStatus.InIssue)
                return "Rejected";
            if (status == RequestStatus.Approved)
                return "Approved";

            return "";
        }

        private async Task<string> GeneratePortfolioCode(CustomerPortfolio customer)
        {
            int count = await _customerPortfolioRepository.Count(c => true); // Count all entries

            string prefix;

            if (!string.IsNullOrWhiteSpace(customer.FirstName) && !string.IsNullOrWhiteSpace(customer.LastName))
            {
                prefix = $"{customer.FirstName.Substring(0, 3).ToUpper()}{customer.LastName.Substring(0, 3).ToUpper()}";
            }
            else if (!string.IsNullOrWhiteSpace(customer.AccountName))
            {
                // Use first 6 characters of account name if first/last names are missing
                prefix = customer.AccountName.Replace(" ", "").Substring(0, Math.Min(6, customer.AccountName.Length)).ToUpper();
            }
            else
            {
                prefix = "CUS"; // Default fallback
            }

            string portfolioId = $"{prefix}{count + 1:D4}";
            return portfolioId;
        }

        //private async Task<string> GeneratePortfolioCode(string firstName, string lastName)
        //{
        //    int count = await _customerPortfolioRepository.Count(c => true); // Count all entries in the CustomerPortfolio table
        //    string portfolioId = $"{firstName.Substring(0, 3).ToUpper()}{lastName.Substring(0, 3).ToUpper()}{count + 1:D4}";
        //    return portfolioId;
        //}

        /// <summary>
        /// Authorizer approves a pending sub-account creation request.
        /// The SubAccount entity is created here — not at submission time.
        /// The selected AccountNumber is bound as the default trading account.
        /// </summary>
        public async Task<AppResponse<bool>> ApproveSubAccountRequest(Guid requestId, AppUser user)
        {
            var record = await _subRequestRepo.GetByIdAsync(requestId);

            if (record is null)
                throw new ValidationException("Sub-account request not found");

            if (record.RequestStatus == RequestStatus.Draft)
                throw new ValidationException("You cannot approve a request in draft status");

            if (record.RequestStatus == RequestStatus.Approved)
                throw new ValidationException("This sub-account request has already been approved");

            if (record.RequestStatus == RequestStatus.InIssue)
                throw new ValidationException("This sub-account request has already been rejected");

            // Ensure the parent portfolio still exists
            if (record.CustomerPortfolioId is null)
                throw new ValidationException("No parent portfolio is linked to this request");

            var parentPortfolio = await _customerPortfolioRepository.GetByIdAsync(record.CustomerPortfolioId.Value);
            if (parentPortfolio is null)
                throw new ValidationException("Parent customer portfolio not found");

            // Deserialise the original submission payload from MetaInfo
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var model = JsonSerializer.Deserialize<AddSubAccountModel>(record.MetaInfo, options);

            if (model is null)
                throw new ValidationException("Request payload is invalid or corrupted");

            // Race-condition guard: re-check for a duplicate name under the same portfolio
            var subAccountExists = await _subAccountRepository.GetBy(s =>
                s.Name.ToLower().Trim() == model.Name.ToLower().Trim() &&
                s.CustomerPortfolioId == parentPortfolio.Id);

            if (subAccountExists is not null)
                throw new ValidationException($"A sub-account with the name '{model.Name}' already exists under this portfolio");

            // Build the SubAccount entity and bind the AccountNumber as the default trading account
            var subAccount = CustomerPortfolioMappers.BuildSubAccount(model, record.RequestId);
            subAccount.CustomerPortfolioId = parentPortfolio.Id;
            subAccount.Created_By = record.Created_By;
            subAccount.Created_By_Id = record.Created_By_Id;
            subAccount.Created_By_Branch = record.Created_By_Branch;
            subAccount.Created_By_BranchName = record.Created_By_BranchName;
            subAccount.ApprovedOn = DateTime.UtcNow;
            subAccount.Approved_By = user.FullName;
            subAccount.Approved_By_Id = user.UserId;
            subAccount.Approved_By_Branch_Id = user.BranchCode;
            subAccount.Approved_By_BranchName = user.BranchName;

            await _subAccountRepository.AddAsync(subAccount);

            // Mark the request as approved
            record.RequestStatus = RequestStatus.Approved;
            record.Approved_By = user.FullName;
            record.Approved_By_Id = user.UserId;
            record.Approved_By_Branch_Id = user.BranchCode;
            record.Approved_By_BranchName = user.BranchName;
            record.ApprovedOn = DateTime.UtcNow;
            record.LastComment = $"Sub-account '{model.Name}' creation approved by {user.FullName}";
            record.Updated_At = DateTime.UtcNow;

            await _subRequestRepo.UpdateAsync(record);

            await _activitylogService.AddLog(new()
            {
                Description = $"Sub-account '{subAccount.Name}' created and set Active. Account Number {subAccount.AccountNumber} linked as default trading account. Approved by {user.FullName}.",
                CustomerPortfolioId = parentPortfolio.Id,
                CustomerPortfolioRequestId = null,
                InitiatorName = record.Created_By,
                InitiatorId = record.Created_By_Id
            });

            return new AppResponse<bool>(true, $"Sub-account '{subAccount.Name}' approved and activated successfully", null);
        }

        /// <summary>
        /// Authorizer rejects a pending sub-account creation request.
        /// No SubAccount entity is created; the request is marked as rejected with audit notes.
        /// </summary>
        public async Task<AppResponse<bool>> RejectSubAccountRequest(Guid requestId, AppUser user, RejectRequestModel model)
        {
            var record = await _subRequestRepo.GetByIdAsync(requestId);

            if (record is null)
                throw new ValidationException("Sub-account request not found");

            if (record.RequestStatus == RequestStatus.Draft)
                throw new ValidationException("You cannot reject a request in draft status");

            if (record.RequestStatus == RequestStatus.Approved)
                throw new ValidationException("This sub-account request has already been approved");

            if (record.RequestStatus == RequestStatus.InIssue)
                throw new ValidationException("This sub-account request has already been rejected");

            var routemsg = "";

            record.RequestStatus = RequestStatus.InIssue;
            record.Reason = model.Reason;
            record.RecentlyUpdated = true;
            record.RecentlyUpdatedMeta = model.RecentlyUpdatedMeta;
            record.Approved_By = user.FullName;
            record.Approved_By_Id = user.UserId;
            record.Approved_By_Branch_Id = user.BranchCode;
            record.Updated_At = DateTime.UtcNow;

            // Support optional routing back to another initiator
            if (model?.RouteTo?.UserId != null)
            {
                record.InitiatorId = model.RouteTo.UserId.Value;
                record.InitiatorName = model.RouteTo.FullName ?? "";
                record.Updated_At = DateTime.UtcNow;
                routemsg = $" and routed to {model.RouteTo.FullName}";
            }

            var rejectMsg = $"Sub-account creation request rejected by {user.FullName}{routemsg}. Reason: {model.Reason}";
            record.LastComment = rejectMsg;

            await _subRequestRepo.UpdateAsync(record);

            await _activitylogService.AddLog(new()
            {
                Description = rejectMsg,
                CustomerPortfolioId = record.CustomerPortfolioId,
                CustomerPortfolioRequestId = null,
                InitiatorName = record.Created_By,
                InitiatorId = record.Created_By_Id
            });

            return new AppResponse<bool>(true, "Sub-account request rejected", null);
        }
    }
}
