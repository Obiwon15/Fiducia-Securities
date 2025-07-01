using RetailCore_Securities_Management.Domain.Models;
using Securities.Functions.Domain;

namespace Securities_Coupon_Pay_Processing_Job;

public interface ICouponPaymentService
{
    Task<CouponPaymentSummary> ProcessCouponPayments(EocRequestModel model, CancellationToken cancellationToken = default);
}
