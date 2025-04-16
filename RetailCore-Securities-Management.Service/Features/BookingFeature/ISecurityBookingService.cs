using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;

namespace RetailCore_Securities_Management.Service.Features.BookingFeature
{
    public interface ISecurityBookingService
    {
        Task<AppResponse<Guid>> Add(NewBookingModel model, AppUser user,string token);
        Task DeleteAll();
        Task<AppResponse<Guid>> Edit(Guid bookingId, NewBookingModel model, AppUser user);
        Task<PagedResponse<IReadOnlyList<SecurityBooking>>> GetAll(GetSecurityBookingFilters filter, AppUser user);
        Task<AppResponse<SecurityBookingDetailsModel>> GetDetails(Guid id);
        Task<AppResponse<object>> GetStats(string filterBy, Portfolio_Type_Category? category, AppUser user);
        Task<PagedResponse<IReadOnlyList<SecurityTransaction>>> GetTransactions(SecurityTransactionFilter filter, AppUser user);
        Task<PagedResponse<IReadOnlyList<SecurityBooking>>> MaturedCustomerInvestment(GetSecurityMaturityBookingFilters filter, AppUser user);
        Task<AppResponse<object>> GetSecurityBookingStats(AppUser user, string token);
        Task<AppResponse<SecurityBooking>> GetSecurityInstrumentStats(GetSecurityBookingFilters filter, AppUser user);
        Task<AppResponse<SecurityBooking>> GetTradingActivityStats(GetSecurityBookingFilters filter, AppUser user);
    }
}