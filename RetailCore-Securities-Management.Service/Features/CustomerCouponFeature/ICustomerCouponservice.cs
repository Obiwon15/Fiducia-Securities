using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using RetailCore_Securities_Management.Service.Features.CustomerCouponFeature.Models;

namespace RetailCore_Securities_Management.Service.Features.CustomerCouponFeature
{
    public interface ICustomerCouponservice
    {
        Task<PagedResponse<IReadOnlyList<CustomerSecurityCouponList>>> GetDueCustomerCouponPayment(DueCustomerCouponFilter filter, AppUser user);
        Task<PagedResponse<IReadOnlyList<CustomerCouponPaymentList>>> GetPaymentList(DueCouponFilter filter, AppUser user);
    }
}