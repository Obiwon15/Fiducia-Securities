using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices.Models;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices
{
    public partial class PortfolioCategoryService : IPortfolioCategoryService
    {
        private readonly IGenericRepository<PortfolioCategory> _repo;
        private readonly IGenericRepository<PortfolioCategoryRequest> _repoRequest;
        private readonly IPortfolioActivityLogService _activitylogService;
        public PortfolioCategoryService(IGenericRepository<PortfolioCategory> repo, IGenericRepository<PortfolioCategoryRequest> repoRequest, IPortfolioActivityLogService activitylogService)
        {
            _repo = repo;
            _repoRequest = repoRequest;
            _activitylogService = activitylogService;
        }

        public async Task<AppResponse<Guid>> Add(NewPortfolioCategoryModel model, AppUser user)
        {
            if (model.RequestId is not null)
            {
                var existingRequest = await _repoRequest.GetByIdAsync(model.RequestId.Value);
                if (existingRequest?.PortfolioCategoryId is not null)
                    return await Edit(existingRequest.PortfolioCategoryId.Value, model, user);
            }

            if (model.IsDraft)
            {
                var draftresult = await SaveDraftRequest(null, model, RequestType.Create, "Creation", user);

                return new AppResponse<Guid>(draftresult.data.Id, draftresult.message, null);
            }
            var result = await SaveRequest(model, RequestType.Create, "Create", user);

            return new AppResponse<Guid>(result.data.Id, result.message, null);
        }

        public async Task<AppResponse<Guid>> Edit(Guid productId, NewPortfolioCategoryModel model, AppUser user)
        {
            var portfolioCategory = await _repo.GetByIdAsync(productId);
            if (portfolioCategory is not null)
            {
                if (model.IsDraft)
                {
                    var draftresult = await SaveDraftRequest(productId, model, RequestType.Modify, "Modification", user);

                    return new AppResponse<Guid>(draftresult.data.Id, draftresult.message, null);
                }
                var result = await SaveEditRequest(portfolioCategory, model, RequestType.Modify, "Modification", user);

                return new AppResponse<Guid>(result.data.Id, result.message, null);
            }

            var portfolioCategoryRequest = await _repoRequest.GetByIdAsync(productId);
            if (portfolioCategoryRequest is null || portfolioCategoryRequest.PortfolioCategoryId is not null)
                throw new ValidationException("Portfolio not found");

            model.RequestId = portfolioCategoryRequest.Id;

            if (model.IsDraft)
            {
                var draftResult = await SaveDraftRequest(null, model, RequestType.Create, "Creation", user);
                return new AppResponse<Guid>(draftResult.data.Id, draftResult.message, null);
            }

            var createResult = await SaveRequest(model, RequestType.Create, "Create", user);
            return new AppResponse<Guid>(createResult.data.Id, createResult.message, null);
        }




        private async Task<(bool status, string message, PortfolioCategoryRequest data)> SaveDraftRequest(Guid? portfolioCategoryId, NewPortfolioCategoryModel model, RequestType requestType, string actiontype, AppUser user)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

            PortfolioCategoryRequest request = await GetOrCreateProductRequest(model);
            request.PortfolioCategoryId = portfolioCategoryId;
            PortfolioMappercs.RequestMapping(model, requestType, actiontype, user, options, request);

            if (model.RequestId is null)
                await _repoRequest.AddAsync(request);
            else
                await _repoRequest.UpdateAsync(request);

            return (true, "Request saved as draft", request);
        }

        private async Task<PortfolioCategoryRequest> GetOrCreateProductRequest(NewPortfolioCategoryModel model)
        {
            PortfolioCategoryRequest request = null;
            if (model.RequestId is null)
            {
                request = new PortfolioCategoryRequest();
            }
            else
            {
                request = await _repoRequest.GetByIdAsync(model.RequestId.Value);
                if (request is null)
                    throw new ValidationException("Request not found");
            }

            return request;
        }


        private async Task<(bool status, string message, PortfolioCategoryRequest data)> SaveRequest(NewPortfolioCategoryModel model, RequestType requestType, string actiontype, AppUser user)
        {

            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            PortfolioCategoryRequest request = await GetOrCreateProductRequest(model);

            PortfolioMappercs.RequestMapping(model, requestType, actiontype, user, options, request);
            request.RequestStatus = RequestStatus.InReview;
            var description = "";

            await VerifyName(new() { Category = model.Category, Sub_Category = model.Sub_Category });

            PortfolioCategory portfolioCategory = new();
            portfolioCategory.MaptoCategory(model);


            if (request.Id == Guid.Empty)
                await _repoRequest.AddAsync(request);
            else
                await _repoRequest.UpdateAsync(request);

            description = $"Product {actiontype} submitted for {model.Category.ToString()} by {user.FullName}";



            if (user.Is_Super.ToLower() == "true")
            {
                PortfolioMappercs.RequestApprovalMapping(user, request);
                portfolioCategory.State = ProductState.Active;
                description = $"Portfolio created and approved for {portfolioCategory.Category.ToString()} by {user.FullName}";

                portfolioCategory.PortfolioRequestId = request.Id;

                portfolioCategory.Created_By = request.Created_By;
                portfolioCategory.Created_By_Id = user.UserId;
                portfolioCategory.Created_By_Branch = request.Created_By_Branch;
                portfolioCategory.Created_By_BranchName = request.Created_By_BranchName;
                

                portfolioCategory.ApprovedOn = DateTime.UtcNow;
                portfolioCategory.Approved_By = user.FullName;
                portfolioCategory.Approved_By_Id = user.UserId;
                portfolioCategory.Approved_By_Branch_Id = user.BranchCode;


                await _repo.AddAsync(portfolioCategory);

                request.PortfolioCategoryId = portfolioCategory.Id;
                request.RequestStatus = RequestStatus.Approved;
                _repoRequest.ClearChanges();
                await _repoRequest.UpdateAsync(request);
                await _activitylogService.AddLog(new() { Description = description, PortfolioCategoryId = portfolioCategory.Id, PortfolioCategoryRequestId = request.Id, InitiatorName = request.Created_By, InitiatorId = request.Created_By_Id });
            }
            else
            {
                request.MetaInfo = JsonSerializer.Serialize<NewPortfolioCategoryModel>(model, options);
                request.RequestStatus = RequestStatus.InReview;
                portfolioCategory.State = ProductState.Pending;
                description = $"Portfolio creation request submitted for {portfolioCategory.Category.ToString()} by {user.FullName}";
                await _activitylogService.AddLog(new() { Description = description, PortfolioCategoryId = null, PortfolioCategoryRequestId = request.Id, InitiatorName = request.Created_By, InitiatorId = request.Created_By_Id });
            }

            return (true, "Request saved", request);
        }




        private async Task<(bool status, string message, PortfolioCategoryRequest data)> SaveEditRequest(PortfolioCategory portfolio, NewPortfolioCategoryModel model, RequestType requestType, string actiontype, AppUser user)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            PortfolioCategoryRequest request = await GetOrCreateProductRequest(model);

            PortfolioMappercs.RequestMapping(model, requestType, actiontype, user, options, request);
            request.RequestStatus = RequestStatus.InReview;

            var description = "";

            await VerifyName(new() { Category = model.Category, Sub_Category = model.Sub_Category, Id = portfolio.Id });
            portfolio.MaptoCategory(model);

            // product.Id = productId;
            if (request.Id == Guid.Empty)
                await _repoRequest.AddAsync(request);
            else
                await _repoRequest.UpdateAsync(request);


            if (user.Is_Super.ToLower() == "true")
            {
                PortfolioMappercs.RequestApprovalMapping(user, request);
                portfolio.State = ProductState.Active;
                description = $"Portfolio update approved for {portfolio.Category.ToString()} by {user.FullName}";

                await _repoRequest.UpdateAsync(request);
                portfolio.PortfolioRequestId = request.Id;

                await _repo.UpdateAsync(portfolio);
                request.PortfolioCategoryId = portfolio.Id;
                await _activitylogService.AddLog(new() { Description = description, PortfolioCategoryId = portfolio.Id, PortfolioCategoryRequestId = request.Id, InitiatorName = request.Created_By, InitiatorId = request.Created_By_Id });
            }
            else
            {
                request.MetaInfo = JsonSerializer.Serialize<NewPortfolioCategoryModel>(model, options);
                request.RequestStatus = RequestStatus.InReview;
                portfolio.State = ProductState.Pending;
                description = $"Portfolio {actiontype} submitted for {model.Category.ToString()} by {user.FullName}";
                await _repoRequest.UpdateAsync(request);
                await _activitylogService.AddLog(new() { Description = description, PortfolioCategoryId = portfolio.Id, PortfolioCategoryRequestId = request.Id, InitiatorName = request.Created_By, InitiatorId = request.Created_By_Id });
            }

            return (true, "Request saved", request);
        }





        public async Task<AppResponse<bool>> VerifyName(VerifyPortfolioCategoryModel model)
        {
            bool isThirdParty = model.Category == Portfolio_Type_Category.ThirdPartySoloTrade
                        || model.Category == Portfolio_Type_Category.ThirdPartySettlement;

            string message = isThirdParty
            ? "This Ledger already exists for this category"
            : "This sub category already exists in this category";

            var records = await _repo.GetAllQueryable(c => c.Category == model.Category && c.Sub_Category == model.Sub_Category);
           
            if (model.Id is not null)
                records = records.Where(c => c.Id != model.Id);

            var record = records.FirstOrDefault();

            if (record is not null)
                throw new ValidationException(message);

            return new AppResponse<bool>(true, "Name is Available");
        }
    }
}
