using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices.Models;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;

namespace RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryRequestServices
{
    public interface IPortfolioCategoryRequestService
    {
        Task<AppResponse<bool>> ApproveRequest(Guid requestId, AppUser user);
        Task<AppResponse<bool>> Delete(Guid requestId, AppUser user);
        Task<PagedResponse<IReadOnlyList<PortfolioCategoryRequest>>> GetAll(GetPortfolioFilters filter, AppUser user);
        Task<AppResponse<PortfolioCategoryRequest>> GetDetails(Guid id);
        Task<AppResponse<object>> GetStats(string filterBy, Portfolio_Type_Category? category, AppUser user);
        Task<AppResponse<bool>> RejectRequest(Guid requestId, AppUser user, RejectRequestModel model);
    }
}