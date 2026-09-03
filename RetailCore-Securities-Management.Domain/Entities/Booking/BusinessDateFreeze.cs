using RetailCore_Securities_Management.Domain.Common;

namespace RetailCore_Securities_Management.Domain.Entities.Booking
{
    /// <summary>
    /// Snapshot & Freeze Engine — the control record for one business date (PRD §7, §14, §15, §25).
    /// One row per BusinessDate (a new SnapshotVersion is stamped on each re-attempt after a
    /// prior Failed run; once FreezeStatus = Frozen the date is locked and re-running is refused).
    /// </summary>
    public class BusinessDateFreeze : BaseEntity
    {
        public Guid RunId { get; set; }
        public string BatchId { get; set; }
        public DateOnly BusinessDate { get; set; }
        public int SnapshotVersion { get; set; }

        public SnapshotStatus SnapshotStatus { get; set; }
        public FreezeStatus FreezeStatus { get; set; }
        public BusinessDateStatus BusinessDateStatus { get; set; }

        // ── §7.1 EOD job completion, one flag per upstream engine ────────────
        public bool EirRecomputeCompleted { get; set; }
        public bool InterestEngineCompleted { get; set; }
        public bool CouponPaymentCompletedOrSkipped { get; set; }
        public bool ValuationCompletedOrNotApplicable { get; set; }
        public bool OciRecyclingCompletedOrNotApplicable { get; set; }
        public bool ImpairmentCompletedOrNotApplicable { get; set; }
        public bool MaturityCompletedOrSkipped { get; set; }

        // ── §7.2-7.5 validation outcomes ──────────────────────────────────────
        public string BlockingExceptions { get; set; }
        public string NonBlockingExceptions { get; set; }
        public bool AccountingEntriesBalanced { get; set; }
        public bool PositionToPortfolioReconciled { get; set; }
        public bool PositionToSubPortfolioReconciled { get; set; }
        public string ReconciliationDetails { get; set; }

        // ── Snapshot counts (§28 Final Output) ────────────────────────────────
        public int PositionSnapshotCount { get; set; }
        public int PortfolioSnapshotCount { get; set; }
        public int SubPortfolioSnapshotCount { get; set; }
        public int GlSnapshotCount { get; set; }

        // ── Freeze ─────────────────────────────────────────────────────────────
        public DateTime? FrozenAt { get; set; }
        public string FrozenBy { get; set; }
        public string FailureReason { get; set; }
    }
}
