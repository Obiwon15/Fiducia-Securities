using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.CustomerTrade;
using RetailCore_Securities_Management.Domain.Models;

namespace RetailCore_Securities_Management.Service.Features.CustomerTradeFeature
{
    public interface ICustomerTradeService
    {
        Task ApproveFromBookingRequestAsync(SecurityBookingRequest request, AppUser user, string token);
        Task<AppResponse<IReadOnlyList<CustomerSecuritiesHolding>>> GetHoldingsAsync(string customerId);

        /// <summary>
        /// Called by the EOD SettlementProcessor to post the GL journal and apply the
        /// treasury-booking / customer-holding / sub-account updates for a CASA customer
        /// trade whose value date has arrived. See CustomerTradeService for details.
        /// </summary>
        Task SettleDeferredTradeAsync(SecurityTransaction trade, AppUser user, string token);
    }
}

