using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature.Model;
using RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices.Models;
using RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices;
using RetailCore_Securities_Management.Service.Features.ProductFeature.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using RetailCore_Securities_Management.Domain.Common;
using System.ComponentModel.DataAnnotations;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioRequestFeature;
using RetailCore_Securities_Management.Infrastructure.Migrations;

namespace RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature
{
    public partial class CustomerPortfolioService : ICustomerPortfolioService
    {
        private readonly IGenericRepository<CustomerPortfolio> _customerRepo;
        private readonly IGenericRepository<CustomerPortfolioRequest> _repoRequest;
        private readonly IGenericRepository<SubAccount> _repoSubAccount;
        private readonly IGenericRepository<subaccountRequest> _subRequestRepo;

        public CustomerPortfolioService(IGenericRepository<CustomerPortfolio> customerRepo, IGenericRepository<CustomerPortfolioRequest> repoRequest, 
            IGenericRepository<SubAccount> repoSubAccount, IGenericRepository<subaccountRequest> subRequestRepo)
        {
            _customerRepo = customerRepo;
            _repoRequest = repoRequest;
            _repoSubAccount = repoSubAccount;
            _subRequestRepo = subRequestRepo;
        }

        public async Task<AppResponse<Guid>> AddCustomerPortfolio(CustomerPortfolioModel model, AppUser user)
        {
            if (model.IsDraft)
            {
                var draftresult = await SaveDraftRequest(null, model, RequestType.Create, "Creation", user);

                return new AppResponse<Guid>(draftresult.data.Id, draftresult.message, null);
            }
            var result = await SaveRequest(model, RequestType.Create, "Create", user);

            return new AppResponse<Guid>(result.data.Id, result.message, null);
        }

        public async Task<AppResponse<Guid>> EditCustomerPortfolio(Guid custprotId, CustomerPortfolioModel model, AppUser user)
        {
            var custportfolio = await _customerRepo.GetByIdAsync(custprotId);
            if (custportfolio is null)
                throw new ValidationException("Portfolio not found");

            if (model.IsDraft)
            {
                var draftresult = await SaveDraftRequest(custprotId, model, RequestType.Modify, "Modification", user);

                return new AppResponse<Guid>(draftresult.data.Id, draftresult.message, null);
            }
            var result = await SaveEditRequest(custportfolio, model, RequestType.Modify, "Modification", user);

            return new AppResponse<Guid>(result.data.Id, result.message, null);
        }

        private async Task<(bool status, string message, CustomerPortfolioRequest data)> SaveDraftRequest(Guid? customerportfolioId, CustomerPortfolioModel model, RequestType requestType, string actiontype, AppUser user)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

            CustomerPortfolioRequest request = await GetOrCreateCustomerPortfolioRequest(model);
            request.CustomerPortfolioId = customerportfolioId;
            CustomerPortfolioMappers.RequestMapping(model, requestType, actiontype, user, options, request);

            // Save sub-accounts as draft
            if (model.IsSubAccount == true)
            {
                SubAccount subAccount = new()
                {
                    CustomerPortfolioId = model.CustomerPortfolioId,
                    Name = model.SubName,
                    Description = model.SubDescription,
                };
                await _repoSubAccount.AddAsync(subAccount);

                //request.MetaInfo = JsonSerializer.Serialize(model, options);
            }

            if (model.RequestId is null)
                await _repoRequest.AddAsync(request);
            else
                await _repoRequest.UpdateAsync(request);

            return (true, "Request saved as draft", request);
        }


        //private async Task<(bool status, string message, CustomerPortfolioRequest data)> SaveDraftRequest(Guid? customerportfolioId, CustomerPortfolioModel model, RequestType requestType, string actiontype, AppUser user)
        //{
        //    var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        //    CustomerPortfolioRequest request = await GetOrCreateCustomerPortfolioRequest(model);
        //    request.CustomerPortfolioId = customerportfolioId;
        //    CustomerPortfolioMappers.RequestMapping(model, requestType, actiontype, user, options, request);

