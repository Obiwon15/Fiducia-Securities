using Microsoft.EntityFrameworkCore;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.ProductFeature.Models;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;
using RetailCore_Securities_Management.Service.Util;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.ProductRequestFeature
{
    public partial class ProductRequestService : IProductRequestService
    {
        private IGenericRepository<ProductRequest> _productRequestRepository;
        private IGenericRepository<Product> _productRepository;
        private IProductActivityLog _activitylogService;
        public ProductRequestService(IGenericRepository<ProductRequest> productRequestRepository, IGenericRepository<Product> productRepository, IProductActivityLog activitylogService)
        {
            _productRequestRepository = productRequestRepository;
            _productRepository = productRepository;
            _activitylogService = activitylogService;
        }


        public async Task<AppResponse<bool>> Delete(Guid requestId, AppUser user)
        {

            var record = await _productRequestRepository.GetByIdAsync(requestId);
            if (record is null)
                throw new ValidationException("Request with id not found");

            if (record.RequestStatus == RequestStatus.Approved)
                throw new ValidationException("You cant delete a request that has been approved");

            record.Deleted = true;
            record.Deleted_At = DateTime.UtcNow;
            record.Deleted_By_Id = user.UserId;

            await _productRequestRepository.UpdateAsync(record);

            // Add Audit value for log
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var auditNewValue = JsonSerializer.Serialize<ProductRequest>(record, options);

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
            var record = await _productRequestRepository.GetByIdAsync(requestId);

            if (record is null)
                throw new ValidationException("Request not found");

            if (record.RequestStatus == RequestStatus.Draft)
                throw new ValidationException("You cannot approve a request in draft");

            if (record.RequestStatus == RequestStatus.Approved || record.RequestStatus == RequestStatus.InIssue)
                throw new ValidationException($"This request has already been {Approvemsg(record.RequestStatus)}");

            var oldRecordValue = record;

            record.RequestStatus = RequestStatus.Approved;
            record.Approved_By_Id = user.UserId;
            record.Approved_By = user.FullName;
            record.Approved_By_Branch_Id = user.Branch;
            record.Approved_By_BranchName = user.BranchName;
            record.ApprovedOn = DateTime.UtcNow;
            record.LastComment = "";
            record.Updated_At = DateTime.UtcNow;

            switch (record.RequestType)
            {
                case RequestType.Create:
                    await ApproveProductCreation(record, user);
                    break;
                case RequestType.Modify:
                    await ApproveProductModification(record, user);
                    break;

                case RequestType.Reactivation:
                    await ApproveReactivation(record, user);
                    break;

                case RequestType.Deactivation:
                    await ApproveDeactivation(record, user);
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

        private async Task ApproveDeactivation(ProductRequest request, AppUser user)
        {
            var metaInfo = JsonSerializer.Deserialize<DeactivationRequestModel>(request.MetaInfo);
            var product = await _productRepository.GetByIdAsync(metaInfo.ProductId);
            if (product is null)
                throw new ValidationException("product not found");

            product.Approved_By_Id = user.UserId;
            product.Approved_By_Branch_Id = user.Branch;
            product.Approved_By = user.FullName;
            var description = "";
            product.State = ProductState.Inactive;
            description = $"{product.ProductName} deactivation approved  by {user.FullName}";

            await _productRequestRepository.UpdateAsync(request);
            await _productRepository.UpdateAsync(product);
            await _activitylogService.AddLog(new() { Description = description, ProductId = product.Id, ProductRequestId = request.Id });

        }

        private async Task ApproveReactivation(ProductRequest request, AppUser user)
        {
            if (request.ProductId is null)
                throw new ValidationException("No product attached to this request");

            var product = await _productRepository.GetByIdAsync(request.ProductId.Value);
            if (product is null)
                throw new ValidationException("product not found");

            product.Approved_By_Id = user.UserId;
            product.Approved_By_Branch_Id = user.Branch;
            product.Approved_By = user.FullName;

            var description = "";
            product.State = ProductState.Active;
            description = $"{product.ProductName} deactivation approved  by {user.FullName}";

            await _productRequestRepository.UpdateAsync(request);
            await _productRepository.UpdateAsync(product);
            await _activitylogService.AddLog(new() { Description = description, ProductId = product.Id, ProductRequestId = request.Id });

        }

        private async Task ApproveProductCreation(ProductRequest request, AppUser user)
        {
            if (request.ProductId is null)
                throw new ValidationException("No product attached to this request");

            var product = await _productRepository.GetByIdAsync(request.ProductId.Value);
            if (product is null)
                throw new ValidationException("product not found");

            product.Approved_By_Id = user.UserId;
            product.Approved_By_Branch_Id = user.Branch;
            product.Approved_By = user.FullName;
            product.Approved_By_BranchName = user.BranchName;
            var description = "";
            product.State = ProductState.Active;
            description = $"{product.ProductName} creation approved  by {user.FullName}";
            request.LastComment = description;

            await _productRequestRepository.UpdateAsync(request);
            await _productRepository.UpdateAsync(product);
            await _activitylogService.AddLog(new() { Description = description, ProductId = product.Id, ProductRequestId = request.Id });

        }

        private async Task ApproveProductModification(ProductRequest request, AppUser user)
        {

            if (request.ProductId is null)
                throw new ValidationException("No product attached to this request");

            var product = await _productRepository.GetByIdAsync(request.ProductId.Value);
            if (product is null)
                throw new ValidationException("product not found");

            //product.Approved_By_Id = user.UserId;
            //product.Approved_By_Branch_Id = user.Branch;
            //product.Approved_By = user.FullName;


            var description = "";
            description = $"{product.ProductName} modification approved  by {user.FullName}";
            request.LastComment = description;
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var productModel = JsonSerializer.Deserialize<NewProductModel>(request.MetaInfo, options);

            //TODO
            //await _productService.SaveEditRequestfromApproval(product.Id, productModel, user);

            await _productRequestRepository.UpdateAsync(request);

            await _activitylogService.AddLog(new() { Description = description, ProductId = product.Id, ProductRequestId = request.Id });

        }

        private string Approvemsg(RequestStatus status)
        {
            if (status == RequestStatus.InIssue)
                return "Rejected";
            if (status == RequestStatus.Approved)
                return "Approved";

            return "";
        }

        public async Task<AppResponse<object>> GetProductRequestStats()
        {
            var records = await _productRequestRepository.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            //records = GenericFilters<ProductRequest>
            //     .ApplyDirectOwnerFilter(filterBy, user, records);

            var anaytics = new Dictionary<string, int>();
            anaytics.Add("All", records.Count());
            anaytics.Add("P", records.Count(c => c.RequestStatus == RequestStatus.InReview));
            anaytics.Add("D", records.Count(c => c.RequestStatus == RequestStatus.Draft));
            anaytics.Add("A", records.Count(c => c.RequestStatus == RequestStatus.Approved));
            anaytics.Add("R", records.Count(c => c.RequestStatus == RequestStatus.InIssue));

            return new AppResponse<object>(anaytics, "Stats");
        }

        public async Task<PagedResponse<IReadOnlyList<ProductRequest>>> GetProductRequests(GetProductRequestFilter filter)
        {
            var records = await _productRequestRepository.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();


            //if (!string.IsNullOrEmpty(filter.Search))
            //{
            //    if (filter.FilterParam is null)
            //    {
            //        records = records.Where(
            //                    c => c.Request.ToLower().Contains(filter.Search.ToLower())
            //                    ).AsQueryable();
            //    }
            //    else
            //    {
            //        switch (filter.FilterParam)
            //        {
            //            case RequestFilterParam.RequestName:
            //                records = records.Where(
            //                    c => c.Request.ToLower().Contains(filter.Search.ToLower())
            //                    ).AsQueryable();
            //                break;

            //            case RequestFilterParam.RequestId:
            //                Guid.TryParse(filter.Search, out Guid result);
            //                records = records.Where(
            //                    c => c.Id == result
            //                    ).AsQueryable();
            //                break;

            //        }

            //    }
            //}
            //records = GenericFilters<InvestmentProductRequest>
            //     .ApplyDirectOwnerFilter(filter.Filter_by, user, records);

            if (filter.Status_In is not null)
                records = records.Where(c => filter.Status_In.Contains(c.RequestStatus));


            //if (filter.RequestType_In is not null)
            //    records = records.Where(c => filter.RequestType_In.Contains(c.RequestType));

            if (filter.Initiator_In is not null)
                records = records.Where(c => filter.Initiator_In.Contains(c.InitiatorId));

            //if (filter.Approvers_In is not null)
            //    records = records.Where(c => filter.Approvers_In.Contains(c.Approved_By_Id));

            //if (filter.Start_Date is not null)
            //    records = records.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

            //if (filter.End_Date is not null)
            //    records = records.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());


            var count = records.Count();

            var pagedData = records.GetPaginatedReponseAsync(filter.Page, filter.Page_Size);


            return new PagedResponse<IReadOnlyList<ProductRequest>>("Success", pagedData, count, filter.Page, filter.Page_Size);
        }

        public async Task<AppResponse<ProductRequest>> GetDetails(Guid id)
        {
            var record = await _productRequestRepository.GetByIdAsync(id);
            if (record is null)
                throw new ValidationException("record not found");

            // Get product details for logging
            //var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            //string auditLogJson = JsonSerializer.Serialize<AuditLogDTO>(new AuditLogDTO
            //{
            //    productId = record.InvestementProductId == null ? "" : record.Id.ToString(),
            //    //productName = record.p == null ? "" : product.ProductName.ToString(),
            //    productType = record.ProductType == null ? "" : record.ProductType.ToString(),
            //}, options);
            return new AppResponse<ProductRequest>(record, "Request details");

        }

    }




}
