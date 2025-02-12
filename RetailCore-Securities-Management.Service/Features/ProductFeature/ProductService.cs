using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.ProductFeature.Models;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RetailCore_Securities_Management.Service.Features.ProductFeature
{
    public partial class ProductService : IProductService
    {
        private readonly IGenericRepository<Product> _repo;
        private readonly IGenericRepository<ProductRequest> _repoRequest;
        private readonly IProductActivityLog _activitylogService;

        public ProductService(IGenericRepository<Product> repo, IGenericRepository<ProductRequest> repoRequest, IProductActivityLog activitylogService)
        {
            _repo = repo;
            _repoRequest = repoRequest;
            _activitylogService = activitylogService;
        }

        public async Task<AppResponse<Guid>> AddProduct(NewProductModel model, AppUser user)
        {
            if (model.IsDraft)
            {
                var draftresult = await SaveDraftRequest(model, RequestType.Create, "Creation", user);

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
                var draftresult = await SaveDraftRequest(model, RequestType.Modify, "Modification", user);

                return new AppResponse<Guid>(draftresult.data.Id, draftresult.message, null);
            }
            var result = await SaveEditRequest(model, RequestType.Modify, "Modification", user);

            return new AppResponse<Guid>(result.data.Id, result.message, null);
        }



        private async Task<Product> ModelMapping(NewProductModel model, Product product, bool isNew, AppUser user)
        {
            product.ProductName = model.ProductName;
            product.Issuer = model.Issuer;
            product.Description = model.Description;
            product.InstrumentName = model.InstrumentName;
            product.ISIN = model.ISIN;
            product.BloombergRefNo = model.BloombergRefNo;
            product.Currency = model.Currency;

            product.IssueDate = model.IssueDate.Value.ToUniversalTime();
            product.MaturityDate = model.MaturityDate.Value.ToUniversalTime();
            product.FirstSettlementDate = model.FirstSettlementDate.Value.ToUniversalTime();

            product.CountBasis = model.CountBasis;

            if (model.ProductType == ProductType.InterestBearing)
            {
                product.CouponRate = model.CouponRate;
                product.CouponFrequency = model.CouponFrequency;
                product.FirstCouponDate = model.FirstCouponDate?.ToUniversalTime();
                product.NextCouponDate = model.NextCouponDate?.ToUniversalTime();
                product.WithouholdingTax = model.WithouholdingTax;
            }

            if (isNew)
            {
                //  product.ProductCode = await GenerateProductCode(product.ProductName);
                product.Created_By = user.FullName;
                product.Created_By_Id = user.UserId;
                product.Created_By_Branch = user.Branch;
                product.Created_By_BranchName = user.BranchName;

                product.State = ProductState.Pending;
            }

            return product;
        }

        private async Task<(bool status, string message, ProductRequest data)> SaveDraftRequest(NewProductModel model, RequestType requestType, string actiontype, AppUser user)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

            ProductRequest request = await GetOrCreateProductRequest(model);

            RequestMapping(model, requestType, actiontype, user, options, request);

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
            var result = new List<ValidationResult>();
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            ProductRequest request = await GetOrCreateProductRequest(model);

            RequestMapping(model, requestType, actiontype, user, options, request);
            request.RequestStatus = RequestStatus.InReview;
            var description = "";

            await VerifyName(new() { ProductName = model.ProductName });
            var product = await ModelMapping(model, new(), true, user);

            var isValid = Validator.TryValidateObject(model,
                                                 new ValidationContext(model, null, null), result, true);

            //if (!isValid)
            //{
              
            //    throw new ValidationException()
            //    {
            //        Data = result.ToDictionary(c => c.MemberNames),

            //    };
            //    //var errorModel = new ComponentExceptionModel()
            //    //{
            //    //    ComponentId = activityModel.Id.ToString(),
            //    //    ComponentName = activityModel.type,
            //    //    Errors = result
            //    //};
            //    //throw new ComponentException(errorModel);
            //}

            if (request.Id == Guid.Empty)
                await _repoRequest.AddAsync(request);
            else
                await _repoRequest.UpdateAsync(request);

            description = $"Product {actiontype} submitted for {model.ProductName} by {user.FullName}";



            if (user.Is_Super.ToLower() == "true")
            {
                RequestApprovalMapping(user, request);
                product.State = ProductState.Active;
                description = $"Product created and approved for {product.ProductName} by {user.FullName}";

              //  await _repoRequest.AddAsync(request);
                product.ProductRequestId = request.Id;

                await _repo.AddAsync(product);
                request.ProductId = product.Id;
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


        private async Task<(bool status, string message, ProductRequest data)> SaveEditRequest(NewProductModel model, RequestType requestType, string actiontype, AppUser user)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            ProductRequest request = await GetOrCreateProductRequest(model);

            RequestMapping(model, requestType, actiontype, user, options, request);
            request.RequestStatus = RequestStatus.InReview;
            var description = "";

            await VerifyName(new() { ProductName = model.ProductName });
            var product = await ModelMapping(model, new(), true, user);

            await _repoRequest.AddAsync(request);


            if (user.Is_Super.ToLower() == "true")
            {
                RequestApprovalMapping(user, request);
                product.State = ProductState.Active;
                description = $"Product created and approved for {product.ProductName} by {user.FullName}";

                await _repoRequest.AddAsync(request);
                product.ProductRequestId = request.Id;

                await _repo.AddAsync(product);
                request.ProductId = product.Id;
                await _activitylogService.AddLog(new() { Description = description, ProductId = null, ProductRequestId = request.Id });
            }
            else
            {
                request.MetaInfo = JsonSerializer.Serialize<NewProductModel>(model, options);
                request.RequestStatus = RequestStatus.InReview;
                product.State = ProductState.Pending;
                description = $"Product {actiontype} submitted for {model.ProductName} by {user.FullName}";

                await _activitylogService.AddLog(new() { Description = description, ProductId = null, ProductRequestId = request.Id });
            }

            return (true, "Request saved", request);
        }

        private static void RequestApprovalMapping(AppUser user, ProductRequest request)
        {
            request.RequestStatus = RequestStatus.Approved;
            request.Approved_By = user.FullName;
            request.Approved_By_Id = user.UserId;
            request.Approved_By_BranchName = user.BranchName;
            request.Created_By_Branch = user.Branch;
            request.ApprovedOn = DateTime.UtcNow;
            request.LastComment = "Creation of product Approved";
        }

        private static void RequestMapping(NewProductModel model, RequestType requestType, string actiontype, AppUser user, JsonSerializerOptions options, ProductRequest request)
        {
            request.InitiatorId = Guid.Parse(user.UserId);
            request.InitiatorName = user.FullName;
            request.Created_By = user.FullName;
            request.Created_By_Id = user.UserId;
            request.Created_By_Branch = user.Branch;
            request.Created_By_BranchName = user.BranchName;
            request.RequestType = requestType;
            request.MetaInfo = JsonSerializer.Serialize<NewProductModel>(model, options);
            request.RequestStatus = RequestStatus.Draft;
            request.ProductType = model.ProductType;
            request.Request = $"{actiontype} of {model.ProductName}";
            request.Department = user.Department;
        }

        private async Task<string> GenerateProductCode(string productName)
        {
            var total = await _repo.Count(c => c.Deleted == false);
            var count = (total + 1).ToString("D3");

            var name = Regex.Replace(productName.Trim(), "[^a-zA-Z0-9]", String.Empty, RegexOptions.Compiled, TimeSpan.FromSeconds(5));

            var namecode = "";
            var namelist = name.ToLower().Trim().Split(' ');
            foreach (var item in namelist)
            {
                namecode += item.Substring(0, 1);
            }
            var newname = $"{namecode}{count}";
            return newname;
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








    }
}
