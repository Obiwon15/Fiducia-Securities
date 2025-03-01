using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures.Models;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.ActivityLogFeatures
{
    public interface ISecurityActivityLogService
    {
        Task AddLog(NewSecurityBookingLogModel model);
        Task<PagedResponse<IReadOnlyList<SecurityActivityLog>>> GetLogBySecurityBookingId(Guid securityBookingId);
        Task<PagedResponse<IReadOnlyList<SecurityActivityLog>>> GetLogByRequestId(Guid requestId);
    }
}