        //    if (model.RequestId is null)
        //        await _repoRequest.AddAsync(request);
        //    else
        //        await _repoRequest.UpdateAsync(request);

        //    return (true, "Request saved as draft", request);
        //}

        private async Task<CustomerPortfolioRequest> GetOrCreateCustomerPortfolioRequest(CustomerPortfolioModel model)
        {
            CustomerPortfolioRequest request = null;
            if (model.RequestId is null)
            {
                request = new CustomerPortfolioRequest();
            }
            else
            {
                request = await _repoRequest.GetByIdAsync(model.RequestId.Value);
                if (request is null)
                    throw new ValidationException("Request not found");
            }

            return request;
        }

        //private async Task<(bool status, string message, CustomerPortfolioRequest data)> SaveRequest(CustomerPortfolioModel model, RequestType requestType, string actiontype, AppUser user)
        //{
        //    var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        //    CustomerPortfolioRequest request = await GetOrCreateCustomerPortfolioRequest(model);

        //    CustomerPortfolioMappers.RequestMapping(model, requestType, actiontype, user, options, request);
        //    request.RequestStatus = RequestStatus.InReview;

        //    await VerifyCustomerName(new() { FirstName = model.FirstName, LastName = model.LastName });

        //    CustomerPortfolio customerportfolio = new();
        //    customerportfolio.MaptoCustomerPortfolio(model);

        //    // Map sub-accounts
        //    if (model.IsSubAccount == true)
        //    {
        //        SubAccount subAccount = new() 
        //        {
        //            CustomerPortfolioId = customerportfolio.Id,
        //            Name = model.SubName,
        //            Description = model.SubDescription,
        //        };
        //        await _repoSubAccount.AddAsync(subAccount);

        //    }

        //    if (request.Id == Guid.Empty)
        //        await _repoRequest.AddAsync(request);
        //    else
        //        await _repoRequest.UpdateAsync(request);

        //    string description = $"Portfolio {actiontype} submitted for {customerportfolio.FirstName} {customerportfolio.LastName} by {user.FullName}";

        //    if (user.Is_Super.ToLower() == "true")
        //    {
        //        CustomerPortfolioMappers.RequestApprovalMapping(user, request);
        //        description = $"Portfolio created and approved for {customerportfolio.FirstName} {customerportfolio.LastName} by {user.FullName}";

        //        customerportfolio.RequestId = request.Id;
        //        customerportfolio.ApprovedOn = DateTime.UtcNow;
        //        customerportfolio.Approved_By = user.FullName;
        //        customerportfolio.Approved_By_Id = user.UserId;
        //        customerportfolio.Approved_By_Branch_Id = user.BranchCode;

        //        await _customerRepo.AddAsync(customerportfolio);

        //        request.CustomerPortfolioId = customerportfolio.Id;
        //        request.RequestStatus = RequestStatus.Approved;
        //        _repoRequest.ClearChanges();
        //        await _repoRequest.UpdateAsync(request);
        //    }
        //    else
        //    {
        //        request.MetaInfo = JsonSerializer.Serialize(model, options);
        //        request.RequestStatus = RequestStatus.InReview;
        //    }

        //    return (true, "Request saved", request);
        //}


        private async Task<(bool status, string message, CustomerPortfolioRequest data)> SaveRequest(CustomerPortfolioModel model, RequestType requestType, string actiontype, AppUser user)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            CustomerPortfolioRequest request = await GetOrCreateCustomerPortfolioRequest(model);

            CustomerPortfolioMappers.RequestMapping(model, requestType, actiontype, user, options, request);
            request.RequestStatus = RequestStatus.InReview;

            //await VerifyCustomerName(new() { FirstName = model.FirstName, LastName = model.LastName });

            CustomerPortfolio customerportfolio = new();
            customerportfolio.MaptoCustomerPortfolio(model);

