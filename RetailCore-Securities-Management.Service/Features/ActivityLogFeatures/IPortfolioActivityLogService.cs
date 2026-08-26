using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures.Models;

namespace RetailCore_Securities_Management.Service.Features.ActivityLogFeatures
{
    public interface IPortfolioActivityLogService
    {
        Task AddLog(NewPortFolioCategoryLogModel model);
        Task<PagedResponse<IReadOnlyList<PortfolioActivitylog>>> GetLogbyPortfolioCategoryId(Guid portfolioCategoryId);
        Task<PagedResponse<IReadOnlyList<PortfolioActivitylog>>> GetLogbyRequestId(Guid requestId);
        Task<PagedResponse<IReadOnlyList<PortfolioActivitylog>>> GetLogByCustomerPortfolioId(Guid customerPortfolioId);
        Task<PagedResponse<IReadOnlyList<PortfolioActivitylog>>> GetLogBySubPortfolioId(Guid subPortfolioId);
    }
}