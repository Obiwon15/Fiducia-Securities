using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.MarkToMarketFeature;
using RetailCore_Securities_Management.Service.Features.ProductFeature.Models;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace RetailCore_Securities_Management.Service.Features.ProductFeature
{
    public partial class ProductService : IProductService
    {
        private readonly IGenericRepository<Product> _repo;
        private readonly IGenericRepository<ProductRequest> _repoRequest;
        private readonly IGenericRepository<MarkToMarketInstrument> _repoMtmInstrument;
        private readonly IProductActivityLog _activitylogService;
        private readonly IGenericRepository<SecurityBooking> _securityBookingRepo;

        public ProductService(IGenericRepository<Product> repo, IGenericRepository<ProductRequest> repoRequest, IGenericRepository<MarkToMarketInstrument> repoMtmInstrument,
            IProductActivityLog activitylogService, IGenericRepository<SecurityBooking> securityBookingRepo)
        {
            _repo = repo;
            _repoRequest = repoRequest;
            _repoMtmInstrument = repoMtmInstrument;
            _activitylogService = activitylogService;
            _securityBookingRepo = securityBookingRepo;
        }

        public async Task<AppResponse<Guid>> AddProduct(NewProductModel model, AppUser user)
        {
            if (model.IsDraft)
            {
                var draftresult = await SaveDraftRequest(null,model, RequestType.Create, "Creation", user);

                return new AppResponse<Guid>(draftresult.data.Id, draftresult.message, null);
            }
            var result = await SaveRequest(model, RequestType.Create, "Create", user);

            return new AppResponse<Guid>(result.data.Id, result.message, null);
        }

        public async Task<AppResponse<Guid>> EditProduct(Guid productId, NewProductModel model, AppUser user)
        {
            var product = await _repo.GetByIdAsync(productId);
            if (product is null)
                throw new ValidationException("Product not found");

            if (model.IsDraft)
            {
                var draftresult = await SaveDraftRequest(productId,model, RequestType.Modify, "Modification", user);

                return new AppResponse<Guid>(draftresult.data.Id, draftresult.message, null);
            }
            var result = await SaveEditRequest(product, model, RequestType.Modify, "Modification", user);

            return new AppResponse<Guid>(result.data.Id, result.message, null);
        }

        private async Task<(bool status, string message, ProductRequest data)> SaveDraftRequest(Guid? productId, NewProductModel model, RequestType requestType, string actiontype, AppUser user)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

            ProductRequest request = await GetOrCreateProductRequest(model);
            request.ProductId = productId;
            ProductMapper.RequestMapping(model, requestType, actiontype, user, options, request);
            
            if (model.RequestId is null)
                await _repoRequest.AddAsync(request);
            else
                await _repoRequest.UpdateAsync(request);

            return (true, "Request saved as draft", request);
        }

        private async Task<ProductRequest> GetOrCreateProductRequest(NewProductModel model)
        {
            ProductRequest request = null;
            if (model.RequestId is null)
            {
                request = new ProductRequest();
            }
            else
            {
                request = await _repoRequest.GetByIdAsync(model.RequestId.Value);
                if (request is null)
                    throw new ValidationException("Request not found");
            }

            return request;
        }


        private async Task<(bool status, string message, ProductRequest data)> SaveRequest(NewProductModel model, RequestType requestType, string actiontype, AppUser user)
        {

            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            ProductRequest request = await GetOrCreateProductRequest(model);

            ProductMapper.RequestMapping(model, requestType, actiontype, user, options, request);
            request.RequestStatus = RequestStatus.InReview;
            var description = "";

            await VerifyName(new() { ProductName = model.ProductName });
            
            // SecurityName and SecurityCode both carry the same system-generated sequence and are assigned
            // when the product is actually created (below / at approval), so rejected requests don't consume
            // a sequence number.
            var product = ProductMapper.MapToProduct(model, new Product(), true, user, null, null);

            if (request.Id == Guid.Empty)
                await _repoRequest.AddAsync(request);
            else
                await _repoRequest.UpdateAsync(request);

            description = $"Product {actiontype} submitted for {model.ProductName} by {user.FullName}";

            if (user.Is_Super.ToLower() == "true")
            {
                ProductMapper.RequestApprovalMapping(user, request);
                product.State = ProductState.Active;
                description = $"Product created and approved for {product.ProductName} by {user.FullName}";

                product.ProductRequestId = request.Id;

                product.Created_By = request.Created_By;
                product.Created_By_Id = request.Created_By_Id;
                product.Created_By_Branch = request.Created_By_Branch;
                product.Created_By_BranchName = request.Created_By_BranchName;

                product.ApprovedOn = DateTime.UtcNow;
                product.Approved_By = user.FullName;
                product.Approved_By_Id = user.UserId;
                product.Approved_By_Branch_Id = user.BranchCode;

                // Product is being created now — assign its final sequenced name + code together (one shared
                // sequence, one atomic assignment so they can never diverge)
                var seq = await NextProductCodeSequenceAsync();

                (product.SecurityName, product.SecurityCode) =
                    ProductMapper.GenerateSecurityIdentifiers(model.InstrumentName, model.MaturityDate.Value, seq);

                await _repo.AddAsync(product);

                if (product.ProductType == ProductType.InterestBearing)
                    await _repoMtmInstrument.AddAsync(MarkToMarketMapper.SeedApprovedInterestBearingInstrument(product, user));

                request.ProductId = product.Id;
                request.RequestStatus = RequestStatus.Approved;
                _repoRequest.ClearChanges();
                await _repoRequest.UpdateAsync(request);
                await _activitylogService.AddLog(new() { Description = description, ProductId = null, ProductRequestId = request.Id });
            }
            else
            {
                request.MetaInfo = JsonSerializer.Serialize<NewProductModel>(model, options);
                request.RequestStatus = RequestStatus.InReview;
                product.State = ProductState.Pending;
                description = $"Product creation request submitted for {product.ProductName} by {user.FullName}";
                await _activitylogService.AddLog(new() { Description = description, ProductId = null, ProductRequestId = request.Id });
            }

            return (true, "Request saved", request);
        }



        public async Task<(bool status, string message, object data, string auditValues)> Deactivation(DeactivationRequestModel model, AppUser user)
        {

            var product = await _repo.GetByIdAsync(model.ProductId);
            if (product is null)
                throw new ValidationException("Product not found");

            if (product.State == ProductState.Inactive)
                throw new ValidationException("Product already deactivated");

            // Save Old Product Value
            var oldProdcutValue = product;


            var existingRequest = await _repoRequest.GetBy(c => c.ProductId == product.Id && c.RequestType == RequestType.Deactivation && c.RequestStatus == RequestStatus.InReview);
            if (existingRequest is not null)
                throw new ValidationException("There is already a pending request for this product");


            ProductRequest deactivationrequest = new ProductRequest();
            deactivationrequest.InitiatorId = Guid.Parse(user.UserId);
            deactivationrequest.InitiatorName = user.FullName;
            deactivationrequest.Created_By = user.FullName;
            deactivationrequest.Created_By_Id = user.UserId;
            deactivationrequest.Created_By_Branch = user.Branch;
            deactivationrequest.Created_By_BranchName = user.BranchName;
            deactivationrequest.RequestType = RequestType.Deactivation;
            deactivationrequest.RequestStatus = RequestStatus.Draft;
            deactivationrequest.Request = $"Deactivation of {product.ProductName}";
            deactivationrequest.ProductId = product.Id;
            deactivationrequest.MetaInfo = JsonSerializer.Serialize<DeactivationRequestModel>(model);
            deactivationrequest.ProductType = product.ProductType;

            await _repoRequest.AddAsync(deactivationrequest);

            var description = "";

            if (user.Is_Super.ToLower() == "true")
            {
                deactivationrequest.RequestStatus = RequestStatus.Approved;
                deactivationrequest.Approved_By = user.FullName;
                deactivationrequest.Approved_By_Id = user.UserId;
                deactivationrequest.Approved_By_Branch_Id = user.Branch;
                deactivationrequest.Approved_By_BranchName = user.BranchName;
                deactivationrequest.Created_By_Branch = user.Branch;
                deactivationrequest.LastComment = "Deactivation of product Approved";
                product.State = ProductState.Inactive;
                product.RecentlyUpdatedMeta = model.RecentlyUpdatedMeta;
                product.RecentlyUpdated = true;
                description = $"{product.ProductName} deactivated and approved  by {user.FullName}";
            }
            else
            {
                deactivationrequest.RequestStatus = RequestStatus.InReview;
                product.RecentlyUpdatedMeta = model.RecentlyUpdatedMeta;
                description = $"Product deactivation request submitted for {product.ProductName} by {user.FullName}";
            }

            await _repo.UpdateAsync(product);
            await _repoRequest.UpdateAsync(deactivationrequest);

            await _activitylogService.AddLog(new() { Description = description, ProductId = product.Id, ProductRequestId = deactivationrequest.Id });
            //// Get product details for logging
            //var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, ReferenceHandler = ReferenceHandler.IgnoreCycles };
            //string auditLogJson = JsonSerializer.Serialize<AuditLogDTO>(new AuditLogDTO
            //{
            //    productId = product.Id == null ? "" : product.Id.ToString(),
            //    productName = product.ProductName == null ? "" : product.ProductName.ToString(),
            //    productType = product.ProductType == null ? "" : product.ProductType.ToString(),
            //    oldInvestmentProduct = oldProdcutValue,
            //    newInvestmentProduct = product,
            //}, options);
            return (true, description, null, null);

        }


        public async Task<(bool status, string message, object data, string auditValues)> Activation(Guid id, string recentlyUpdatedMeta, AppUser user)
        {

            var product = await _repo.GetByIdAsync(id);
            if (product is null)
                throw new ValidationException("Product not found");

            if (product.State == ProductState.Active)
                throw new ValidationException("Product already activated");

            var existingRequest = await _repoRequest.GetBy(c => c.ProductId == product.Id && c.RequestType == RequestType.Reactivation && c.RequestStatus == RequestStatus.InReview);
            if (existingRequest is not null)
                throw new ValidationException("There is already a pending request for this product");

            var oldProductValue = product;

            ProductRequest activationrequest = new ProductRequest();
            activationrequest.InitiatorId = Guid.Parse(user.UserId);
            activationrequest.InitiatorName = user.FullName;
            activationrequest.Created_By = user.FullName;
            activationrequest.Created_By_Id = user.UserId;
            activationrequest.Created_By_Branch = user.Branch;
            activationrequest.Created_By_BranchName = user.BranchName;
            activationrequest.RequestType = RequestType.Reactivation;
            activationrequest.RequestStatus = RequestStatus.Draft;
            activationrequest.Request = $"Reactivation of {product.ProductName}";
            activationrequest.ProductId = product.Id;
            activationrequest.ProductType = product.ProductType;
            await _repoRequest.AddAsync(activationrequest);

            var description = "";

            if (user.Is_Super.ToLower() == "true")
            {
                activationrequest.RequestStatus = RequestStatus.Approved;
                activationrequest.Approved_By = user.FullName;
                activationrequest.Approved_By_Id = user.UserId;
                activationrequest.Approved_By_Branch_Id = user.Branch;
                activationrequest.Approved_By_BranchName = user.BranchName;
                activationrequest.Created_By_Branch = user.Branch;
                activationrequest.LastComment = "Activation of product Approved";
                product.State = ProductState.Active;
                product.RecentlyUpdated = true;
                product.RecentlyUpdatedMeta = recentlyUpdatedMeta;
                description = $"{product.ProductName} Reactivated and approved  by {user.FullName}";
            }
            else
            {
                activationrequest.RequestStatus = RequestStatus.InReview;
                description = $"Product activation request submitted for {product.ProductName} by {user.FullName}";
            }

            await _repo.UpdateAsync(product);
            await _repoRequest.UpdateAsync(activationrequest);

            await _activitylogService.AddLog(new() { Description = description, ProductId = product.Id, ProductRequestId = activationrequest.Id });
            // Get product details for logging
            //var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, ReferenceHandler = ReferenceHandler.IgnoreCycles };
            //string auditLogJson = JsonSerializer.Serialize<AuditLogDTO>(new AuditLogDTO
            //{
            //    productId = product.Id == null ? "" : product.Id.ToString(),
            //    productName = product.ProductName == null ? "" : product.ProductName.ToString(),
            //    productType = product.ProductType == null ? "" : product.ProductType.ToString(),
            //    oldInvestmentProduct = oldProductValue,
            //    newInvestmentProduct = product,
            //}, options);
            return (true, description, null, null);

        }

        private async Task<(bool status, string message, ProductRequest data)> SaveEditRequest(Product product, NewProductModel model, RequestType requestType, string actiontype, AppUser user)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            ProductRequest request = await GetOrCreateProductRequest(model);

            ProductMapper.RequestMapping(model, requestType, actiontype, user, options, request);
            request.RequestStatus = RequestStatus.InReview;
            
            var description = "";

            await VerifyName(new() { ProductName = model.ProductName, ProductId = product.Id });

            var hasbooking = await _securityBookingRepo.GetBy(c => c.ProductId == product.Id);
            if (hasbooking is null)
            {
                // SecurityCode is assigned once at creation and frozen — an edit never regenerates it
                // (regenerating would consume a new sequence and change the product's permanent code).
                product = ProductMapper.MapToProduct(model, product, false, user, product.SecurityName, product.SecurityCode);
            }
            else
            {
                product = ProductMapper.MapToProduct(model, product, false, user);
            }
            // var product = await ModelMapping(model, new(), false, user);
            

            // product.Id = productId;
            if (request.Id == Guid.Empty)
                await _repoRequest.AddAsync(request);
            else
                await _repoRequest.UpdateAsync(request);


            if (user.Is_Super.ToLower() == "true")
            {
                ProductMapper.RequestApprovalMapping(user, request);
                product.State = ProductState.Active;
                description = $"Product created and approved for {product.ProductName} by {user.FullName}";

                await _repoRequest.UpdateAsync(request);
                product.ProductRequestId = request.Id;

                await _repo.UpdateAsync(product);
                request.ProductId = product.Id;
                await _activitylogService.AddLog(new() { Description = description, ProductId = product.Id, ProductRequestId = request.Id });
            }
            else
            {
                request.MetaInfo = JsonSerializer.Serialize<NewProductModel>(model, options);
                request.RequestStatus = RequestStatus.InReview;
                product.State = ProductState.Pending;
                description = $"Product {actiontype} submitted for {model.ProductName} by {user.FullName}";
                await _repoRequest.UpdateAsync(request);
                await _activitylogService.AddLog(new() { Description = description, ProductId = product.Id, ProductRequestId = request.Id });
            }

            return (true, "Request saved", request);
        }

        // Returns the next value of the global product-code sequence (PRD "Product Factory - Securities
        // Product Code Generation"). Idempotently creates the sequence on first use so no separate
        // migration/startup step is required; nextval is atomic, so it is safe under concurrent creation.
        private async Task<long> NextProductCodeSequenceAsync()
        {
            await _repo.ExecuteSqlCommandAsync(
                "CREATE SEQUENCE IF NOT EXISTS securities_product_code_seq AS bigint START WITH 1 INCREMENT BY 1;");
            return await _repo.ExecuteScalarAsync<long>("SELECT nextval('securities_product_code_seq');");
        }

        public async Task<AppResponse<bool>> VerifyName(VerifyNameModel model)
        {
            
                var records = await _repo.GetAllQueryable(c => c.ProductName.Trim().ToLower() == model.ProductName.Trim().ToLower());
                if (model.ProductId is not null)
                    records = records.Where(c => c.Id != model.ProductId);

                var record = records.FirstOrDefault();

                if (record is not null)
                    throw new ValidationException("Name is unavailable");

                return new AppResponse<bool>(true, "Name is Available");                    
        }

        public async Task<AppResponse<bool>> VerifyMaturityDate(VerifyMaturityDateModel model)
        {
            var records = await _repo.GetAllQueryable(c => c.MaturityDate == model.MaturityDate && c.ProductName.Trim().ToLower() == model.ProductName.Trim().ToLower());
           
            var record = records.FirstOrDefault();

            if (record is not null)
                throw new ValidationException("Maturity date is unavailable");

            return new AppResponse<bool>(true, "Maturity date is Available");
        }








    }
}
