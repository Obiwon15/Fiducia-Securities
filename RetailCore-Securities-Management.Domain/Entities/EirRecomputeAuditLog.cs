using RetailCore_Securities_Management.Domain.Common;

namespace RetailCore_Securities_Management.Domain.Entities
{
    /// <summary>
    /// Audit record written by Phase 3 (IEirRecomputeService) for every holding
    /// processed during an EIR recompute run, whether successful or failed.
    /// PRD: EIR Recompute Engine §9 — Audit Requirements.
    /// </summary>
    public class EirRecomputeAuditLog
    {
        public Guid Id { get; set; }

        // ── Holding identifiers ──────────────────────────────────────────────
        public Guid BookingId { get; set; }
        public Portfolio_Type_Category Portfolio { get; set; }
        public Guid? SubPortfolioId { get; set; }
        public string InstrumentCode { get; set; }

        // ── EIR values ───────────────────────────────────────────────────────
        /// <summary>PortfolioEIR value on the holding BEFORE this recompute.</summary>
        public decimal PreviousEIR { get; set; }

        /// <summary>PortfolioEIR value computed and stored by this run.</summary>
        public decimal NewEIR { get; set; }

        // ── Inputs used in the computation ──────────────────────────────────
        public decimal BookValueUsed { get; set; }
        public decimal FaceValueUsed { get; set; }

        /// <summary>Remaining tenor in days (MaturityDate − BusinessDate).</summary>
        public int RemainingTenorDays { get; set; }

        public decimal ToleranceUsed { get; set; }
        public int IterationsCount { get; set; }

        // ── Outcome ──────────────────────────────────────────────────────────
        public EirRecomputeStatus Status { get; set; }

        /// <summary>
        /// Populated only when Status = Failed.
        /// Contains the exception message or validation failure reason.
        /// </summary>
        public string FailureReason { get; set; }

        // ── Batch metadata ───────────────────────────────────────────────────
        public string BatchId { get; set; }
        public DateTime Timestamp { get; set; }
    }

    public enum EirRecomputeStatus
    {
        Success = 0,
        Failed  = 1
    }
}
