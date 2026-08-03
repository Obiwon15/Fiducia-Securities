using RetailCore_Securities_Management.Domain.Common;

namespace RetailCore_Securities_Management.Domain.Entities.Booking
{
    /// <summary>
    /// Records the outcome of one EOD engine (stage) for one business date.
    /// One current row per (Stage, BusinessDate) — re-running a stage updates the same row and
    /// bumps RunId. This is the contract successors read to decide whether the previous stage
    /// completed, and the source the activity log uses to report what is still pending.
    ///
    /// Written by every engine via IEodStageService: BeginStageAsync at start, CompleteStageAsync
    /// (or the failure/blocked variants) at each terminal point.
    /// </summary>
    public class EodStageCompletion : BaseEntity
    {
        public Guid RunId { get; set; }
        public string BatchId { get; set; }
        public DateOnly BusinessDate { get; set; }

        public EodStage Stage { get; set; }
        public EodStageStatus Status { get; set; }

        // ── Record tallies for this stage/date ───────────────────────────────
        public int TotalEligible { get; set; }
        public int TotalProcessed { get; set; }
        public int TotalSkipped { get; set; }
        public int TotalFailed { get; set; }
        /// <summary>Records deferred because their own upstream input was missing/failed.</summary>
        public int TotalPending { get; set; }

        // ── Timing ────────────────────────────────────────────────────────────
        public DateTime StartedAt { get; set; }
        public DateTime? CompletedAt { get; set; }

        // ── Diagnostics ──────────────────────────────────────────────────────
        /// <summary>Set when Status is Failed or BlockedByDependency.</summary>
        public string FailureReason { get; set; }
        /// <summary>Free-text/JSON summary of what was pending or why records were skipped.</summary>
        public string Details { get; set; }
    }
}
