using RetailCore_Securities_Management.Domain.Models;
using Securities.Functions.Domain;

namespace Securities_Coupon_Pay_Processing_Job;

public interface ICouponPaymentService
{
    Task<CouponPaymentSummary> ProcessCouponPayments(EocRequestModel model, CancellationToken cancellationToken = default);

    // Called by the Maturity Engine (Step 6) to settle the final coupon for a single booking.
    // maturityDate identifies the coupon schedule to settle (the instrument's true maturity date);
    // settlementDate is the date this attempt is being processed on — the two differ when this is
    // a retry of a previously partial/awaiting-redemption maturity.
    Task<FinalCouponSettlementResult> ProcessFinalCouponForBooking(
        Guid bookingId, DateOnly maturityDate, DateOnly settlementDate, EocRequestModel model);
}

/// <summary>
/// Outcome of a single attempt to settle a maturing instrument's final coupon.
/// Lets the Maturity Engine distinguish "no coupon was due", "fully received",
/// and "partially/not received" so it can derive the correct settlement status
/// (Examples doc Scenarios 1, 4, 5, 7).
/// </summary>
public class FinalCouponSettlementResult
{
    /// <summary>False when no coupon schedule was due for this booking — e.g. discount instruments.</summary>
    public bool CouponWasDue { get; set; }

    public decimal ExpectedAmount { get; set; }
    public decimal ReceivedAmount { get; set; }

    /// <summary>True when nothing was due, or the full expected amount was received.</summary>
    public bool IsFullySettled { get; set; }
}
