using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using RetailCore_Securities_Management.Service.Features.CustomerCouponFeature.Models;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioRequestFeature.Model;

namespace RetailCore_Securities_Management.Service.Features.CustomerCouponFeature
{
    public interface ICustomerCouponservice
    {
        Task<AppResponse<bool>> ApproveRequest(Guid requestId, AppUser user, string token);
        Task<AppResponse<Guid>> CustomerCouponPaymentRequest(CustomerCouponRequestModel model, AppUser user, string token);
        Task<PagedResponse<IReadOnlyList<CustomerSecurityCouponList>>> GetDueCustomerCouponPayment(DueCustomerCouponFilter filter, AppUser user);
        Task<PagedResponse<IReadOnlyList<CustomerCouponPaymentList>>> GetPaymentList(DueCouponFilter filter, AppUser user);
        Task<PagedResponse<IReadOnlyList<CustomerCouponRequest>>> GetRequests(CustomerCouponRequestFilter filter, AppUser user);
        Task<AppResponse<object>> RequestStats(CustomerCouponRequestFilter filter, AppUser user);
        Task<AppResponse<object>> Stats(CustomerCouponRequestFilter filter, AppUser user);
    }
}