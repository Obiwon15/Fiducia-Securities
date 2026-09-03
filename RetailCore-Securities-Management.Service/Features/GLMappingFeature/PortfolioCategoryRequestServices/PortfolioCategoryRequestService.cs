using Azure.Core;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices;
using RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices.Models;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryRequestServices
{
    public partial class PortfolioCategoryRequestService : IPortfolioCategoryRequestService
    {
        private readonly IGenericRepository<PortfolioCategory> _portfolioCategoryRepository;
        private readonly IGenericRepository<PortfolioCategoryRequest> _repo;
        private readonly IPortfolioActivityLogService _activitylogService;
        public PortfolioCategoryRequestService(IGenericRepository<PortfolioCategory> portfolioCategoryRepository, IGenericRepository<PortfolioCategoryRequest> portfolioCategoryRequestRepository, IPortfolioActivityLogService activitylogService)
        {
            _portfolioCategoryRepository = portfolioCategoryRepository;
            _repo = portfolioCategoryRequestRepository;
            _activitylogService = activitylogService;
        }


        public async Task<AppResponse<bool>> Delete(Guid requestId, AppUser user)
        {

            var record = await _repo.GetByIdAsync(requestId);
            if (record is null)
                throw new ValidationException("Request with id not found");

            if (record.RequestStatus == RequestStatus.Approved)
                throw new ValidationException("You cant delete a request that has been approved");

            record.Deleted = true;
            record.Deleted_At = DateTime.UtcNow;
            record.Deleted_By_Id = user.UserId;

            await _repo.UpdateAsync(record);

            // Add Audit value for log
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var auditNewValue = JsonSerializer.Serialize<PortfolioCategoryRequest>(record, options);

            // Get product details for logging
            var productName = "";
            var productType = "";
            //if (record.ProductId != null)
            //{
            //    var productRecord = await _repoProduct.GetByIdAsync(record.InvestementProductId.Value);
            //    productName = productRecord.ProductName;
            //    productType = productRecord?.ProductType == null ? "" : productRecord.ProductType.ToString();
            //}
            //string auditLogJson = JsonSerializer.Serialize<AuditLogDTO>(new AuditLogDTO
            //{
            //    productId = record.InvestementProductId == null ? "" : record.InvestementProductId.ToString(),
            //    productName = productName,
            //    productType = productType,
            //    investmentProductRequest = record,
            //}, options);

            return new AppResponse<bool>(true, "Request has been deleted", null);

        }

        public async Task<AppResponse<bool>> ApproveRequest(Guid requestId, AppUser user)
        {
            var record = await _repo.GetByIdAsync(requestId);

            if (record is null)
                throw new ValidationException("Request not found");

            if (record.RequestStatus == RequestStatus.Draft)
                throw new ValidationException("You cannot approve a request in draft");

            if (record.RequestStatus == RequestStatus.Approved || record.RequestStatus == RequestStatus.InIssue)
                throw new ValidationException($"This request has already been {Approvemsg(record.RequestStatus)}");

            var oldRecordValue = record;

            PortfolioMappercs.RequestApprovalMapping(user, record);
            record.Updated_At = DateTime.UtcNow;



            switch (record.RequestType)
            {
                case RequestType.Create:
                    await ApproveCreation(record, user);
                    break;
                case RequestType.Modify:
                    await ApproveModification(record, user);
                    break;
                case RequestType.Deactivation:
                    await ApproveDeactivation(record, user);
                    break;
                case RequestType.Reactivation:
                    await ApproveReactivation(record, user);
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

            return new AppResponse<bool>(true, $"Product {record.RequestType.ToString()} approved", null);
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
                rejectmsg = $"Portolio category creation rejected by {user.FullName} {routemsg}";

            if (rejectrecord.RequestType == RequestType.Modify)
                rejectmsg = $"Portfolio category modification rejected by {user.FullName} {routemsg}";

          

            rejectrecord.LastComment = rejectmsg;
            await _repo.UpdateAsync(rejectrecord);

            await _activitylogService.AddLog(new() { Description = rejectmsg, PortfolioCategoryId = rejectrecord?.PortfolioCategoryId, PortfolioCategoryRequestId = rejectrecord.Id, InitiatorName = rejectrecord.Created_By, InitiatorId = rejectrecord.Created_By_Id });

            // Add Audit value for log
            // Get product details for logging
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var productName = "";
            if (rejectrecord.PortfolioCategoryId != null)
            {
                var productRecord = await _portfolioCategoryRepository.GetByIdAsync(rejectrecord.PortfolioCategoryId.Value);
                productName = productRecord.Category.ToString();
            }
            //string auditLogJson = JsonSerializer.Serialize<AuditLogDTO>(new AuditLogDTO
            //{
            //    productId = rejectrecord.InvestementProductId == null ? "" : rejectrecord.InvestementProductId.ToString(),
            //    productName = productName,
            //    productType = rejectrecord.ProductType == null ? "" : rejectrecord.ProductType.ToString(),
            //    investmentProductRequest = rejectrecord,
            //    prevInvestmentProductRequest = oldRejectRecord,
            //}, options);

            return new AppResponse<bool>(true, $"Portfolio category {rejectrecord.RequestType.ToString()} rejected", null);
        }


        private async Task ApproveDeactivation(PortfolioCategoryRequest request, AppUser user)
        {
            var metaInfo = JsonSerializer.Deserialize<DeactivationRequestModel>(request.MetaInfo);
            var portfolioCategory = await _portfolioCategoryRepository.GetByIdAsync(metaInfo.ProductId);
            if (portfolioCategory is null)
                throw new ValidationException("portfolio category not found");


            var description = "";
            portfolioCategory.State = ProductState.Inactive;
            description = $"{portfolioCategory.Category.ToString()} deactivation approved  by {user.FullName}";

            await _repo.UpdateAsync(request);
            await _portfolioCategoryRepository.UpdateAsync(portfolioCategory);
            await _activitylogService.AddLog(new() { Description = description, PortfolioCategoryId = portfolioCategory.Id, PortfolioCategoryRequestId = request.Id, InitiatorName = request.Created_By, InitiatorId = request.Created_By_Id });

        }

        private async Task ApproveReactivation(PortfolioCategoryRequest request, AppUser user)
        {
            if (request.PortfolioCategoryId is null)
                throw new ValidationException("No product attached to this request");

            var portfolioCategory = await _portfolioCategoryRepository.GetByIdAsync(request.PortfolioCategoryId.Value);
            if (portfolioCategory is null)
                throw new ValidationException("product not found");


            var description = "";
            portfolioCategory.State = ProductState.Active;
            description = $"{portfolioCategory.Category.ToString()} deactivation approved  by {user.FullName}";

            await _repo.UpdateAsync(request);
            await _portfolioCategoryRepository.UpdateAsync(portfolioCategory);
            await _activitylogService.AddLog(new() { Description = description, PortfolioCategoryId = portfolioCategory.Id, PortfolioCategoryRequestId = request.Id, InitiatorName = request.Created_By, InitiatorId = request.Created_By_Id });

        }

        private async Task ApproveCreation(PortfolioCategoryRequest request, AppUser user)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var model = JsonSerializer.Deserialize<NewPortfolioCategoryModel>(request.MetaInfo, options);


            PortfolioCategory portfolioCategory = new();
            portfolioCategory.MaptoCategory(model);

            portfolioCategory.Created_By = request.Created_By;
            portfolioCategory.Created_By_Id = request.Created_By_Id;
            portfolioCategory.Created_By_Branch = request.Created_By_Branch;
            portfolioCategory.Created_By_BranchName = request.Created_By_BranchName;


            portfolioCategory.State = ProductState.Active;
            var description = $"Portfolio category created and approved for {portfolioCategory.Category.ToString()} by {user.FullName}";

            portfolioCategory.PortfolioRequestId = request.Id;
            portfolioCategory.ApprovedOn = DateTime.UtcNow;
            portfolioCategory.Approved_By = user.FullName;
            portfolioCategory.Approved_By_Id = user.UserId;
            portfolioCategory.Approved_By_Branch_Id = user.BranchCode;

            await _portfolioCategoryRepository.AddAsync(portfolioCategory);

            request.PortfolioCategoryId = portfolioCategory.Id;
            request.RequestStatus = RequestStatus.Approved;

            await _repo.UpdateAsync(request);

            await _activitylogService.AddLog(new() { Description = description, PortfolioCategoryId = portfolioCategory.Id, PortfolioCategoryRequestId = request.Id, InitiatorName = request.Created_By, InitiatorId = request.Created_By_Id });

        }

        private async Task ApproveModification(PortfolioCategoryRequest request, AppUser user)
        {

            if (request.PortfolioCategoryId is null)
                throw new ValidationException("No portfolio category attached to this request");

            var portfoliocategory = await _portfolioCategoryRepository.GetByIdAsync(request.PortfolioCategoryId.Value);
            if (portfoliocategory is null)
                throw new ValidationException("portfolio category not found");

            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var model = JsonSerializer.Deserialize<NewPortfolioCategoryModel>(request.MetaInfo, options);

            portfoliocategory.MaptoCategory(model);

            var description = "";
            description = $"{portfoliocategory.Category.ToString()} modification approved  by {user.FullName}";
            request.LastComment = description;
            request.RequestStatus = RequestStatus.Approved;

            await _portfolioCategoryRepository.UpdateAsync(portfoliocategory);
            await _repo.UpdateAsync(request);


            await _activitylogService.AddLog(new() { Description = description, PortfolioCategoryId = portfoliocategory.Id, PortfolioCategoryRequestId = request.Id, InitiatorName = request.Created_By, InitiatorId = request.Created_By_Id });

        }

        private static string Approvemsg(RequestStatus status)
        {
            if (status == RequestStatus.InIssue)
                return "Rejected";
            if (status == RequestStatus.Approved)
                return "Approved";

            return "";
        }



    }




}
