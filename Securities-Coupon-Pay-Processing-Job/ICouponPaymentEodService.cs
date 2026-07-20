using RetailCore_Securities_Management.Domain.Models;

namespace Securities_Coupon_Pay_Processing_Job;

public interface ICouponPaymentEodService
{
    Task ProcessAsync(EocRequestModel model, CancellationToken cancellationToken = default);
}
