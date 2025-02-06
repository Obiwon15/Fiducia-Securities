using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures.Models;

namespace RetailCore_Securities_Management.Service.Features.ActivityLogFeatures
{
    public interface IProductActivityLog
    {
        Task AddLog(NewProductActivityLogModel model);
        Task<PagedResponse<IReadOnlyList<ProductActivityLog>>> GetLogbyProductId(Guid productId);
        Task<PagedResponse<IReadOnlyList<ProductActivityLog>>> GetLogbyProductRequestId(Guid requestId);

    }
}
