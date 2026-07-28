using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.ProductFeature.Models;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;

namespace RetailCore_Securities_Management.Service.Features.ProductFeature
{
    public interface IProductService
    {
        Task<(bool status, string message, object data, string auditValues)> Activation(Guid id, string recentlyUpdatedMeta, AppUser user);
        Task<AppResponse<Guid>> AddProduct(NewProductModel model, AppUser user);
        Task<(bool status, string message, object data, string auditValues)> Deactivation(DeactivationRequestModel model, AppUser user);

        Task<AppResponse<Guid>> EditProduct(Guid productId, NewProductModel model, AppUser user);
        Task<AppResponse<ProductDetailsModel>> GetProductDetails(Guid id);
        Task<PagedResponse<IReadOnlyList<Product>>> GetProducts(GetProductFilters filter, AppUser user);
        Task<AppResponse<object>> GetProductStats(GetProductFilters filter, AppUser user);
        Task<AppResponse<bool>> VerifyName(VerifyNameModel model);
        Task<AppResponse<bool>> VerifyMaturityDate(VerifyMaturityDateModel model);
    }
}