using RetailCore_Securities_Management.Domain.Models;
using Securities.Functions.Domain;

namespace Securities_Coupon_Pay_Processing_Job;

public interface ICouponPaymentService
{
    Task<CouponPaymentSummary> ProcessCouponPayments(EocRequestModel model, CancellationToken cancellationToken = default);

    // Called by the Maturity Engine (Step 6) to settle the final coupon for a single booking
    // on its maturity date. Returns the coupon amount paid, or zero if no schedule was due.
    Task<decimal> ProcessFinalCouponForBooking(Guid bookingId, DateOnly maturityDate, EocRequestModel model);
}
