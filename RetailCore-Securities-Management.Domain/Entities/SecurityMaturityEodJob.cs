using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Entities
{
    public class SecurityMaturityEodJob : BaseEntity
    {
        public Guid ProductId { get; set; }
        public Guid SecurityBookingId { get; set; }
        public string InstrumentName { get; set; }
        public string SecurityName { get; set; }
        public DateOnly MaturityDate { get; set; }
        public decimal FaceValue { get; set; }
        public string CBN_NostroAccount { get; set; }
        public string FaceValueAccount { get; set; }
        public string NewInvestmentAccount { get; set; }
        // Captured at job-creation time from the same PortfolioCategory lookup used for the
        // other GL accounts above, so the coupon leg (settled by this engine directly) always
        // uses accounts resolved from the exact same row as the principal leg.
        public string CouponRecievableAccount { get; set; }
        public Portfolio_Type_Category Category { get; set; }
        public string Currency { get; set; }
        public string JournalPayload { get; set; }
        public string JournalResponse { get; set; }
        public string TransactionReference { get; set; }
        public bool IsSuccessful { get; set; }
        public string Remarks { get; set; }
        public string FailureReason { get; set; }
        public int RetryCount { get; set; }
        public bool IsFinalFailure { get; set; }
        public string EocRequestModel { get; set; }
        public Status Status { get; set; }

        // Phase 0.2 — audit columns
        public string ISIN { get; set; }
        public Guid? SubPortfolioId { get; set; }
        public decimal BookValue { get; set; }
        // Amount of principal actually redeemed on this attempt — may be less than FaceValue
        // when settlement is partial (Examples doc Scenario 6).
        public decimal PrincipalRedeemed { get; set; }
        public DateOnly SettlementDate { get; set; }
        public MaturityProcessingStatus MaturityProcessingStatus { get; set; }

        // Final coupon amount settled by this engine's own coupon settlement method on this attempt.
        // Zero if no coupon schedule existed (e.g. discount instruments) or nothing was received.
        public decimal CouponPaid { get; set; }

        // Phase 0.4 — expected-vs-actual audit trail for partial/failed settlement (Scenarios 4-7).
        public decimal ExpectedCoupon { get; set; }
        public decimal OutstandingCoupon { get; set; }
        public decimal OutstandingPrincipal { get; set; }
    }
}
