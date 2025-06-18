using Securities.Functions.Domain;

namespace Securities_Coupon_Pay_Processing_Job;

public interface ICouponPaymentService
{
    Task<CouponPaymentSummary> ProcessCouponPayments(DateOnly processingDate, bool isDryRun = false, CancellationToken cancellationToken = default);
}
