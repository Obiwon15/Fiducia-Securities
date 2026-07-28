using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.CustomerTradeGLMappingFeature.Models;

namespace RetailCore_Securities_Management.Service.Features.CustomerTradeGLMappingFeature
{
    public interface ICustomerTradeGLMappingService
    {
        Task<AppResponse<Guid>> Add(NewCustomerTradeGLMappingModel model, AppUser user);
        Task<AppResponse<Guid>> Edit(Guid mappingId, NewCustomerTradeGLMappingModel model, AppUser user);
        Task<AppResponse<bool>> VerifyDuplicate(VerifyCustomerTradeGLMappingModel model);
        Task<PagedResponse<IReadOnlyList<CustomerTradeGLMapping>>> GetAll(GetCustomerTradeGLMappingFilters filter, AppUser user);
        Task<AppResponse<CustomerTradeGLMappingDetailsModel>> GetDetails(Guid id);
        Task<AppResponse<object>> GetStats(GetCustomerTradeGLMappingFilters filter, AppUser user);
    }
}
