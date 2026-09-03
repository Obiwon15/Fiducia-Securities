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
        private readonly ISecurityActivityLogService _activitylogService;

        public CustomerTradeGLMappingService(
            IGenericRepository<CustomerTradeGLMapping> repo,
            IGenericRepository<CustomerTradeGLMappingRequest> repoRequest,
            ISecurityActivityLogService activitylogService)
        {
            _repo = repo;
            _repoRequest = repoRequest;
            _activitylogService = activitylogService;
        }

        public async Task<AppResponse<Guid>> Add(NewCustomerTradeGLMappingModel model, AppUser user)
        {
            // A requestId already tied to a mapping means this "add" call is actually a
            // modification submitted through the create endpoint (e.g. shared frontend form).
            // Route it through the modify flow instead of creating/duplicating a mapping.
            if (model.RequestId is not null)
            {
                var existingRequest = await _repoRequest.GetByIdAsync(model.RequestId.Value);
                if (existingRequest?.CustomerTradeGLMappingId is not null)
                    return await Edit(existingRequest.CustomerTradeGLMappingId.Value, model, user);
            }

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
            var mapping = await _repo.GetByIdAsync(mappingId);
            if (mapping is not null)
            {
                if (model.IsDraft)
                {
                    var draftResult = await SaveDraftRequest(mappingId, model, RequestType.Modify, "Modification", user);
                    return new AppResponse<Guid>(draftResult.data.Id, draftResult.message, null);
                }

                var result = await SaveEditRequest(mapping, model, RequestType.Modify, "Modification", user);
                return new AppResponse<Guid>(result.data.Id, result.message, null);
            }

            // No master mapping exists for this id — this happens when resubmitting a rejected
            // (InIssue) Create request, since a mapping row is only ever created on approval.
            // Fall back to treating the id as the rejected request's own id and resubmit it as a Create.
            var rejectedRequest = await _repoRequest.GetByIdAsync(mappingId);
            if (rejectedRequest is null || rejectedRequest.CustomerTradeGLMappingId is not null)
                throw new ValidationException("Customer Trade GL Mapping not found");

            model.RequestId = rejectedRequest.Id;

            if (model.IsDraft)
            {
                var draftResult = await SaveDraftRequest(null, model, RequestType.Create, "Creation", user);
                return new AppResponse<Guid>(draftResult.data.Id, draftResult.message, null);
            }

            var createResult = await SaveRequest(model, RequestType.Create, "Create", user);
            return new AppResponse<Guid>(createResult.data.Id, createResult.message, null);
        }

        public async Task<AppResponse<bool>> VerifyDuplicate(VerifyCustomerTradeGLMappingModel model)
        {
            var records = await _repo.GetAllQueryable(
                c => c.SecurityCategory == model.SecurityCategory);

            if (model.Id is not null)
                records = records.Where(c => c.Id != model.Id);

            if (records.Any())
                throw new ValidationException("A mapping already exists for this Security Category combination");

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

            await VerifyDuplicate(new VerifyCustomerTradeGLMappingModel
            {
                SecurityCategory = model.SecurityCategory,
                Id = mappingId
            });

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
                SecurityCategory = model.SecurityCategory
            });

            CustomerTradeGLMapping mapping = new();
            mapping.MapToEntity(model);

            if (request.Id == Guid.Empty)
                await _repoRequest.AddAsync(request);
            else
                await _repoRequest.UpdateAsync(request);

            var description = $"Customer Trade GL Mapping {actionType} submitted by {user.FullName}";

            if (user.Is_Super.ToLower() == "true")
            {
                CustomerTradeGLMappingMapper.RequestApprovalMapping(user, request);
                mapping.State = ProductState.Active;
                description = $"Customer Trade GL Mapping created and approved by {user.FullName}";

                mapping.CustomerTradeGLMappingRequestId = request.Id;
                mapping.Created_By = request.Created_By;
                mapping.Created_By_Id = user.UserId;
                mapping.Created_By_Branch = request.Created_By_Branch;
                mapping.Created_By_BranchName = request.Created_By_BranchName;
                mapping.ApprovedOn = DateTime.UtcNow;
                mapping.Approved_By = user.FullName;
                mapping.Approved_By_Id = user.UserId;
                mapping.Approved_By_Branch_Id = user.Branch;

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
                SecurityCategory = model.SecurityCategory,
                Id = mapping.Id
            });

            mapping.MapToEntity(model);

            if (request.Id == Guid.Empty)
                await _repoRequest.AddAsync(request);
            else
                await _repoRequest.UpdateAsync(request);

            var description = $"Customer Trade GL Mapping {actionType} submitted by {user.FullName}";

            if (user.Is_Super.ToLower() == "true")
            {
                CustomerTradeGLMappingMapper.RequestApprovalMapping(user, request);
                mapping.State = ProductState.Active;
                description = $"Customer Trade GL Mapping update approved by {user.FullName}";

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
    }
}
