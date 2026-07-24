using RetailCore_Securities_Management.Domain.Models;

namespace RetailCore_Securities_Management.Service.Features.EirRecomputeFeature
{
    /// <summary>
    /// Phase 3 of the EOD Settlement Batch.
    /// Recomputes the Effective Interest Rate (EIR) for every holding where
    /// EIR_Recompute_Flag = true (set by Phase 1 on BUY settlement).
    ///
    /// PRD: EIR Recompute Engine — runs after Trade Settlement Batch completes.
    /// Scope: FVPL / FVOCI / HTM long holdings only. Shorts excluded.
    /// </summary>
    public interface IEirRecomputeService
    {
        /// <summary>
        /// Process all holdings flagged for EIR recompute.
        /// Must be called after Phase 1 (settlement) and Phase 2 (sub-portfolio aggregation)
        /// have committed, so that BookValue and FaceValue reflect the final post-settlement state.
        /// </summary>
        /// <param name="businessDate">The EOD business date (today's settlement date).</param>
        /// <param name="batchId">The parent settlement batch ID for audit linkage.</param>
        /// <param name="model">
        /// The caller's EOC request context, used only to publish this run to the external EOC
        /// activity log. Nullable and optional to match SettlementProcessor.ProcessAsync's own
        /// model — when the caller (e.g. the cron-scheduled recurring job) has none, EOC
        /// publishing is silently skipped, same as Settlement's own LogBatchCompletion already does.
        /// </param>
        Task<EirRecomputeResult> RecomputeAsync(DateOnly businessDate, string batchId, EocRequestModel? model = null);
    }

    public class EirRecomputeResult
    {
        public int SuccessCount  { get; set; }
        public int FailedCount   { get; set; }
        public int SkippedCount  { get; set; }
        public List<string> FailureDetails { get; set; } = new();
    }
}
