using RetailCore_Securities_Management.Domain.Common;

namespace RetailCore_Securities_Management.Domain.Entities.Booking
{
    public class CouponPaymentEodRecord : BaseEntity
    {
        // ── Run context ──────────────────────────────────────────────────────
        public Guid RunId { get; set; }
        public string BatchId { get; set; }
        public DateOnly ProcessingDate { get; set; }
        public DateTime ProcessingTimestamp { get; set; }

        // ── Instrument references ────────────────────────────────────────────
        public Guid CouponScheduleId { get; set; }
        public Guid BookingId { get; set; }
        public string InstrumentName { get; set; }
        public string ISIN { get; set; }
        public string SecurityCode { get; set; }
        public string Currency { get; set; }

        // ── Portfolio context ────────────────────────────────────────────────
        public Portfolio_Type_Category Portfolio { get; set; }
        public Guid? SubPortfolioId { get; set; }

        // ── Coupon figures (spec Step 10) ────────────────────────────────────
        public DateOnly CouponDate { get; set; }
        public decimal CouponDue { get; set; }
        public decimal CouponReceived { get; set; }
        public decimal OutstandingCoupon { get; set; }

        // ── GL accounts used ─────────────────────────────────────────────────
        public string SettlementAccount { get; set; }
        public string CouponReceivableAccount { get; set; }

        // ── Scenario and outcome ─────────────────────────────────────────────
        public CouponPaymentScenario PaymentScenario { get; set; }
        public CouponPaymentEodStatus PaymentStatus { get; set; }

        // ── Journal audit ────────────────────────────────────────────────────
        public string JournalReference { get; set; }
        public string JournalPayload { get; set; }
        public string JournalResponse { get; set; }

        public string ErrorMessage { get; set; }
    }
}
