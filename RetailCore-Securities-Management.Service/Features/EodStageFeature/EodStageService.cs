using Microsoft.Extensions.Logging;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;

namespace RetailCore_Securities_Management.Service.Features.EodStageFeature
{
    public class EodStageService : IEodStageService
    {
        private readonly IGenericRepository<EodStageCompletion> _repo;
        private readonly ILogger<EodStageService> _logger;

        public EodStageService(IGenericRepository<EodStageCompletion> repo, ILogger<EodStageService> logger)
        {
            _repo = repo;
            _logger = logger;
        }

        /// <summary>
        /// The stage dependency graph. A stage may run only when every predecessor listed here
        /// ran to conclusion for the same business date. Settlement+EIR are one job (the chain
        /// head); Impairment is intentionally absent (no engine exists yet), so nothing depends
        /// on it — otherwise every successor would block forever waiting on a stage that never runs.
        /// </summary>
        private static readonly IReadOnlyDictionary<EodStage, EodStage[]> Dependencies =
            new Dictionary<EodStage, EodStage[]>
            {
                [EodStage.SettlementAndEir] = Array.Empty<EodStage>(),
                [EodStage.InterestEngine]   = new[] { EodStage.SettlementAndEir },
                [EodStage.CouponPayment]    = new[] { EodStage.InterestEngine },
                [EodStage.Valuation]        = new[] { EodStage.InterestEngine },
                [EodStage.OciRecycling]     = new[] { EodStage.Valuation },
                [EodStage.Maturity]         = new[] { EodStage.Valuation, EodStage.InterestEngine },
                [EodStage.SnapshotFreeze]   = new[]
                {
                    EodStage.SettlementAndEir, EodStage.InterestEngine, EodStage.CouponPayment,
                    EodStage.Valuation, EodStage.OciRecycling, EodStage.Maturity
                },
            };

        // A predecessor counts as "ran to conclusion" in any of these states.
        private static readonly HashSet<EodStageStatus> SatisfiedStates = new()
        {
            EodStageStatus.Completed,
            EodStageStatus.CompletedWithErrors,
            EodStageStatus.NoRecord
        };

        public async Task BeginStageAsync(EodStage stage, EocRequestModel model, DateOnly businessDate)
        {
            try
            {
                var existing = await _repo.GetBy(x => x.Stage == stage && x.BusinessDate == businessDate && !x.Deleted);
                if (existing == null)
                {
                    await _repo.AddAsync(new EodStageCompletion
                    {
                        Id = Guid.NewGuid(),
                        RunId = model.eocRunId,
                        BatchId = model.eocRunId.ToString(),
                        BusinessDate = businessDate,
                        Stage = stage,
                        Status = EodStageStatus.InProgress,
                        StartedAt = DateTime.UtcNow,
                        Created_By = Environment.GetEnvironmentVariable(EnvNames.EodUser) ?? "SYSTEM"
                    });
                }
                else
                {
                    existing.RunId = model.eocRunId;
                    existing.BatchId = model.eocRunId.ToString();
                    existing.Status = EodStageStatus.InProgress;
                    existing.StartedAt = DateTime.UtcNow;
                    existing.CompletedAt = null;
                    existing.TotalEligible = existing.TotalProcessed = existing.TotalSkipped =
                        existing.TotalFailed = existing.TotalPending = 0;
                    existing.FailureReason = null;
                    existing.Details = null;
                    await _repo.UpdateAsync(existing);
                }
            }
            catch (Exception ex)
            {
                // Stage bookkeeping must never break the engine itself.
                _logger.LogError(ex, "EodStage: BeginStageAsync failed for {Stage} on {Date}", stage, businessDate);
            }
        }

