using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices.Models;

namespace RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices
{
    public interface IPortfolioCategoryService
    {
        Task<AppResponse<Guid>> Add(NewPortfolioCategoryModel model, AppUser user);
        Task<AppResponse<Guid>> Edit(Guid productId, NewPortfolioCategoryModel model, AppUser user);
        Task<PagedResponse<IReadOnlyList<PortfolioCategory>>> GetAll(GetPortfolioFilters filter, AppUser user);
        Task<AppResponse<PortfolioCategoryDetailsModel>> GetDetails(Guid id);
        Task<AppResponse<object>> GetStats(string filterBy, Portfolio_Type_Category? category, AppUser user);
        Task<AppResponse<bool>> VerifyName(VerifyPortfolioCategoryModel model);
    }
}