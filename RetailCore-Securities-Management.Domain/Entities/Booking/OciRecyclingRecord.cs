using RetailCore_Securities_Management.Domain.Common;

namespace RetailCore_Securities_Management.Domain.Entities.Booking
{
    public class OciRecyclingRecord : BaseEntity
    {
        // ── Run context ──────────────────────────────────────────────────────
        public Guid RunId { get; set; }
        public DateOnly ProcessingDate { get; set; }

        // ── Instrument references ────────────────────────────────────────────
        public Guid BookingId { get; set; }
        public Guid SellTransactionId { get; set; }
        public string InstrumentName { get; set; }
        public string SecurityCode { get; set; }
        public string Currency { get; set; }

        // ── Position snapshot (values at the moment this sell was processed) ─
        public decimal OpeningFaceValue { get; set; }
        public decimal FaceValueSold { get; set; }
        public decimal RecyclingRatio { get; set; }

        // ── OCI figures ──────────────────────────────────────────────────────
        public decimal OpeningOciReserve { get; set; }
        public decimal OciRecycledAmount { get; set; }
        public decimal RemainingOciReserve { get; set; }

        // ── Classification ───────────────────────────────────────────────────
        public OciRecyclingType RecyclingType { get; set; }

        // ── GL accounts used ─────────────────────────────────────────────────
        public string ReserveGlAccount { get; set; }
        public string PorLGlAccount { get; set; }

        // ── Journal audit ────────────────────────────────────────────────────
        public string JournalReference { get; set; }
        public string JournalPayload { get; set; }
        public string JournalResponse { get; set; }

        // ── Outcome ──────────────────────────────────────────────────────────
        public OciRecyclingStatus RecyclingStatus { get; set; }
        public string ErrorMessage { get; set; }
    }
}