        public async Task<EodDependencyCheck> CheckDependenciesAsync(EodStage stage, DateOnly businessDate)
        {
            var result = new EodDependencyCheck { CanRun = true };
            try
            {
                if (!Dependencies.TryGetValue(stage, out var required) || required.Length == 0)
                {
                    result.Message = $"{stage} has no upstream dependencies.";
                    return result;
                }

                foreach (var dep in required)
                {
                    var row = await _repo.GetBy(x => x.Stage == dep && x.BusinessDate == businessDate && !x.Deleted);

                    if (row == null)
                    {
                        result.MissingStages.Add($"{dep} (never ran for {businessDate})");
                    }
                    else if (!SatisfiedStates.Contains(row.Status))
                    {
                        result.MissingStages.Add($"{dep} ({row.Status})");
                    }
                    else if (row.Status == EodStageStatus.CompletedWithErrors)
                    {
                        result.PartialStages.Add(
                            $"{dep} (CompletedWithErrors: {row.TotalFailed} failed, {row.TotalPending} pending)");
                    }
                }

                result.CanRun = result.MissingStages.Count == 0;
                result.Message = result.CanRun
                    ? (result.PartialStages.Count == 0
                        ? $"All dependencies for {stage} satisfied."
                        : $"Dependencies for {stage} satisfied, with upstream partials: {string.Join("; ", result.PartialStages)}")
                    : $"{stage} blocked — upstream not complete: {string.Join("; ", result.MissingStages)}";
            }
            catch (Exception ex)
            {
                // If the check itself errors, fail safe by allowing the run (engines keep their
                // own per-record guards) but surface the problem loudly.
                _logger.LogError(ex, "EodStage: CheckDependenciesAsync failed for {Stage} on {Date}", stage, businessDate);
                result.CanRun = true;
                result.Message = $"Dependency check errored ({ex.Message}); proceeding without gate.";
            }
            return result;
        }

        public async Task CompleteStageAsync(EodStage stage, EocRequestModel model, DateOnly businessDate, EodStageOutcome outcome)
        {
            try
            {
                var status = outcome.ForcedStatus ?? DeriveStatus(outcome);

                var row = await _repo.GetBy(x => x.Stage == stage && x.BusinessDate == businessDate && !x.Deleted);
                if (row == null)
                {
                    // BeginStage was skipped or lost — create the row directly so the record still exists.
                    await _repo.AddAsync(new EodStageCompletion
                    {
                        Id = Guid.NewGuid(),
                        RunId = model.eocRunId,
                        BatchId = model.eocRunId.ToString(),
                        BusinessDate = businessDate,
                        Stage = stage,
                        Status = status,
                        StartedAt = DateTime.UtcNow,
                        CompletedAt = DateTime.UtcNow,
                        TotalEligible = outcome.Eligible,
                        TotalProcessed = outcome.Processed,
                        TotalSkipped = outcome.Skipped,
                        TotalFailed = outcome.Failed,
                        TotalPending = outcome.Pending,
                        FailureReason = outcome.FailureReason,
                        Details = outcome.Details,
                        Created_By = Environment.GetEnvironmentVariable(EnvNames.EodUser) ?? "SYSTEM"
                    });
                    return;
                }

                row.RunId = model.eocRunId;
                row.Status = status;
                row.CompletedAt = DateTime.UtcNow;
                row.TotalEligible = outcome.Eligible;
                row.TotalProcessed = outcome.Processed;
                row.TotalSkipped = outcome.Skipped;
                row.TotalFailed = outcome.Failed;
                row.TotalPending = outcome.Pending;
                row.FailureReason = outcome.FailureReason;
                row.Details = outcome.Details;
                await _repo.UpdateAsync(row);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "EodStage: CompleteStageAsync failed for {Stage} on {Date}", stage, businessDate);
            }
        }

        private static EodStageStatus DeriveStatus(EodStageOutcome o)
        {
            var touched = o.Eligible + o.Processed + o.Skipped + o.Failed + o.Pending;
            if (touched == 0) return EodStageStatus.NoRecord;
            if (o.Failed > 0 || o.Pending > 0) return EodStageStatus.CompletedWithErrors;
            return EodStageStatus.Completed;
        }
    }
}
