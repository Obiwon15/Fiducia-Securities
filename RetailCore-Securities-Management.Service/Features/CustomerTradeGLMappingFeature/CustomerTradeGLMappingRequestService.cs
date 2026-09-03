using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.CustomerTradeGLMappingFeature.Models;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace RetailCore_Securities_Management.Service.Features.CustomerTradeGLMappingFeature
{
    public partial class CustomerTradeGLMappingRequestService : ICustomerTradeGLMappingRequestService
    {
        private readonly IGenericRepository<CustomerTradeGLMapping> _mappingRepo;
        private readonly IGenericRepository<CustomerTradeGLMappingRequest> _repo;
        private readonly ISecurityActivityLogService _activitylogService;

        public CustomerTradeGLMappingRequestService(
            IGenericRepository<CustomerTradeGLMapping> mappingRepo,
            IGenericRepository<CustomerTradeGLMappingRequest> repo,
            ISecurityActivityLogService activitylogService)
        {
            _mappingRepo = mappingRepo;
            _repo = repo;
            _activitylogService = activitylogService;
        }

        public async Task<AppResponse<bool>> ApproveRequest(Guid requestId, AppUser user)
        {
            var record = await _repo.GetByIdAsync(requestId);

            if (record is null)
                throw new ValidationException("Request not found");

            if (record.RequestStatus == RequestStatus.Draft)
                throw new ValidationException("You cannot approve a request in draft");

            if (record.RequestStatus == RequestStatus.Approved || record.RequestStatus == RequestStatus.InIssue)
                throw new ValidationException($"This request has already been {ApproveMsg(record.RequestStatus)}");

            CustomerTradeGLMappingMapper.RequestApprovalMapping(user, record);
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

            return new AppResponse<bool>(true, $"Customer Trade GL Mapping {record.RequestType} approved", null);
        }

        public async Task<AppResponse<bool>> RejectRequest(Guid requestId, AppUser user, RejectRequestModel model)
        {
            var record = await _repo.GetByIdAsync(requestId);

            if (record is null)
                throw new ValidationException("Request not found");

            if (record.RequestStatus == RequestStatus.Draft)
                throw new ValidationException("You cannot reject a request in draft");

            if (record.RequestStatus == RequestStatus.Approved || record.RequestStatus == RequestStatus.InIssue)
                throw new ValidationException($"This request has already been {ApproveMsg(record.RequestStatus)}");

            var routeMsg = "";

            record.RecentlyUpdatedMeta = model.RecentlyUpdatedMeta;
            record.RecentlyUpdated = true;
            record.RequestStatus = RequestStatus.InIssue;
            record.Approved_By_Id = user.UserId;
            record.Approved_By = user.FullName;
            record.Approved_By_Branch_Id = user.Branch;
            record.LastComment = "";
            record.Updated_At = DateTime.UtcNow;
            record.Reason = model.Reason;

            if (model?.RouteTo?.UserId is not null)
            {
                record.InitiatorId = model.RouteTo.UserId.Value;
                record.InitiatorName = model.RouteTo.FullName ?? "";
                record.Updated_At = DateTime.UtcNow;
                routeMsg = $"and routed to {model.RouteTo.FullName}";
            }

            var rejectMsg = $"Customer Trade GL Mapping {record.RequestType} rejected by {user.FullName} {routeMsg}";
            record.LastComment = rejectMsg;
            await _repo.UpdateAsync(record);

            await _activitylogService.AddLog(new()
            {
                Description = rejectMsg,
                SecurityBookingId = record.CustomerTradeGLMappingId,
                SecurityBookingRequestId = record.Id,
                MakerId = record.Created_By_Id,
                MakerName = record.Created_By
            });

            return new AppResponse<bool>(true, $"Customer Trade GL Mapping {record.RequestType} rejected", null);
        }

        public async Task<AppResponse<bool>> Delete(Guid requestId, AppUser user)
        {
            var record = await _repo.GetByIdAsync(requestId);
            if (record is null)
                throw new ValidationException("Request not found");

            if (record.RequestStatus == RequestStatus.Approved)
                throw new ValidationException("You cannot delete a request that has been approved");

            record.Deleted = true;
            record.Deleted_At = DateTime.UtcNow;
            record.Deleted_By_Id = user.UserId;

            await _repo.UpdateAsync(record);

            return new AppResponse<bool>(true, "Request has been deleted", null);
        }

        private async Task ApproveCreation(CustomerTradeGLMappingRequest request, AppUser user)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var model = JsonSerializer.Deserialize<NewCustomerTradeGLMappingModel>(request.MetaInfo, options);

            var duplicates = await _mappingRepo.GetAllQueryable(c => c.SecurityCategory == model.SecurityCategory);
            if (duplicates.Any())
                throw new ValidationException("A mapping already exists for this Security Category combination");

            var mapping = new CustomerTradeGLMapping();
            mapping.MapToEntity(model);

            mapping.Created_By = request.Created_By;
            mapping.Created_By_Id = request.Created_By_Id;
            mapping.Created_By_Branch = request.Created_By_Branch;
            mapping.Created_By_BranchName = request.Created_By_BranchName;
            mapping.State = ProductState.Active;
            mapping.CustomerTradeGLMappingRequestId = request.Id;
            mapping.ApprovedOn = DateTime.UtcNow;
            mapping.Approved_By = user.FullName;
            mapping.Approved_By_Id = user.UserId;
            mapping.Approved_By_Branch_Id = user.Branch;

            await _mappingRepo.AddAsync(mapping);

            request.CustomerTradeGLMappingId = mapping.Id;
            request.RequestStatus = RequestStatus.Approved;
            await _repo.UpdateAsync(request);

            var description = $"Customer Trade GL Mapping created and approved by {user.FullName}";
            await _activitylogService.AddLog(new()
            {
                Description = description,
                SecurityBookingId = mapping.Id,
                SecurityBookingRequestId = request.Id,
                MakerId = request.Created_By_Id,
                MakerName = request.Created_By
            });
        }

        private async Task ApproveModification(CustomerTradeGLMappingRequest request, AppUser user)
        {
            if (request.CustomerTradeGLMappingId is null)
                throw new ValidationException("No Customer Trade GL Mapping attached to this request");

            var mapping = await _mappingRepo.GetByIdAsync(request.CustomerTradeGLMappingId.Value);
            if (mapping is null)
                throw new ValidationException("Customer Trade GL Mapping not found");

            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var model = JsonSerializer.Deserialize<NewCustomerTradeGLMappingModel>(request.MetaInfo, options);

            var duplicates = await _mappingRepo.GetAllQueryable(c => c.SecurityCategory == model.SecurityCategory && c.Id != mapping.Id);
            if (duplicates.Any())
                throw new ValidationException("A mapping already exists for this Security Category combination");

            mapping.MapToEntity(model);
            mapping.State = ProductState.Active;

            var description = $"Customer Trade GL Mapping modification approved by {user.FullName}";
            request.LastComment = description;
            request.RequestStatus = RequestStatus.Approved;

            await _mappingRepo.UpdateAsync(mapping);
            await _repo.UpdateAsync(request);

            await _activitylogService.AddLog(new()
            {
                Description = description,
                SecurityBookingId = mapping.Id,
                SecurityBookingRequestId = request.Id,
                MakerId = request.Created_By_Id,
                MakerName = request.Created_By
            });
        }

        private static string ApproveMsg(RequestStatus status)
        {
            return status switch
            {
                RequestStatus.InIssue => "Rejected",
                RequestStatus.Approved => "Approved",
                _ => ""
            };
        }
    }
}