            if (model.IsSubAccount == true)
            {
                SubAccount subAccount = new()
                {
                    CustomerPortfolioId = customerportfolio.Id,
                    Name = model.SubName,
                    Description = model.SubDescription,
                    Status = RequestStatus.InReview 
                };
                await _repoSubAccount.AddAsync(subAccount);
            }

            if (request.Id == Guid.Empty)
                await _repoRequest.AddAsync(request);
            else
                await _repoRequest.UpdateAsync(request);

            string description = $"Portfolio {actiontype} submitted for {customerportfolio.FirstName} {customerportfolio.LastName} by {user.FullName}";

            if (user.Is_Super.ToLower() == "true")
            {
                CustomerPortfolioMappers.RequestApprovalMapping(user, request);
                description = $"Portfolio created and approved for {customerportfolio.FirstName} {customerportfolio.LastName} by {user.FullName}";

                customerportfolio.RequestId = request.Id;
                customerportfolio.ApprovedOn = DateTime.UtcNow;
                customerportfolio.Approved_By = user.FullName;
                customerportfolio.Approved_By_Id = user.UserId;
                customerportfolio.Approved_By_Branch_Id = user.BranchCode;

                await _customerRepo.AddAsync(customerportfolio);

                request.CustomerPortfolioId = customerportfolio.Id;
                request.RequestStatus = RequestStatus.Approved;
                _repoRequest.ClearChanges();
                await _repoRequest.UpdateAsync(request);
            }
            else
            {
                request.MetaInfo = JsonSerializer.Serialize(model, options);
                request.RequestStatus = RequestStatus.InReview;
            }

            return (true, "Request saved", request);
        }


        private async Task<(bool status, string message, CustomerPortfolioRequest data)> SaveEditRequest(CustomerPortfolio custportfolio, CustomerPortfolioModel model, RequestType requestType, string actiontype, AppUser user)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            CustomerPortfolioRequest request = await GetOrCreateCustomerPortfolioRequest(model);

            CustomerPortfolioMappers.RequestMapping(model, requestType, actiontype, user, options, request);
            request.RequestStatus = RequestStatus.InReview;

            var description = "";

            await VerifyCustomerName(new() { FirstName = model.FirstName, LastName = model.LastName});
            custportfolio.MaptoCustomerPortfolio(model);

            // product.Id = productId;
            if (request.Id == Guid.Empty)
                await _repoRequest.AddAsync(request);
            else
                await _repoRequest.UpdateAsync(request);


            if (user.Is_Super.ToLower() == "true")
            {
                CustomerPortfolioMappers.RequestApprovalMapping(user, request);
                //portfolio.State = ProductState.Active;
                description = $"Portfolio created and approved for {custportfolio.FirstName}{custportfolio.LastName} by {user.FullName}";

                await _repoRequest.UpdateAsync(request);
                custportfolio.RequestId = request.Id;

                await _customerRepo.UpdateAsync(custportfolio);
                request.CustomerPortfolioId = custportfolio.Id;
                //await _activitylogService.AddLog(new() { Description = description, PortfolioCategoryId = portfolio.Id, PortfolioCategoryRequestId = request.Id });
            }
            else
            {
                request.MetaInfo = JsonSerializer.Serialize<CustomerPortfolioModel>(model, options);
                request.RequestStatus = RequestStatus.InReview;
                //portfolio.State = ProductState.Pending;
                description = $"Portfolio {actiontype} submitted for {model.FirstName}{model.LastName} by {user.FullName}";
                await _repoRequest.UpdateAsync(request);
                //await _activitylogService.AddLog(new() { Description = description, PortfolioCategoryId = portfolio.Id, PortfolioCategoryRequestId = request.Id });
            }

            return (true, "Request saved", request);
        }





        public async Task<AppResponse<bool>> VerifyCustomerName(VerifyCustomerPortfolioModel model)
        {
            var records = await _customerRepo.GetAllQueryable(c => c.FirstName == model.FirstName || c.LastName == model.LastName);
            

            if (records != null)
                throw new ValidationException("This customer already has a portfolio");

            return new AppResponse<bool>(true, "Name is Available");
        }
    }
}
