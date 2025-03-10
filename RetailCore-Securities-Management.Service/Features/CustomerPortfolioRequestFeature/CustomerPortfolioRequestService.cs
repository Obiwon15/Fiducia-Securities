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
using RetailCore_Securities_Management.Infrastructure.Migrations;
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
        public CustomerPortfolioRequestService(IGenericRepository<CustomerPortfolio> customerPortfolioRepository, IGenericRepository<CustomerPortfolioRequest> requestRepo, 
            IGenericRepository<SubAccount> subAccountRepository, IGenericRepository<SubAccountRequest> subRequestRepo)
        {
            _customerPortfolioRepository = customerPortfolioRepository;
            _requestRepo = requestRepo;
            _subAccountRepository = subAccountRepository;
            _subRequestRepo = subRequestRepo;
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

            // Add Audit value for log
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            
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



            // Add Audit value for log
            // Get product details for logging
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            //var productName = "";
            //if (record.ProductId != null)
            //{
            //    var productRecord = await _repoProduct.GetByIdAsync(record.InvestementProductId.Value);
            //    productName = productRecord.ProductName;
            //}
            //string auditLogJson = JsonSerializer.Serialize<AuditLogDTO>(new AuditLogDTO
            //{
            //    productId = record.ProductId == null ? "" : record.ProductId.ToString(),
            //    productName = productName,
            //    productType = record.ProductType == null ? "" : record.ProductType.ToString(),
            //    investmentProductRequest = record,
            //    prevInvestmentProductRequest = oldRecordValue,
            //}, options);

            return new AppResponse<bool>(true, $"Customer Portfolio {record.RequestType.ToString()} approved", null);
        }

        //public async Task<AppResponse<bool>> ApproveSubAccount(ApproveSubAccountModel model, AppUser user)
        //{
        //    var subAccount = await _subAccountRepository.GetBy(c => c.CustomerPortfolioId == model.CustomerPortfolioId && c.Id == model.SubAccountId);

        //    if (subAccount == null)
        //        return new AppResponse<bool>(false, "SubAccount not found");

        //    if (subAccount.Status == RequestStatus.Approved || subAccount.Status == RequestStatus.InIssue)
        //        return new AppResponse<bool>(true, "SubAccount is already in issue or approved");

        //    subAccount.Status = RequestStatus.Approved;
        //    subAccount.ApprovedOn = DateTime.UtcNow;
        //    subAccount.Approved_By = user.FullName;
        //    subAccount.Approved_By_Id = user.UserId;
        //    subAccount.Approved_By_BranchName = user.BranchName;
        //    subAccount.Created_By_Branch = user.Branch;


        //    await _subAccountRepository.UpdateAsync(subAccount);

        //    return new AppResponse<bool>(true, "SubAccount approved successfully");
        //}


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

            //await _activitylogService.AddLog(new() { Description = rejectmsg, PortfolioCategoryId = rejectrecord?.PortfolioCategoryId, PortfolioCategoryRequestId = rejectrecord.Id });

            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var customerName = $"";
            if (rejectrecord.CustomerPortfolioId != null)
            {
                var custRecord = await _customerPortfolioRepository.GetByIdAsync(rejectrecord.CustomerPortfolioId.Value);
                customerName = custRecord.FirstName + " " + custRecord.LastName;
            }
           

            return new AppResponse<bool>(true, $"Customer Portfolio {rejectrecord.RequestType.ToString()} rejected", null);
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
            //await _activitylogService.AddLog(new() { Description = description, PortfolioCategoryId = portfolioCategory.Id, PortfolioCategoryRequestId = request.Id });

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
            //await _activitylogService.AddLog(new() { Description = description, PortfolioCategoryId = portfolioCategory.Id, PortfolioCategoryRequestId = request.Id });

        }

        //private async Task ApproveCreation(CustomerPortfolioRequest request, AppUser user)
        //{
        //    var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        //    var model = JsonSerializer.Deserialize<CustomerPortfolioModel>(request.MetaInfo, options);
        //    if (model.IsSubAccount == true)
        //    {
        //        CustomerPortfolio subAccount = new();
        //        subAccount.MaptoSubAccount(model);

        //        //customerPortfolio.State = ProductState.Active;
        //        var description = $"Sub Account created and approved for {subAccount.SubName} by {user.FullName}";

        //        subAccount.ApprovedOn = DateTime.UtcNow;
        //        subAccount.Approved_By = user.FullName;
        //        subAccount.Approved_By_Branch_Id = user.UserId;
        //        subAccount.Approved_By_Branch_Id = user.BranchCode;
        //        subAccount.Approved_By_Id = user.UserId;
        //        subAccount.RequestId = request.RequestId;

        //        await _customerPortfolioRepository.AddAsync(subAccount);

        //        request.CustomerPortfolioId = subAccount.Id;
        //        request.RequestStatus = RequestStatus.Approved;

        //        await _requestRepo.UpdateAsync(request);

        //        //await _activitylogService.AddLog(new() { Description = description, PortfolioCategoryId = portfolioCategory.Id, PortfolioCategoryRequestId = request.Id });


        //    }
        //    else 
        //    {
        //        CustomerPortfolio customerPortfolio = new();
        //        customerPortfolio.MaptoCustomerPortfolio(model);

        //        //customerPortfolio.State = ProductState.Active;
        //        var description = $"Customer Portfolio created and approved for {customerPortfolio.FirstName} {customerPortfolio.LastName} by {user.FullName}";

        //        customerPortfolio.ApprovedOn = DateTime.UtcNow;
        //        customerPortfolio.Approved_By = user.FullName;
        //        customerPortfolio.Approved_By_Branch_Id = user.UserId;
        //        customerPortfolio.Approved_By_Branch_Id = user.BranchCode;
        //        customerPortfolio.Approved_By_Id = user.UserId;
        //        customerPortfolio.RequestId = request.RequestId;

        //        await _customerPortfolioRepository.AddAsync(customerPortfolio);

        //        request.CustomerPortfolioId = customerPortfolio.Id;
        //        request.RequestStatus = RequestStatus.Approved;

        //        await _requestRepo.UpdateAsync(request);

        //        //await _activitylogService.AddLog(new() { Description = description, PortfolioCategoryId = portfolioCategory.Id, PortfolioCategoryRequestId = request.Id });

        //    }



        //}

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

            }
            else
            {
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
                customerPortfolio.PortfolioCode= await GeneratePortfolioCode(customerPortfolio.FirstName, customerPortfolio.LastName);

                await _customerPortfolioRepository.AddAsync(customerPortfolio);

                request.CustomerPortfolioId = customerPortfolio.Id;
                request.RequestStatus = RequestStatus.Approved;

                await _requestRepo.UpdateAsync(request);
            }
        }


        //private async Task ApproveSubAccountCreation(SubAccountRequest request, AppUser user)
        //{
        //    var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        //    var model = JsonSerializer.Deserialize<SubAccountModel>(request.MetaInfo, options);


        //    SubAccount subaccount = new();
        //    subaccount.MaptoSubAccount(model);

        //    //customerPortfolio.State = ProductState.Active;
        //    var description = $"Sub Account created and approved for {subaccount.Name} by {user.FullName}";

        //    subaccount.ApprovedOn = DateTime.UtcNow;
        //    subaccount.Approved_By = user.FullName;
        //    subaccount.Approved_By_Branch_Id = user.UserId;
        //    subaccount.Approved_By_Branch_Id = user.BranchCode;
        //    subaccount.Approved_By_Id = user.UserId;
        //    subaccount.RequestId = request.RequestId;

        //    await _subAccountRepository.AddAsync(subaccount);

        //    request.CustomerPortfolioId = subaccount.CustomerPortfolioId;
        //    request.RequestStatus = RequestStatus.Approved;

        //    await _subRequestRepo.UpdateAsync(request);

        //    //await _activitylogService.AddLog(new() { Description = description, PortfolioCategoryId = portfolioCategory.Id, PortfolioCategoryRequestId = request.Id });

        //}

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


            //await _activitylogService.AddLog(new() { Description = description, PortfolioCategoryId = portfoliocategory.Id, PortfolioCategoryRequestId = request.Id });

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

        private async Task<string> GeneratePortfolioCode(string firstName, string lastName)
        {
            int count = await _customerPortfolioRepository.Count(c => true); // Count all entries in the CustomerPortfolio table
            string portfolioId = $"{firstName.Substring(0, 3).ToUpper()}{lastName.Substring(0, 3).ToUpper()}{count + 1:D4}";
            return portfolioId;
        }
    }
}
