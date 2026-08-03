using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Models;

namespace RetailCore_Securities_Management.Service.Features.EodStageFeature
{
    /// <summary>
    /// Cross-engine EOD orchestration contract. Each engine records its own progress and, before
    /// running, checks that its required predecessor stage(s) completed for the same business date.
    /// Backed by the EodStageCompletion table so the check survives partial upstream failures and
    /// quiet (no-record) days, unlike raw "did an audit row appear" presence checks.
    /// </summary>
    public interface IEodStageService
    {
        /// <summary>Records (or resets) this stage as InProgress for the business date.</summary>
        Task BeginStageAsync(EodStage stage, EocRequestModel model, DateOnly businessDate);

        /// <summary>
        /// Evaluates whether every required predecessor of <paramref name="stage"/> ran to
        /// conclusion (Completed / CompletedWithErrors / NoRecord) for the date. A predecessor
        /// that never ran, is still InProgress, or Failed makes CanRun = false (total-no-run gate).
        /// Predecessors that ran with errors are reported in PartialStages but do NOT block —
        /// the engine is expected to skip only the specific affected records.
        /// </summary>
        Task<EodDependencyCheck> CheckDependenciesAsync(EodStage stage, DateOnly businessDate);

        /// <summary>Finalizes this stage's row with tallies; status is derived unless forced.</summary>
        Task CompleteStageAsync(EodStage stage, EocRequestModel model, DateOnly businessDate, EodStageOutcome outcome);
    }

    public class EodDependencyCheck
    {
        public bool CanRun { get; set; }
        /// <summary>Required predecessors that never ran / are unfinished / failed — these block.</summary>
        public List<string> MissingStages { get; set; } = new();
        /// <summary>Predecessors that completed but with errors — informational, non-blocking.</summary>
        public List<string> PartialStages { get; set; } = new();
        public string Message { get; set; }
    }

    public class EodStageOutcome
    {
        public int Eligible { get; set; }
        public int Processed { get; set; }
        public int Skipped { get; set; }
        public int Failed { get; set; }
        public int Pending { get; set; }
        public string Details { get; set; }

        /// <summary>When set, overrides the derived status.</summary>
        public EodStageStatus? ForcedStatus { get; set; }
        public string FailureReason { get; set; }

        public static EodStageOutcome NoRecord(string details = null) =>
            new() { ForcedStatus = EodStageStatus.NoRecord, Details = details };

        public static EodStageOutcome Failure(string reason) =>
            new() { ForcedStatus = EodStageStatus.Failed, FailureReason = reason };

        public static EodStageOutcome Blocked(string reason) =>
            new() { ForcedStatus = EodStageStatus.BlockedByDependency, FailureReason = reason };
    }
}
