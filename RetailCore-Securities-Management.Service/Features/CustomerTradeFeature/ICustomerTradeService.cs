using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.CustomerTrade;
using RetailCore_Securities_Management.Domain.Models;

namespace RetailCore_Securities_Management.Service.Features.CustomerTradeFeature
{
    public interface ICustomerTradeService
    {
        Task ApproveFromBookingRequestAsync(SecurityBookingRequest request, AppUser user, string token);
        Task<AppResponse<IReadOnlyList<CustomerSecuritiesHolding>>> GetHoldingsAsync(string customerId);
    }
}

