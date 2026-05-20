using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.CustomerTradeGLMappingFeature.Models;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace RetailCore_Securities_Management.Service.Features.CustomerTradeGLMappingFeature
{
    public partial class CustomerTradeGLMappingService : ICustomerTradeGLMappingService
    {
        private readonly IGenericRepository<CustomerTradeGLMapping> _repo;
        private readonly IGenericRepository<CustomerTradeGLMappingRequest> _repoRequest;
        private readonly IGenericRepository<SubPortfolio> _subPortfolioRepo;
        private readonly ISecurityActivityLogService _activitylogService;

        public CustomerTradeGLMappingService(
            IGenericRepository<CustomerTradeGLMapping> repo,
            IGenericRepository<CustomerTradeGLMappingRequest> repoRequest,
            IGenericRepository<SubPortfolio> subPortfolioRepo,
            ISecurityActivityLogService activitylogService)
        {
            _repo = repo;
            _repoRequest = repoRequest;
            _subPortfolioRepo = subPortfolioRepo;
            _activitylogService = activitylogService;
        }

        public async Task<AppResponse<Guid>> Add(NewCustomerTradeGLMappingModel model, AppUser user)
        {
            await ValidateCustomerSubPortfolio(model.SubPortfolioId);

            if (model.IsDraft)
            {
                var draftResult = await SaveDraftRequest(null, model, RequestType.Create, "Creation", user);
                return new AppResponse<Guid>(draftResult.data.Id, draftResult.message, null);
            }

            var result = await SaveRequest(model, RequestType.Create, "Create", user);
            return new AppResponse<Guid>(result.data.Id, result.message, null);
        }

        public async Task<AppResponse<Guid>> Edit(Guid mappingId, NewCustomerTradeGLMappingModel model, AppUser user)
        {
            await ValidateCustomerSubPortfolio(model.SubPortfolioId);

            var mapping = await _repo.GetByIdAsync(mappingId);
            if (mapping is null)
                throw new ValidationException("Customer Trade GL Mapping not found");

            if (model.IsDraft)
            {
                var draftResult = await SaveDraftRequest(mappingId, model, RequestType.Modify, "Modification", user);
                return new AppResponse<Guid>(draftResult.data.Id, draftResult.message, null);
            }

            var result = await SaveEditRequest(mapping, model, RequestType.Modify, "Modification", user);
            return new AppResponse<Guid>(result.data.Id, result.message, null);
        }

        public async Task<AppResponse<bool>> VerifyDuplicate(VerifyCustomerTradeGLMappingModel model)
        {
            var records = await _repo.GetAllQueryable(
                c => c.SubPortfolioId == model.SubPortfolioId
                  && c.SecurityCategory == model.SecurityCategory);

            if (model.Id is not null)
                records = records.Where(c => c.Id != model.Id);

            if (records.Any())
                throw new ValidationException("A mapping already exists for this Sub Portfolio and Security Category combination");

            return new AppResponse<bool>(true, "Mapping is available");
        }

        private async Task<(bool status, string message, CustomerTradeGLMappingRequest data)> SaveDraftRequest(
            Guid? mappingId,
            NewCustomerTradeGLMappingModel model,
            RequestType requestType,
            string actionType,
            AppUser user)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var request = await GetOrCreateRequest(model);
            request.CustomerTradeGLMappingId = mappingId;
            CustomerTradeGLMappingMapper.RequestMapping(model, requestType, actionType, user, options, request);

            if (model.RequestId is null)
                await _repoRequest.AddAsync(request);
            else
                await _repoRequest.UpdateAsync(request);

            return (true, "Request saved as draft", request);
        }

        private async Task<(bool status, string message, CustomerTradeGLMappingRequest data)> SaveRequest(
            NewCustomerTradeGLMappingModel model,
            RequestType requestType,
            string actionType,
            AppUser user)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var request = await GetOrCreateRequest(model);
            CustomerTradeGLMappingMapper.RequestMapping(model, requestType, actionType, user, options, request);
            request.RequestStatus = RequestStatus.InReview;

            await VerifyDuplicate(new VerifyCustomerTradeGLMappingModel
            {
                SubPortfolioId = model.SubPortfolioId,
                SecurityCategory = model.SecurityCategory
            });

            CustomerTradeGLMapping mapping = new();
            mapping.MapToEntity(model);

            if (request.Id == Guid.Empty)
                await _repoRequest.AddAsync(request);
            else
                await _repoRequest.UpdateAsync(request);

            var description = $"Customer Trade GL Mapping {actionType} submitted for SubPortfolio {model.SubPortfolioId} by {user.FullName}";

            if (user.Is_Super.ToLower() == "true")
            {
                CustomerTradeGLMappingMapper.RequestApprovalMapping(user, request);
                mapping.State = ProductState.Active;
                description = $"Customer Trade GL Mapping created and approved for SubPortfolio {model.SubPortfolioId} by {user.FullName}";

                mapping.CustomerTradeGLMappingRequestId = request.Id;
                mapping.Created_By = request.Created_By;
                mapping.Created_By_Id = user.UserId;
                mapping.Created_By_Branch = request.Created_By_Branch;
                mapping.Created_By_BranchName = request.Created_By_BranchName;
                mapping.ApprovedOn = DateTime.UtcNow;
                mapping.Approved_By = user.FullName;
                mapping.Approved_By_Id = user.UserId;
                mapping.Approved_By_Branch_Id = user.BranchCode;

                await _repo.AddAsync(mapping);

                request.CustomerTradeGLMappingId = mapping.Id;
                request.RequestStatus = RequestStatus.Approved;
                _repoRequest.ClearChanges();
                await _repoRequest.UpdateAsync(request);
            }
            else
            {
                request.MetaInfo = JsonSerializer.Serialize(model, options);
                request.RequestStatus = RequestStatus.InReview;
                mapping.State = ProductState.Pending;
            }

            await _activitylogService.AddLog(new()
            {
                Description = description,
                SecurityBookingId = null,
                SecurityBookingRequestId = request.Id,
                MakerId = user.UserId,
                MakerName = user.FullName
            });

            return (true, "Request saved", request);
        }

        private async Task<(bool status, string message, CustomerTradeGLMappingRequest data)> SaveEditRequest(
            CustomerTradeGLMapping mapping,
            NewCustomerTradeGLMappingModel model,
            RequestType requestType,
            string actionType,
            AppUser user)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var request = await GetOrCreateRequest(model);
            CustomerTradeGLMappingMapper.RequestMapping(model, requestType, actionType, user, options, request);
            request.RequestStatus = RequestStatus.InReview;

            await VerifyDuplicate(new VerifyCustomerTradeGLMappingModel
            {
                SubPortfolioId = model.SubPortfolioId,
                SecurityCategory = model.SecurityCategory,
                Id = mapping.Id
            });

            mapping.MapToEntity(model);

            if (request.Id == Guid.Empty)
                await _repoRequest.AddAsync(request);
            else
                await _repoRequest.UpdateAsync(request);

            var description = $"Customer Trade GL Mapping {actionType} submitted for SubPortfolio {model.SubPortfolioId} by {user.FullName}";

            if (user.Is_Super.ToLower() == "true")
            {
                CustomerTradeGLMappingMapper.RequestApprovalMapping(user, request);
                mapping.State = ProductState.Active;
                description = $"Customer Trade GL Mapping update approved for SubPortfolio {model.SubPortfolioId} by {user.FullName}";

                await _repoRequest.UpdateAsync(request);
                mapping.CustomerTradeGLMappingRequestId = request.Id;
                await _repo.UpdateAsync(mapping);
                request.CustomerTradeGLMappingId = mapping.Id;
            }
            else
            {
                request.MetaInfo = JsonSerializer.Serialize(model, options);
                request.RequestStatus = RequestStatus.InReview;
                mapping.State = ProductState.Pending;
                await _repoRequest.UpdateAsync(request);
            }

            await _activitylogService.AddLog(new()
            {
                Description = description,
                SecurityBookingId = mapping.Id,
                SecurityBookingRequestId = request.Id,
                MakerId = user.UserId,
                MakerName = user.FullName
            });

            return (true, "Request saved", request);
        }

        private async Task<CustomerTradeGLMappingRequest> GetOrCreateRequest(NewCustomerTradeGLMappingModel model)
        {
            if (model.RequestId is null)
                return new CustomerTradeGLMappingRequest();

            var request = await _repoRequest.GetByIdAsync(model.RequestId.Value);
            if (request is null)
                throw new ValidationException("Request not found");

            return request;
        }

        private async Task ValidateCustomerSubPortfolio(Guid subPortfolioId)
        {
            var subPortfolio = await _subPortfolioRepo.GetByIdAsync(subPortfolioId);

            if (subPortfolio is null)
                throw new ValidationException("Sub Portfolio not found");

            if (subPortfolio.PortfolioCategory != Portfolio_Type_Category.CustomerTrade)
                throw new ValidationException(
                    "The selected Sub Portfolio is a treasury portfolio (FVPL/FVOCI/HTM or other). " +
                    "Customer Trade GL Mapping only supports customer operational holding portfolios.");
        }
    }
}
