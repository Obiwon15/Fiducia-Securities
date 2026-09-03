using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.CustomerTradeGLMappingFeature.Models;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;

namespace RetailCore_Securities_Management.Service.Features.CustomerTradeGLMappingFeature
{
    public interface ICustomerTradeGLMappingRequestService
    {
        Task<AppResponse<bool>> ApproveRequest(Guid requestId, AppUser user);
        Task<AppResponse<bool>> RejectRequest(Guid requestId, AppUser user, RejectRequestModel model);
        Task<AppResponse<bool>> Delete(Guid requestId, AppUser user);
        Task<PagedResponse<IReadOnlyList<CustomerTradeGLMappingRequest>>> GetAll(GetCustomerTradeGLMappingFilters filter, AppUser user);
        Task<AppResponse<CustomerTradeGLMappingRequest>> GetDetails(Guid id);
        Task<AppResponse<object>> GetStats(GetCustomerTradeGLMappingFilters filter, AppUser user);
    }
}
