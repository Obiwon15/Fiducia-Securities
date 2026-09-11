using Azure.Core;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.MarkToMarketFeature;
using RetailCore_Securities_Management.Service.Features.ProductFeature;
using RetailCore_Securities_Management.Service.Features.ProductFeature.Models;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RetailCore_Securities_Management.Service.Features.ProductRequestFeature
{
    public partial class ProductRequestService : IProductRequestService
    {
        private readonly IGenericRepository<ProductRequest> _productRequestRepository;
        private readonly IGenericRepository<Product> _productRepository;
        private readonly IGenericRepository<MarkToMarketInstrument> _mtmInstrumentRepository;
        private readonly IProductActivityLog _activitylogService;
        public ProductRequestService(IGenericRepository<ProductRequest> productRequestRepository, IGenericRepository<Product> productRepository,
            IGenericRepository<MarkToMarketInstrument> mtmInstrumentRepository, IProductActivityLog activitylogService)
        {
            _productRequestRepository = productRequestRepository;
            _productRepository = productRepository;
            _mtmInstrumentRepository = mtmInstrumentRepository;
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

            await _activitylogService.AddLog(new() { Description = $"Product {record.RequestType.ToString().ToLower()} request deleted by {user.FullName}", ProductId = record.ProductId, ProductRequestId = record.Id, InitiatorName = record.Created_By, InitiatorId = record.Created_By_Id });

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

            ProductMapper.RequestApprovalMapping(user, record);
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

        public async Task<AppResponse<bool>> RejectRequest(Guid requestId, AppUser user, RejectRequestModel model)
        {

            var rejectrecord = await _productRequestRepository.GetByIdAsync(requestId);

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
            rejectrecord.RecentUpdated = true;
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
                rejectmsg = $"Product creation rejected by {user.FullName} {routemsg}";

            if (rejectrecord.RequestType == RequestType.Modify)
                rejectmsg = $"Product modification rejected by {user.FullName} {routemsg}";

            if (rejectrecord.RequestType == RequestType.Deactivation)
                rejectmsg = $"Product deactivation request rejected by {user.FullName} {routemsg}";

            if (rejectrecord.RequestType == RequestType.Reactivation)
                rejectmsg = $"Product reactivation request rejected by {user.FullName} {routemsg}";

            rejectrecord.LastComment = rejectmsg;
            await _productRequestRepository.UpdateAsync(rejectrecord);

            await _activitylogService.AddLog(new() { Description = rejectmsg, ProductId = rejectrecord?.ProductId, ProductRequestId = rejectrecord.Id, InitiatorName = rejectrecord.Created_By, InitiatorId = rejectrecord.Created_By_Id });

            // Add Audit value for log
            // Get product details for logging
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var productName = "";
            if (rejectrecord.ProductId != null)
            {
                var productRecord = await _productRepository.GetByIdAsync(rejectrecord.ProductId.Value);
                productName = productRecord.ProductName;
            }
            //string auditLogJson = JsonSerializer.Serialize<AuditLogDTO>(new AuditLogDTO
            //{
            //    productId = rejectrecord.InvestementProductId == null ? "" : rejectrecord.InvestementProductId.ToString(),
            //    productName = productName,
            //    productType = rejectrecord.ProductType == null ? "" : rejectrecord.ProductType.ToString(),
            //    investmentProductRequest = rejectrecord,
            //    prevInvestmentProductRequest = oldRejectRecord,
            //}, options);

            return new AppResponse<bool>(true, $"Product {rejectrecord.RequestType.ToString()} rejected", null);
        }


        private async Task ApproveDeactivation(ProductRequest request, AppUser user)
        {
            var metaInfo = JsonSerializer.Deserialize<DeactivationRequestModel>(request.MetaInfo);
            var product = await _productRepository.GetByIdAsync(metaInfo.ProductId);
            if (product is null)
                throw new ValidationException("product not found");

            
            var description = "";
            product.State = ProductState.Inactive;
            description = $"{product.ProductName} deactivation approved  by {user.FullName}";

            await _productRequestRepository.UpdateAsync(request);
            await _productRepository.UpdateAsync(product);
            await _activitylogService.AddLog(new() { Description = description, ProductId = product.Id, ProductRequestId = request.Id, InitiatorName = request.Created_By, InitiatorId = request.Created_By_Id });

        }

        private async Task ApproveReactivation(ProductRequest request, AppUser user)
        {
            if (request.ProductId is null)
                throw new ValidationException("No product attached to this request");

            var product = await _productRepository.GetByIdAsync(request.ProductId.Value);
            if (product is null)
                throw new ValidationException("product not found");
                      

            var description = "";
            product.State = ProductState.Active;
            description = $"{product.ProductName} deactivation approved  by {user.FullName}";

            await _productRequestRepository.UpdateAsync(request);
            await _productRepository.UpdateAsync(product);
            await _activitylogService.AddLog(new() { Description = description, ProductId = product.Id, ProductRequestId = request.Id, InitiatorName = request.Created_By, InitiatorId = request.Created_By_Id });

        }

        // Next value of the global product-code sequence (PRD "Product Factory - Securities Product Code
        // Generation"). Idempotently creates the sequence on first use; nextval is atomic and safe under
        // concurrent approvals.
        private async Task<long> NextProductCodeSequenceAsync()
        {
            await _productRepository.ExecuteSqlCommandAsync(
                "CREATE SEQUENCE IF NOT EXISTS securities_product_code_seq AS bigint START WITH 1 INCREMENT BY 1;");
            return await _productRepository.ExecuteScalarAsync<long>("SELECT nextval('securities_product_code_seq');");
        }

        private async Task ApproveProductCreation(ProductRequest request, AppUser user)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var model = JsonSerializer.Deserialize<NewProductModel>(request.MetaInfo, options);

            // SecurityCode is assigned below, at the moment of creation, with its system-generated sequence.
            var product = ProductMapper.MapToProduct(model, new Product(), true, user, null, null);

            product.State = ProductState.Active;
            var description = $"Product created and approved for {product.ProductName} by {user.FullName}";

            product.Created_By = request.Created_By;
            product.Created_By_Id = request.Created_By_Id;
            product.Created_By_Branch = request.Created_By_Branch;
            product.Created_By_BranchName = request.Created_By_BranchName;

            product.ProductRequestId = request.Id;
            product.ApprovedOn = DateTime.UtcNow;
            product.Approved_By = user.FullName;
            product.Approved_By_Id = user.UserId;
            product.Approved_By_Branch_Id = user.BranchCode;

            // Product is being created now — assign its final sequenced name + code together (one shared
            // sequence, one atomic assignment so they can never diverge).
            var seq = await NextProductCodeSequenceAsync();

            (product.SecurityName, product.SecurityCode) =
               ProductMapper.GenerateSecurityIdentifiers(model.InstrumentName, model.MaturityDate.Value, seq);

            await _productRepository.AddAsync(product);

            if (product.ProductType == ProductType.InterestBearing)
                await _mtmInstrumentRepository.AddAsync(MarkToMarketMapper.SeedApprovedInterestBearingInstrument(product, user));

            request.ProductId = product.Id;
            request.RequestStatus= RequestStatus.Approved;

            await _productRequestRepository.UpdateAsync(request);

            await _activitylogService.AddLog(new() { Description = description, ProductId = product.Id, ProductRequestId = request.Id, InitiatorName = request.Created_By, InitiatorId = request.Created_By_Id });

        }

        private async Task ApproveProductModification(ProductRequest request, AppUser user)
        {

            if (request.ProductId is null)
                throw new ValidationException("No product attached to this request");

            var product = await _productRepository.GetByIdAsync(request.ProductId.Value);
            if (product is null)
                throw new ValidationException("product not found");

            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var model = JsonSerializer.Deserialize<NewProductModel>(request.MetaInfo, options);

            product = ProductMapper.MapToProduct(model, product, false, user);

           
            var description = "";
            description = $"{product.ProductName} modification approved  by {user.FullName}";
            request.LastComment = description;
            request.RequestStatus = RequestStatus.Approved;

            await _productRepository.UpdateAsync(product);
            await _productRequestRepository.UpdateAsync(request);
          

            await _activitylogService.AddLog(new() { Description = description, ProductId = product.Id, ProductRequestId = request.Id, InitiatorName = request.Created_By, InitiatorId = request.Created_By_Id });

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
