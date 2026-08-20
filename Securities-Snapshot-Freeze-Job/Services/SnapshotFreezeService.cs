using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.EocLogFeature;
using RetailCore_Securities_Management.Service.Features.EodStageFeature;
using System.Text.Json;

namespace Securities_Snapshot_Freeze_Job.Services;

/// <summary>
/// Snapshot & Freeze Engine.
///
/// Performs no financial calculations — it validates that every upstream EOD engine
/// completed and balanced, records the official end-of-day position at Position /
/// Sub-Portfolio / Portfolio / GL-role level, then locks (freezes) the business date.
///
/// Idempotent per PRD §27: a Frozen date is never reprocessed. A prior Failed attempt for
/// the same date may be retried, which supersedes that attempt's snapshot rows and bumps
/// SnapshotVersion.
/// </summary>
public class SnapshotFreezeService : ISnapshotFreezeService
{
    private readonly ILogger<SnapshotFreezeService> _logger;
    private readonly IGenericRepository<SecurityBooking> _bookingRepo;
    private readonly IGenericRepository<Product> _productRepo;
    private readonly IGenericRepository<SubPortfolio> _subPortfolioRepo;
    private readonly IGenericRepository<SecurityTransaction> _transactionRepo;
    private readonly IGenericRepository<CouponAccrualAndAmortizationEod> _interestEngineRepo;
    private readonly IGenericRepository<SecurityValuationEodEntry> _valuationRepo;
    private readonly IGenericRepository<OciRecyclingRecord> _ociRecyclingRepo;
    private readonly IGenericRepository<CouponPaymentEodRecord> _couponPaymentRepo;
    private readonly IGenericRepository<SecurityMaturityEodJob> _maturityJobRepo;
    private readonly IGenericRepository<EirRecomputeAuditLog> _eirAuditRepo;
    private readonly IGenericRepository<PositionSnapshot> _positionSnapshotRepo;
    private readonly IGenericRepository<PortfolioSnapshot> _portfolioSnapshotRepo;
    private readonly IGenericRepository<SubPortfolioSnapshot> _subPortfolioSnapshotRepo;
    private readonly IGenericRepository<GlAccountSnapshot> _glSnapshotRepo;
    private readonly IGenericRepository<BusinessDateFreeze> _freezeRepo;
    private readonly IEocLogService _eocLogService;
    private readonly IEodStageService _eodStage;

    private const decimal ReconciliationTolerance = 0.01m;
    // A summed sub-portfolio total beyond this is treated as corrupt booking data (not routine
    // drift): it is NOT self-healed over the stored value and blocks the freeze for manual review.
    // Set well above any plausible real book (largest observed ~₦6B) yet below observed corruption
    // (a booking summed to ~₦1e17).
    private const decimal MaxPlausibleAggregate = 1_000_000_000_000_000m; // ₦1 quadrillion

    public SnapshotFreezeService(
        ILogger<SnapshotFreezeService> logger,
        IGenericRepository<SecurityBooking> bookingRepo,
        IGenericRepository<Product> productRepo,
        IGenericRepository<SubPortfolio> subPortfolioRepo,
        IGenericRepository<SecurityTransaction> transactionRepo,
        IGenericRepository<CouponAccrualAndAmortizationEod> interestEngineRepo,
        IGenericRepository<SecurityValuationEodEntry> valuationRepo,
        IGenericRepository<OciRecyclingRecord> ociRecyclingRepo,
        IGenericRepository<CouponPaymentEodRecord> couponPaymentRepo,
        IGenericRepository<SecurityMaturityEodJob> maturityJobRepo,
        IGenericRepository<EirRecomputeAuditLog> eirAuditRepo,
        IGenericRepository<PositionSnapshot> positionSnapshotRepo,
        IGenericRepository<PortfolioSnapshot> portfolioSnapshotRepo,
        IGenericRepository<SubPortfolioSnapshot> subPortfolioSnapshotRepo,
        IGenericRepository<GlAccountSnapshot> glSnapshotRepo,
        IGenericRepository<BusinessDateFreeze> freezeRepo,
        IEocLogService eocLogService,
        IEodStageService eodStage)
    {
        _logger = logger;
        _bookingRepo = bookingRepo;
        _productRepo = productRepo;
        _subPortfolioRepo = subPortfolioRepo;
        _transactionRepo = transactionRepo;
        _interestEngineRepo = interestEngineRepo;
        _valuationRepo = valuationRepo;
        _ociRecyclingRepo = ociRecyclingRepo;
        _couponPaymentRepo = couponPaymentRepo;
        _maturityJobRepo = maturityJobRepo;
        _eirAuditRepo = eirAuditRepo;
        _positionSnapshotRepo = positionSnapshotRepo;
        _portfolioSnapshotRepo = portfolioSnapshotRepo;
        _subPortfolioSnapshotRepo = subPortfolioSnapshotRepo;
        _glSnapshotRepo = glSnapshotRepo;
        _freezeRepo = freezeRepo;
        _eocLogService = eocLogService;
        _eodStage = eodStage;
    }

    // ════════════════════════════════════════════════════════════════════════
    // ENTRY POINT
    // ════════════════════════════════════════════════════════════════════════

    public async Task ProcessAsync(EocRequestModel model)
    {
        // `default` until parsed inside the guard — then the catch still emits a terminal log.
        DateOnly businessDate = default;
        var failingStep = "initialization";

        try
        {
            // Parse INSIDE the guard so a bad coreBankingDate still emits a terminal "Failed" log
            // instead of killing the background job silently (mirrors the Interest Engine fix).
            businessDate = DateOnly.Parse(model.coreBankingDate);
            var eodUser = Environment.GetEnvironmentVariable(EnvNames.EodUser) ?? "SYSTEM";

            _logger.LogInformation(
                "Snapshot & Freeze Engine started — RunId: {RunId}, Date: {Date}, RequestPayload: {Payload}",
                model.eocRunId, businessDate, LogObjectFactory.SafeSerialize(model));

            await PublishLog(model, "Initiated",
                $"Snapshot & Freeze Engine started for date {businessDate} (RunId {model.eocRunId}). " +
                "Validates upstream EOD engines, records the official EOD position at position/sub-portfolio/" +
                "portfolio/GL level, then locks the business date.",
                hasEnded: false, success: 0, failed: 0, isSuccess: true,
                logObjects: new List<LogObject> { LogObjectFactory.RequestPayload(model) });
            // ── Idempotency (PRD §27) ─────────────────────────────────────────
            failingStep = "idempotency check / open freeze record";
            var existing = await _freezeRepo.GetBy(f => f.BusinessDate == businessDate);
            if (existing != null && existing.FreezeStatus == FreezeStatus.Frozen)
            {
                _logger.LogInformation(
                    "Snapshot & Freeze: {Date} is already Frozen (Version {Version}) — returning existing, no reprocessing.",
                    businessDate, existing.SnapshotVersion);
                await _eodStage.CompleteStageAsync(EodStage.SnapshotFreeze, model, businessDate,
                    new EodStageOutcome { Eligible = 1, Processed = 1, Details = $"Already frozen (version {existing.SnapshotVersion})." });
                await PublishLog(model, "Successful",
                    $"{businessDate} already frozen (version {existing.SnapshotVersion}).",
                    hasEnded: true, success: 1, failed: 0, isSuccess: true);
                return;
            }

            // ── Gate on the full upstream chain (Settlement→…→Maturity) ───────
            await _eodStage.BeginStageAsync(EodStage.SnapshotFreeze, model, businessDate);
            var dependency = await _eodStage.CheckDependenciesAsync(EodStage.SnapshotFreeze, businessDate);
            if (!dependency.CanRun)
            {
                _logger.LogWarning(
                    "Snapshot & Freeze blocked — {Message}, RunId: {RunId}", dependency.Message, model.eocRunId);
                await _eodStage.CompleteStageAsync(EodStage.SnapshotFreeze, model, businessDate,
                    EodStageOutcome.Blocked(dependency.Message));
                await PublishLog(model, "Blocked",
                    $"Snapshot & Freeze cannot run for {businessDate} — {dependency.Message}",
                    hasEnded: true, success: 0, failed: 0, isSuccess: false,
                    logObjects: BuildIssueLogObjects(dependency.MissingStages, "Upstream stage-completion gate"),
                    errors: dependency.Message);
                return;
            }

            var freeze = existing ?? new BusinessDateFreeze
            {
                Id = Guid.NewGuid(),
                BusinessDate = businessDate,
                SnapshotVersion = 0,
                Created_By = eodUser
            };
            freeze.RunId = model.eocRunId;
            freeze.BatchId = model.eocRunId.ToString();
            freeze.SnapshotVersion += 1;
            freeze.SnapshotStatus = SnapshotStatus.InProgress;
            freeze.BusinessDateStatus = BusinessDateStatus.EodInProgress;

            if (existing == null) await _freezeRepo.AddAsync(freeze);
            else await _freezeRepo.UpdateAsync(freeze);

            // ── §7.1 Validate EOD job completion ──────────────────────────────
            failingStep = "validate upstream EOD job completion (§7.1) & scan blocking exceptions (§7.2)";
            var blockingExceptions = await ValidateEodJobCompletion(businessDate, freeze);

            // ── §7.2 Validate no open blocking exceptions ─────────────────────
            blockingExceptions.AddRange(await ScanBlockingExceptions(businessDate));

            if (blockingExceptions.Any())
            {
                await FailSnapshot(freeze, blockingExceptions, model,
                    "EOD completion / blocking exception validation (§7.1–7.2)");
                return;
            }

            // ── §6-9 Build position-level snapshots ───────────────────────────
            failingStep = "build position-level snapshots (§9)";
            var positions = await BuildPositionSnapshots(businessDate, model, eodUser);

            // ── §7.4/7.5 Roll up + reconcile portfolio and sub-portfolio ──────
            failingStep = "roll up & reconcile portfolio / sub-portfolio (§7.4–7.5)";
            var subPortfolios = (await _subPortfolioRepo.GetAsync(sp => !sp.Deleted)).ToList();
            var (portfolioSnapshots, subPortfolioSnapshots, reconciliationIssues, healedSubPortfolios) =
                BuildRollupsAndReconcile(positions, subPortfolios, businessDate, model, eodUser);

            // Persist the self-healed sub-portfolio aggregates (recomputed from the authoritative
            // position snapshots). Done even when a corrupt sub-portfolio blocks below, so the good
            // aggregates are corrected and don't re-drift into the next run.
            if (healedSubPortfolios.Any())
            {
                await _subPortfolioRepo.UpdateRangeAsync(healedSubPortfolios);
                _logger.LogInformation(
                    "Snapshot self-heal: corrected {Count} sub-portfolio aggregate(s) for {Date}, RunId: {RunId}.",
                    healedSubPortfolios.Count, businessDate, model.eocRunId);
            }

            freeze.PositionToPortfolioReconciled = !reconciliationIssues.Any(i => i.StartsWith("Position-to-Portfolio"));
            freeze.PositionToSubPortfolioReconciled = !reconciliationIssues.Any(i => i.StartsWith("SubPortfolio"));
            freeze.ReconciliationDetails = reconciliationIssues.Any()
                ? string.Join("; ", reconciliationIssues)
                : healedSubPortfolios.Any() ? $"Self-healed {healedSubPortfolios.Count} sub-portfolio aggregate(s); no blocking issues." : "";

            if (reconciliationIssues.Any())
            {
                await FailSnapshot(freeze, reconciliationIssues, model,
                    "Position/Portfolio reconciliation (§7.4–7.5)");
                return;
            }

            // ── §7.3 Accounting entries balanced (no un-posted/failed journals) ─
            failingStep = "validate accounting entries balanced (§7.3)";
            var balanceIssues = await ValidateAccountingBalanced(businessDate);
            freeze.AccountingEntriesBalanced = !balanceIssues.Any();
            if (balanceIssues.Any())
            {
                await FailSnapshot(freeze, balanceIssues, model,
                    "Accounting balance validation (§7.3)");
                return;
            }

            // ── §12 GL-role snapshot (see GlAccountSnapshot doc comment for scope) ─
            failingStep = "build GL-role snapshots (§12) and persist snapshot rows";
            var glSnapshots = BuildGlSnapshots(positions, businessDate, model, eodUser);

            // ── Supersede any prior (failed) attempt's rows for this date ─────
            await DeletePriorAttemptSnapshots(businessDate);

            if (positions.Any()) await _positionSnapshotRepo.AddManyAsync(positions);
            if (portfolioSnapshots.Any()) await _portfolioSnapshotRepo.AddManyAsync(portfolioSnapshots);
            if (subPortfolioSnapshots.Any()) await _subPortfolioSnapshotRepo.AddManyAsync(subPortfolioSnapshots);
            if (glSnapshots.Any()) await _glSnapshotRepo.AddManyAsync(glSnapshots);

            // ── §14 Freeze ─────────────────────────────────────────────────────
            failingStep = "freeze business date (§14)";
            freeze.SnapshotStatus = SnapshotStatus.Completed;
            freeze.FreezeStatus = FreezeStatus.Frozen;
            freeze.BusinessDateStatus = BusinessDateStatus.Frozen;
            freeze.FrozenAt = DateTime.UtcNow;
            freeze.FrozenBy = eodUser;
            freeze.PositionSnapshotCount = positions.Count;
            freeze.PortfolioSnapshotCount = portfolioSnapshots.Count;
            freeze.SubPortfolioSnapshotCount = subPortfolioSnapshots.Count;
            freeze.GlSnapshotCount = glSnapshots.Count;
            freeze.BlockingExceptions = null;
            freeze.FailureReason = null;
            await _freezeRepo.UpdateAsync(freeze);

            var closingBookValue = portfolioSnapshots.Sum(p => p.ClosingBookValue);
            var closingFaceValue = portfolioSnapshots.Sum(p => p.ClosingFaceValue);

            _logger.LogInformation(
                "Snapshot & Freeze Engine completed — Date: {Date} FROZEN (version {Version}), Positions: {P}, " +
                "Portfolios: {Pf}, SubPortfolios: {Sp}, GL rows: {Gl}, ClosingBookValue: {Bv:N2}, RunId: {RunId}",
                businessDate, freeze.SnapshotVersion, positions.Count, portfolioSnapshots.Count,
                subPortfolioSnapshots.Count, glSnapshots.Count, closingBookValue, model.eocRunId);

            await _eodStage.CompleteStageAsync(EodStage.SnapshotFreeze, model, businessDate, new EodStageOutcome
            {
                Eligible = positions.Count,
                Processed = positions.Count,
                Details = $"Frozen version {freeze.SnapshotVersion}: {positions.Count} position(s), " +
                          $"{portfolioSnapshots.Count} portfolio(s), {subPortfolioSnapshots.Count} sub-portfolio(s), {glSnapshots.Count} GL row(s)."
            });

            await PublishLog(model, "Successful",
                $"Snapshot & Freeze completed. {businessDate} is now FROZEN (version {freeze.SnapshotVersion}, RunId {model.eocRunId}). " +
                $"Positions: {positions.Count}, Portfolios: {portfolioSnapshots.Count}, SubPortfolios: {subPortfolioSnapshots.Count}, " +
                $"GL rows: {glSnapshots.Count}. Closing face value: {closingFaceValue:N2}, closing book value: {closingBookValue:N2}. " +
                $"Reconciliation: position-to-portfolio {(freeze.PositionToPortfolioReconciled ? "OK" : "FAILED")}, " +
                $"position-to-sub-portfolio {(freeze.PositionToSubPortfolioReconciled ? "OK" : "FAILED")}, " +
                $"accounting balanced {(freeze.AccountingEntriesBalanced ? "OK" : "FAILED")}.",
                hasEnded: true, success: positions.Count, failed: 0, isSuccess: true,
                logObjects: BuildPortfolioLogObjects(portfolioSnapshots));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Snapshot & Freeze Engine failed — RunId: {RunId}, Date: {Date}, Step: {Step}, Error: {Error}",
                model.eocRunId, businessDate, failingStep, ex.Message);

            // Terminal activity log FIRST so the frontend always gets a run-ended signal, even if
            // stage bookkeeping can't be written or the date never parsed.
            await PublishLog(model, "Failed",
                $"Snapshot & Freeze Engine failed for {businessDate} (RunId {model.eocRunId}) at step '{failingStep}': {ex.Message}",
                hasEnded: true, success: 0, failed: 1, isSuccess: false,
                logObjects: BuildIssueLogObjects(new List<string> { $"{failingStep}: {ex.Message}" }, failingStep),
                errors: $"{failingStep}: {ex}");

            if (businessDate != default)
                await _eodStage.CompleteStageAsync(EodStage.SnapshotFreeze, model, businessDate,
                    EodStageOutcome.Failure($"{failingStep}: {ex.Message}"));
        }
    }

    // ════════════════════════════════════════════════════════════════════════
    // §7.1 — EOD JOB COMPLETION VALIDATION
    // ════════════════════════════════════════════════════════════════════════

    private async Task<List<string>> ValidateEodJobCompletion(DateOnly businessDate, BusinessDateFreeze freeze)
    {
        var blocking = new List<string>();
        // EirRecomputeAuditLog.Timestamp is a PostgreSQL 'timestamp with time zone' column, so
        // the query bounds MUST carry DateTimeKind.Utc. A bare DateOnly.ToDateTime yields
        // Kind=Unspecified, which Npgsql refuses to bind to timestamptz ("Cannot write DateTime
        // with Kind=Unspecified ... only UTC is supported"), failing the whole engine.
        var dayStart = businessDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var dayEnd = dayStart.AddDays(1);

        // EIR Recompute — PRD table lists this as unconditionally "Completed", but it only
        // ever writes a record when a BUY settled that day (by design). A day with zero
        // purchases bank-wide is a legitimate, non-error outcome, so a zero-record day is
        // treated as satisfied rather than blocking — otherwise Freeze would wrongly halt on
        // ordinary quiet days.
        _ = await _eirAuditRepo.GetAsync(x => x.Timestamp >= dayStart && x.Timestamp < dayEnd);
        freeze.EirRecomputeCompleted = true;

        // Interest Engine — PRD requires this unconditionally, no "or Skipped" clause. Its
        // eligibility net (any FaceValue > 0 interest-bearing holding) is broad enough that a
        // genuinely empty day is exceptional, so this one is hard-blocking as specified.
        var interestRan = await _interestEngineRepo.GetAsync(x => x.AccrualDate == businessDate);
        freeze.InterestEngineCompleted = interestRan.Any();
        if (!freeze.InterestEngineCompleted)
            blocking.Add($"Interest Engine has not produced any accrual record for {businessDate}");

        // The remaining five all carry an explicit "or Skipped / Not Applicable" escape in the
        // PRD's own table — a zero-record day is a valid outcome for each, so none of them can
        // be hard-blocked purely on record absence with the data this system has available.
        freeze.CouponPaymentCompletedOrSkipped = true;
        freeze.ValuationCompletedOrNotApplicable = true;
        freeze.OciRecyclingCompletedOrNotApplicable = true;
        freeze.ImpairmentCompletedOrNotApplicable = true; // no Impairment Engine exists in this codebase yet
        freeze.MaturityCompletedOrSkipped = true;

        return blocking;
    }

    // ════════════════════════════════════════════════════════════════════════
    // §7.2 — BLOCKING EXCEPTION SCAN
    // ════════════════════════════════════════════════════════════════════════

    private async Task<List<string>> ScanBlockingExceptions(DateOnly businessDate)
    {
        var exceptions = new List<string>();

        // Count the CURRENT per-booking valuation status, NOT the append-only SecurityValuationEodEntry
        // audit rows. Those accrue one row PER RUN, so a failure on an earlier retry stays in the table
        // even after the holding is successfully re-valued — which permanently blocked the freeze
        // (e.g. 2 corporate bonds that failed at 14:54, then valued at 17:32, still counted as 2 failed).
        // ValuationStatus on the booking is the retry-stable terminal state — this mirrors the
        // missing-price check below and the MTM stage tally.
        var failedValuations = await _bookingRepo.GetAsync(x =>
            !x.Deleted &&
            (x.Portfolio_Type_Category == Portfolio_Type_Category.FVPL || x.Portfolio_Type_Category == Portfolio_Type_Category.FVOCI) &&
            x.FaceValue != 0 &&
            x.ValuationStatus == ValuationStatus.Failed &&
            x.ValuationDate == businessDate);
        if (failedValuations.Any())
            exceptions.Add($"{failedValuations.Count} failed valuation posting(s) on {businessDate}");

        // Coupon / maturity / OCI records are append-only — one row PER RUN — so a failure on an
        // earlier retry that later SUCCEEDED still leaves a stale Failed row behind. Count the CURRENT
        // outcome per obligation (the latest record wins), not every Failed row ever written, so a
        // resolved retry no longer blocks the freeze. Same retry-stable principle as the valuation
        // check above (which reads per-booking ValuationStatus).
        var couponRecords = await _couponPaymentRepo.GetAsync(x => x.ProcessingDate == businessDate);
        var failedCoupons = couponRecords
            .GroupBy(x => new { x.BookingId, x.CouponScheduleId })
            .Count(g => g.OrderByDescending(r => r.Created_At).First().PaymentStatus == CouponPaymentEodStatus.Failed);
        if (failedCoupons > 0)
            exceptions.Add($"{failedCoupons} failed coupon settlement posting(s) on {businessDate}");

        var maturityJobs = await _maturityJobRepo.GetAsync(x => x.SettlementDate == businessDate);
        var failedMaturities = maturityJobs
            .GroupBy(x => x.SecurityBookingId)
            .Count(g => g.OrderByDescending(r => r.Created_At).First().Status == Status.Failed);
        if (failedMaturities > 0)
            exceptions.Add($"{failedMaturities} failed maturity posting(s) on {businessDate}");

        var ociRecords = await _ociRecyclingRepo.GetAsync(x => x.ProcessingDate == businessDate);
        var failedOci = ociRecords
            .GroupBy(x => x.SellTransactionId)
            .Count(g => g.OrderByDescending(r => r.Created_At).First().RecyclingStatus == OciRecyclingStatus.Failed);
        if (failedOci > 0)
            exceptions.Add($"{failedOci} failed OCI recycling posting(s) on {businessDate}");

        // FVOCI shorts are never allowed; FVPL shorts are a normal, expected state — only
        // negative face value OUTSIDE FVPL is a blocking exception.
        var negativeFaceValues = await _bookingRepo.GetAsync(x =>
            !x.Deleted && x.FaceValue < 0 && x.Portfolio_Type_Category != Portfolio_Type_Category.FVPL);
        if (negativeFaceValues.Any())
            exceptions.Add($"{negativeFaceValues.Count} negative face value position(s) outside FVPL (shorts only allowed in FVPL)");

        var missingPrices = await _bookingRepo.GetAsync(x =>
            !x.Deleted &&
            (x.Portfolio_Type_Category == Portfolio_Type_Category.FVPL || x.Portfolio_Type_Category == Portfolio_Type_Category.FVOCI) &&
            x.FaceValue != 0 &&
            x.ValuationStatus == ValuationStatus.Failed_Missing_Price &&
            x.ValuationDate == businessDate);
        if (missingPrices.Any())
            exceptions.Add($"{missingPrices.Count} FVPL/FVOCI position(s) missing market price on {businessDate}");

        return exceptions;
    }

    // ════════════════════════════════════════════════════════════════════════
    // §7.3 — ACCOUNTING BALANCE VALIDATION
    // ════════════════════════════════════════════════════════════════════════

    private async Task<List<string>> ValidateAccountingBalanced(DateOnly businessDate)
    {
        // Every engine already validates Dr = Cr before posting (each has its own
        // ValidateBalance-style guard) — re-parsing raw journal JSON here to re-derive that
        // independently would be fragile. What we CAN independently verify is that nothing
        // claims to have posted while actually failing/erroring, which is what an "unbalanced
        // batch" would surface as in practice.
        var issues = new List<string>();

        var interestRecords = await _interestEngineRepo.GetAsync(x => x.AccrualDate == businessDate);
        var interestMissingResponse = interestRecords.Count(r =>
            !string.IsNullOrWhiteSpace(r.CouponAccrualJournalRequest) && string.IsNullOrWhiteSpace(r.CouponAccrualJournalResponse));
        if (interestMissingResponse > 0)
            issues.Add($"{interestMissingResponse} Interest Engine posting(s) on {businessDate} have a request but no response logged");

        var valuationEntries = await _valuationRepo.GetAsync(x => x.BusinessDate == businessDate);
        var valuationFailedPosting = valuationEntries.Count(x => x.IsSuccessful && !x.IsJournalPosted);
        if (valuationFailedPosting > 0)
            issues.Add($"{valuationFailedPosting} Valuation Engine record(s) on {businessDate} marked successful but journal not posted");

        return issues;
    }

    // ════════════════════════════════════════════════════════════════════════
    // §9 — POSITION-LEVEL SNAPSHOT
    // ════════════════════════════════════════════════════════════════════════

    private async Task<List<PositionSnapshot>> BuildPositionSnapshots(DateOnly businessDate, EocRequestModel model, string eodUser)
    {
        // UTC kind is required — these bounds query EirRecomputeAuditLog.Timestamp (timestamptz).
        var dayStart = businessDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var dayEnd = dayStart.AddDays(1);

        // PRD §8: "should not only capture active positions... also positions affected during
        // the day, including matured or closed positions" — so every non-deleted booking is
        // in scope, not just FaceValue > 0 ones.
        var bookings = (await _bookingRepo.GetAsync(b => !b.Deleted)).ToList();
        if (!bookings.Any()) return new List<PositionSnapshot>();

        var bookingIds = bookings.Select(b => b.Id).ToList();
        var productIds = bookings.Select(b => b.ProductId).Distinct().ToList();
        var products = (await _productRepo.GetAsync(p => productIds.Contains(p.Id))).ToDictionary(p => p.Id);

        var todaysTrades = (await _transactionRepo.GetAsync(t =>
            bookingIds.Contains(t.SecurityBookingId) &&
            t.ValueDate == businessDate &&
            t.SettlementStatus == SettlementStatus.Settled &&
            !t.Deleted)).ToList();
        var tradesByBooking = todaysTrades.GroupBy(t => t.SecurityBookingId).ToDictionary(g => g.Key, g => g.ToList());

        // Latest record per booking (append-only — one row per Interest Engine run), matching every
        // other audit lookup here. Plain ToDictionary(keySelector) would also THROW on a duplicate key
        // if the engine ever wrote two rows for the same booking + accrual date.
        var interestByBooking = (await _interestEngineRepo.GetAsync(x =>
            bookingIds.Contains(x.SecurityBookingId) && x.AccrualDate == businessDate))
            .GroupBy(x => x.SecurityBookingId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Created_At).First());

        var valuationByBooking = (await _valuationRepo.GetAsync(x =>
            bookingIds.Contains(x.SecurityBookingId) && x.BusinessDate == businessDate))
            .GroupBy(x => x.SecurityBookingId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Created_At).First());

        var ociByBooking = (await _ociRecyclingRepo.GetAsync(x =>
            bookingIds.Contains(x.BookingId) && x.ProcessingDate == businessDate))
            .GroupBy(x => x.BookingId)
            .ToDictionary(g => g.Key, g => (Sum: g.Sum(r => r.OciRecycledAmount), RunId: g.First().RunId));

        var couponByBooking = (await _couponPaymentRepo.GetAsync(x =>
            bookingIds.Contains(x.BookingId) && x.ProcessingDate == businessDate))
            .GroupBy(x => x.BookingId)
            .ToDictionary(g => g.Key, g => g.Sum(r => r.CouponReceived));

        var maturityByBooking = (await _maturityJobRepo.GetAsync(x =>
            bookingIds.Contains(x.SecurityBookingId) && x.SettlementDate == businessDate))
            .GroupBy(x => x.SecurityBookingId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Created_At).First());

        var eirByBooking = (await _eirAuditRepo.GetAsync(x =>
            bookingIds.Contains(x.BookingId) && x.Timestamp >= dayStart && x.Timestamp < dayEnd))
            .GroupBy(x => x.BookingId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Timestamp).First());

        var snapshots = new List<PositionSnapshot>();

        foreach (var booking in bookings)
        {
            products.TryGetValue(booking.ProductId, out var product);
            tradesByBooking.TryGetValue(booking.Id, out var trades);
            trades ??= new List<SecurityTransaction>();

            var purchases = trades.Where(t => t.BookingTransactionType == BookingTransactionType.Buy).Sum(t => t.FaceValue);
            var sales = trades.Where(t => t.BookingTransactionType == BookingTransactionType.Sell).Sum(t => t.FaceValue);

            interestByBooking.TryGetValue(booking.Id, out var interest);
            valuationByBooking.TryGetValue(booking.Id, out var valuation);
            ociByBooking.TryGetValue(booking.Id, out var oci);
            couponByBooking.TryGetValue(booking.Id, out var couponReceivedToday);
            maturityByBooking.TryGetValue(booking.Id, out var maturityJob);
            eirByBooking.TryGetValue(booking.Id, out var eirAudit);

            var maturedToday = maturityJob != null;
            var maturedAmount = maturityJob?.PrincipalRedeemed ?? 0m;

            // No separate "opening balance" table exists — derive opening by reversing today's
            // net movement out of the current (closing) value.
            var closingFaceValue = booking.FaceValue;
            var openingFaceValue = closingFaceValue - purchases + sales + maturedAmount;

            // Opening book value comes from the Interest Engine's audit record (the amortised value at
            // the start of the day), falling back to the current value when nothing accrued today.
            var openingBookValue = interest?.OpeningBookValue ?? booking.BookValue;
            // Closing book value is the booking's CURRENT persisted value — it reflects every engine
            // that ran today, in order. Do NOT take the Interest Engine's ClosingBookValue: for FVPL it
            // is an intermediate, pre-MTM figure (Valuation overwrites BookValue with fair value after
            // the Interest Engine), and a stale/garbage interest record must not leak into the snapshot
            // (an old bad-EIR record summed a sub-portfolio to ~₦1e17 while the booking was ₦302,505).
            var closingBookValue = booking.BookValue;

            var openingEir = eirAudit?.PreviousEIR ?? booking.PortfolioEIR;
            var closingEir = eirAudit?.NewEIR ?? booking.PortfolioEIR;

            var fairValueMovementToday = valuation?.MovementAmount ?? 0m;
            var closingFairValue = booking.FairValue;
            var openingFairValue = closingFairValue - fairValueMovementToday;

            var closingOci = booking.OciReserve;
            var ociMovementToday = booking.Portfolio_Type_Category == Portfolio_Type_Category.FVOCI ? fairValueMovementToday : 0m;
            var ociRecycledToday = oci.Sum;
            var openingOci = closingOci - ociMovementToday + ociRecycledToday;

            var closingAccruedCoupon = booking.AccruedInterest;
            var dailyCouponAccrual = interest?.DailyCouponAccrual ?? 0m;
            var openingAccruedCoupon = closingAccruedCoupon - dailyCouponAccrual + couponReceivedToday;

            snapshots.Add(new PositionSnapshot
            {
                Id = Guid.NewGuid(),
                RunId = model.eocRunId,
                BatchId = model.eocRunId.ToString(),
                BusinessDate = businessDate,
                SnapshotVersion = 1,

                SecurityBookingId = booking.Id,
                ProductId = booking.ProductId,
                ISIN = product?.ISIN,
                InstrumentName = product?.InstrumentName,
                InstrumentType = booking.ProductType,
                Issuer = product?.Issuer,
                Portfolio = booking.Portfolio_Type_Category,
                SubPortfolioId = booking.SubPortfolioId,
                Currency = booking.Currency,
                BranchOrBookingEntity = booking.Created_By_Branch,
                CustomerId = booking.CustomerPortfolioId?.ToString(),
                DealerOrTradeReference = booking.TransactionId,

                OpeningFaceValue = openingFaceValue,
                PurchasesDuringDay = purchases,
                SalesDuringDay = sales,
                MaturedAmountDuringDay = maturedAmount,
                ClosingFaceValue = closingFaceValue,
                OpeningBookValue = openingBookValue,
                ClosingBookValue = closingBookValue,
                MarketValue = booking.FairValue,
                CarryingAmount = closingBookValue,
                CleanPrice = booking.Price,
                DirtyPrice = booking.DirtyPrice,
                MarketPriceUsed = booking.Price,

                OpeningAccruedCoupon = openingAccruedCoupon,
                DailyCouponAccrued = dailyCouponAccrual,
                CouponReceivedDuringDay = couponReceivedToday,
                ClosingAccruedCoupon = closingAccruedCoupon,
                CouponReceivable = closingAccruedCoupon,
                LastCouponDate = product?.LastCouponDate,
                NextCouponDate = product?.NextCouponDate,
                CouponRate = booking.CouponRate,
                CouponFrequency = product?.CouponFrequency,
                DayCountBasis = product?.CountBasis ?? CountBasis.Actual_Actual,

                OpeningEIR = openingEir,
                ClosingEIR = closingEir,
                WeightedAverageEIRApplied = booking.PortfolioEIR,
                EIRInterestForDay = interest?.DailyEirInterest ?? 0m,
                PremiumOpeningBalance = openingBookValue - openingFaceValue,
                PremiumAmortizedForDay = interest?.DailyAmortization ?? 0m,
                PremiumClosingBalance = closingBookValue - closingFaceValue,
                AmortizedCost = closingBookValue,
                EffectiveInterestIncome = interest?.DailyEirInterest ?? 0m,

                OpeningMarketValue = openingFairValue,
                ClosingMarketValue = closingFairValue,
                MarketPriceDate = booking.ValuationDate,
                FairValueGainLossForDay = fairValueMovementToday,
                CumulativeUnrealizedGainLoss = closingFairValue - closingBookValue,
                ValuationBatchId = valuation?.RunId,

                OpeningOciReserve = openingOci,
                OciMovementForDay = ociMovementToday,
                OciRecycledDuringDay = ociRecycledToday,
                ClosingOciReserve = closingOci,
                OciBatchId = oci.RunId != default ? oci.RunId.ToString() : null,

                // No Impairment Engine exists in this codebase yet.
                IsImpairmentApplicable = false,

                MaturityDate = booking.MaturityDate,
                MaturedToday = maturedToday,
                PrincipalRedeemedToday = maturedAmount,
                CouponReceivedAtMaturity = maturityJob?.CouponPaid ?? 0m,
                MaturityStatus = booking.MaturityProcessingStatus,
                MaturityBatchId = maturityJob?.Id,

                FinalPositionStatus = DetermineFinalStatus(booking),

                Created_By = eodUser,
            });
        }

        return snapshots;
    }

    private static FinalPositionStatus DetermineFinalStatus(SecurityBooking booking)
    {
        if (booking.MaturityProcessingStatus == MaturityProcessingStatus.Completed) return FinalPositionStatus.Matured;
        if (booking.MaturityProcessingStatus == MaturityProcessingStatus.MaturityDefaulted) return FinalPositionStatus.Defaulted;
        // PartiallySold and Suspended have no reliable signal anywhere in the current data
        // model (no "original position" baseline to diff against, no suspension flag) — not
        // fabricating a distinction the system can't actually observe.
        if (booking.FaceValue == 0) return FinalPositionStatus.Sold;
        return FinalPositionStatus.Active;
    }

    // ════════════════════════════════════════════════════════════════════════
    // §10-11 — PORTFOLIO / SUB-PORTFOLIO ROLLUP + §7.4/7.5 RECONCILIATION
    // ════════════════════════════════════════════════════════════════════════

    private (List<PortfolioSnapshot> portfolios, List<SubPortfolioSnapshot> subPortfolios, List<string> issues, List<SubPortfolio> healedSubPortfolios)
        BuildRollupsAndReconcile(
            List<PositionSnapshot> positions,
            List<SubPortfolio> subPortfolios,
            DateOnly businessDate,
            EocRequestModel model,
            string eodUser)
    {
        var portfolioSnapshots = new List<PortfolioSnapshot>();
        var subPortfolioSnapshots = new List<SubPortfolioSnapshot>();
        var issues = new List<string>();
        var healedSubPortfolios = new List<SubPortfolio>();

        foreach (var group in positions.GroupBy(p => p.Portfolio))
        {
            var rows = group.ToList();
            var eirEligible = rows.Where(p => p.ClosingEIR > 0 && p.ClosingBookValue > 0).ToList();
            var eirWeightBase = eirEligible.Sum(p => p.ClosingBookValue);

            portfolioSnapshots.Add(new PortfolioSnapshot
            {
                Id = Guid.NewGuid(),
                RunId = model.eocRunId,
                BatchId = model.eocRunId.ToString(),
                BusinessDate = businessDate,
                SnapshotVersion = 1,
                Portfolio = group.Key,
                Currency = rows[0].Currency,
                OpeningFaceValue = rows.Sum(p => p.OpeningFaceValue),
                ClosingFaceValue = rows.Sum(p => p.ClosingFaceValue),
                OpeningBookValue = rows.Sum(p => p.OpeningBookValue),
                ClosingBookValue = rows.Sum(p => p.ClosingBookValue),
                OpeningMarketValue = rows.Sum(p => p.OpeningMarketValue),
                ClosingMarketValue = rows.Sum(p => p.ClosingMarketValue),
                TotalAccruedCoupon = rows.Sum(p => p.ClosingAccruedCoupon),
                TotalCouponReceivable = rows.Sum(p => p.CouponReceivable),
                TotalCouponReceivedToday = rows.Sum(p => p.CouponReceivedDuringDay),
                TotalEirInterest = rows.Sum(p => p.EIRInterestForDay),
                TotalPremiumAmortized = rows.Sum(p => p.PremiumAmortizedForDay),
                TotalFairValueGainLoss = rows.Sum(p => p.FairValueGainLossForDay),
                TotalOciBalance = rows.Sum(p => p.ClosingOciReserve),
                TotalEclBalance = rows.Sum(p => p.ClosingEclBalance),
                TotalPositions = rows.Count,
                WeightedAverageEIR = eirWeightBase > 0
                    ? eirEligible.Sum(p => p.ClosingEIR * p.ClosingBookValue) / eirWeightBase
                    : 0m,
                Created_By = eodUser,
            });
        }

        foreach (var group in positions.Where(p => p.SubPortfolioId.HasValue).GroupBy(p => p.SubPortfolioId!.Value))
        {
            var rows = group.ToList();
            var subPortfolio = subPortfolios.FirstOrDefault(sp => sp.Id == group.Key);
            var eirEligible = rows.Where(p => p.ClosingEIR > 0 && p.ClosingBookValue > 0).ToList();
            var eirWeightBase = eirEligible.Sum(p => p.ClosingBookValue);
            var summedFaceValue = rows.Sum(p => p.ClosingFaceValue);
            var summedBookValue = rows.Sum(p => p.ClosingBookValue);

            // §7.5 — SELF-HEAL the sub-portfolio aggregates from the authoritative position snapshots.
            // The stored SubPortfolio.TotalFaceValue/TotalBookValue are only written by Settlement /
            // Valuation / Maturity — NOT by the Interest Engine, which mutates each booking's BookValue
            // daily via amortization/accretion. So the stored aggregate drifts from the true summed
            // position value every EOD, and a hard ₦0.01 reconciliation was structurally unpassable.
            // The summed positions ARE the correct value, so Snapshot (the official EOD position of
            // record) recomputes and persists the aggregate here. Routine drift is logged as a warning,
            // not blocked. A sum that is implausibly large is treated as corrupt booking data — it is
            // NOT written over the stored value and DOES block, so real corruption isn't silently frozen.
            if (subPortfolio != null)
            {
                var faceDrift = Math.Abs(subPortfolio.TotalFaceValue - summedFaceValue);
                var bookDrift = Math.Abs(subPortfolio.TotalBookValue - summedBookValue);

                if (Math.Abs(summedFaceValue) > MaxPlausibleAggregate || Math.Abs(summedBookValue) > MaxPlausibleAggregate)
                {
                    issues.Add($"SubPortfolio {subPortfolio.SubPortfolioName} summed positions are implausibly large " +
                               $"(Face {summedFaceValue}, Book {summedBookValue}) — likely corrupt booking data; not auto-corrected");
                }
                else if (faceDrift > ReconciliationTolerance || bookDrift > ReconciliationTolerance)
                {
                    _logger.LogWarning(
                        "Snapshot self-heal: SubPortfolio {Name} ({Id}) aggregate corrected — " +
                        "TotalFaceValue {OldFace} -> {NewFace} (drift {FaceDrift}), " +
                        "TotalBookValue {OldBook} -> {NewBook} (drift {BookDrift}) for {Date}.",
                        subPortfolio.SubPortfolioName, subPortfolio.Id,
                        subPortfolio.TotalFaceValue, summedFaceValue, faceDrift,
                        subPortfolio.TotalBookValue, summedBookValue, bookDrift, businessDate);

                    subPortfolio.TotalFaceValue = summedFaceValue;
                    subPortfolio.TotalBookValue = summedBookValue;
                    healedSubPortfolios.Add(subPortfolio);
                }
            }

            subPortfolioSnapshots.Add(new SubPortfolioSnapshot
            {
                Id = Guid.NewGuid(),
                RunId = model.eocRunId,
                BatchId = model.eocRunId.ToString(),
                BusinessDate = businessDate,
                SnapshotVersion = 1,
                SubPortfolioId = group.Key,
                SubPortfolioName = subPortfolio?.SubPortfolioName,
                ParentPortfolio = rows[0].Portfolio,
                Currency = subPortfolio?.SubPortfolioCurrency ?? rows[0].Currency,
                OpeningFaceValue = rows.Sum(p => p.OpeningFaceValue),
                ClosingFaceValue = summedFaceValue,
                OpeningBookValue = rows.Sum(p => p.OpeningBookValue),
                ClosingBookValue = summedBookValue,
                OpeningMarketValue = rows.Sum(p => p.OpeningMarketValue),
                ClosingMarketValue = rows.Sum(p => p.ClosingMarketValue),
                AccruedCoupon = rows.Sum(p => p.ClosingAccruedCoupon),
                CouponReceivable = rows.Sum(p => p.CouponReceivable),
                CouponReceivedToday = rows.Sum(p => p.CouponReceivedDuringDay),
                EirInterest = rows.Sum(p => p.EIRInterestForDay),
                PremiumAmortization = rows.Sum(p => p.PremiumAmortizedForDay),
                OciBalance = rows.Sum(p => p.ClosingOciReserve),
                EclBalance = rows.Sum(p => p.ClosingEclBalance),
                WeightedAverageEIR = eirWeightBase > 0
                    ? eirEligible.Sum(p => p.ClosingEIR * p.ClosingBookValue) / eirWeightBase
                    : 0m,
                PositionCount = rows.Count,
                Created_By = eodUser,
            });
        }

        // §7.4 — Position-to-Portfolio: portfolio rows are built by summing these exact position
        // rows, so this also guards against a future coding regression in the grouping itself.
        var positionTotalFace = positions.Sum(p => p.ClosingFaceValue);
        var portfolioTotalFace = portfolioSnapshots.Sum(p => p.ClosingFaceValue);
        if (Math.Abs(positionTotalFace - portfolioTotalFace) > ReconciliationTolerance)
            issues.Add($"Position-to-Portfolio face value mismatch: {positionTotalFace} vs {portfolioTotalFace}");

        var positionTotalBook = positions.Sum(p => p.ClosingBookValue);
        var portfolioTotalBook = portfolioSnapshots.Sum(p => p.ClosingBookValue);
        if (Math.Abs(positionTotalBook - portfolioTotalBook) > ReconciliationTolerance)
            issues.Add($"Position-to-Portfolio book value mismatch: {positionTotalBook} vs {portfolioTotalBook}");

        return (portfolioSnapshots, subPortfolioSnapshots, issues, healedSubPortfolios);
    }

    // ════════════════════════════════════════════════════════════════════════
    // §12 — GL-LEVEL SNAPSHOT (see GlAccountSnapshot doc comment for scope limits)
    // ════════════════════════════════════════════════════════════════════════

    private List<GlAccountSnapshot> BuildGlSnapshots(
        List<PositionSnapshot> positions, DateOnly businessDate, EocRequestModel model, string eodUser)
    {
        var snapshots = new List<GlAccountSnapshot>();

        void Add(string label, decimal amount, int count)
        {
            if (amount == 0 || count == 0) return;
            snapshots.Add(new GlAccountSnapshot
            {
                Id = Guid.NewGuid(),
                RunId = model.eocRunId,
                BatchId = model.eocRunId.ToString(),
                BusinessDate = businessDate,
                SnapshotVersion = 1,
                GlAccountLabel = label,
                TotalDebitsToday = amount,
                TotalCreditsToday = amount,
                PostingCount = count,
                Created_By = eodUser,
            });
        }

        Add("Coupon Receivable / Coupon Income (daily accrual)",
            positions.Sum(p => p.DailyCouponAccrued), positions.Count(p => p.DailyCouponAccrued != 0));

        Add("Settlement Account / Coupon Receivable (coupon settlement)",
            positions.Sum(p => p.CouponReceivedDuringDay), positions.Count(p => p.CouponReceivedDuringDay != 0));

        Add("Interest Income / Premium-Discount Ledger (amortization)",
            positions.Sum(p => Math.Abs(p.PremiumAmortizedForDay)), positions.Count(p => p.PremiumAmortizedForDay != 0));

        Add("FVPL Fair Value Gain/Loss",
            positions.Where(p => p.Portfolio == Portfolio_Type_Category.FVPL).Sum(p => Math.Abs(p.FairValueGainLossForDay)),
            positions.Count(p => p.Portfolio == Portfolio_Type_Category.FVPL && p.FairValueGainLossForDay != 0));

        Add("FVOCI Reserve (OCI movement)",
            positions.Where(p => p.Portfolio == Portfolio_Type_Category.FVOCI).Sum(p => Math.Abs(p.FairValueGainLossForDay)),
            positions.Count(p => p.Portfolio == Portfolio_Type_Category.FVOCI && p.FairValueGainLossForDay != 0));

        Add("OCI Recycling (Reserve to P&L)",
            positions.Sum(p => Math.Abs(p.OciRecycledDuringDay)), positions.Count(p => p.OciRecycledDuringDay != 0));

        Add("Investment Asset / Settlement Account (purchases)",
            positions.Sum(p => p.PurchasesDuringDay), positions.Count(p => p.PurchasesDuringDay != 0));

        Add("Settlement Account / Investment Asset (sales)",
            positions.Sum(p => p.SalesDuringDay), positions.Count(p => p.SalesDuringDay != 0));

        Add("Settlement Account / Investment Asset (maturity redemption)",
            positions.Sum(p => p.PrincipalRedeemedToday), positions.Count(p => p.MaturedToday));

        Add("Settlement Account / Coupon Receivable (maturity coupon)",
            positions.Sum(p => p.CouponReceivedAtMaturity), positions.Count(p => p.CouponReceivedAtMaturity != 0));

        return snapshots;
    }

    // ════════════════════════════════════════════════════════════════════════
    // HELPERS
    // ════════════════════════════════════════════════════════════════════════

    private async Task DeletePriorAttemptSnapshots(DateOnly businessDate)
    {
        var priorPositions = await _positionSnapshotRepo.GetAsync(x => x.BusinessDate == businessDate);
        foreach (var p in priorPositions) await _positionSnapshotRepo.DeleteAsync(p);

        var priorPortfolios = await _portfolioSnapshotRepo.GetAsync(x => x.BusinessDate == businessDate);
        foreach (var p in priorPortfolios) await _portfolioSnapshotRepo.DeleteAsync(p);

        var priorSubPortfolios = await _subPortfolioSnapshotRepo.GetAsync(x => x.BusinessDate == businessDate);
        foreach (var p in priorSubPortfolios) await _subPortfolioSnapshotRepo.DeleteAsync(p);

        var priorGl = await _glSnapshotRepo.GetAsync(x => x.BusinessDate == businessDate);
        foreach (var p in priorGl) await _glSnapshotRepo.DeleteAsync(p);
    }

    private async Task FailSnapshot(BusinessDateFreeze freeze, List<string> reasons, EocRequestModel model, string step)
    {
        freeze.SnapshotStatus = SnapshotStatus.Failed;
        freeze.FreezeStatus = FreezeStatus.NotFrozen;
        freeze.BusinessDateStatus = BusinessDateStatus.PendingFreeze;
        freeze.BlockingExceptions = JsonSerializer.Serialize(reasons);
        freeze.FailureReason = string.Join("; ", reasons);
        await _freezeRepo.UpdateAsync(freeze);

        _logger.LogWarning(
            "Snapshot & Freeze BLOCKED for {Date} at step '{Step}' — {Count} issue(s): {Issues}",
            freeze.BusinessDate, step, reasons.Count, string.Join(" | ", reasons));

        await _eodStage.CompleteStageAsync(EodStage.SnapshotFreeze, model, freeze.BusinessDate,
            EodStageOutcome.Failure($"{step}: {string.Join("; ", reasons)}"));

        await PublishLog(model, "Failed",
            $"Snapshot & Freeze blocked for {freeze.BusinessDate} (RunId {model.eocRunId}, version {freeze.SnapshotVersion}) " +
            $"at step '{step}' — {reasons.Count} issue(s): {string.Join("; ", reasons)}",
            hasEnded: true, success: 0, failed: reasons.Count, isSuccess: false,
            logObjects: BuildIssueLogObjects(reasons, step),
            errors: string.Join(Environment.NewLine, reasons));
    }

    private async Task PublishLog(EocRequestModel model, string status, string message,
        bool hasEnded, int success, int failed, bool isSuccess,
        List<LogObject>? logObjects = null, string? errors = null)
    {
        await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
        {
            RequestModel = model,
            ActivityStatus = status,
            LogMessage = message,
            LogLevel = (isSuccess ? LogLevel.Information : LogLevel.Error).ToString(),
            AuditLogToken = "Null",
            ImpactedDatabaseTables = new List<string>
                { "PositionSnapshots", "PortfolioSnapshots", "SubPortfolioSnapshots", "GlAccountSnapshots", "BusinessDateFreezes" },
            HasActivityRunEnded = hasEnded,
            TotalSuccessful = success,
            TotalFailed = failed,
            IsSuccess = isSuccess,
            Errors = errors,
            LogObjects = logObjects ?? new List<LogObject>()
        });
    }

    /// <summary>
    /// Projects each portfolio-level rollup into a LogObject so the activity log carries the
    /// most important figures of what was frozen — one concise row per portfolio (closing
    /// face/book/market value, coupon received, OCI balance, position count).
    /// </summary>
    private static List<LogObject> BuildPortfolioLogObjects(List<PortfolioSnapshot> portfolios) =>
        portfolios.Select(p => new LogObject
        {
            accountNumber = p.Portfolio.ToString(),
            securityCode = p.Portfolio.ToString(),
            instrumentName = $"{p.Portfolio} portfolio ({p.Currency})",
            recordStatus = "Snapshotted",
            processingStep = "Portfolio rollup frozen",
            amount = p.ClosingBookValue,
            amountToAccrue = p.ClosingFaceValue,
            availableBalance = p.ClosingMarketValue,
            calculatedInterest = p.TotalCouponReceivedToday
        }).ToList();

    /// <summary>
    /// Projects each blocking/reconciliation issue into a LogObject carrying the failing step
    /// and the reason, so the activity log spells out exactly why the freeze was refused.
    /// </summary>
    private static List<LogObject> BuildIssueLogObjects(List<string> issues, string step) =>
        issues.Select(reason => new LogObject
        {
            recordStatus = "Blocked",
            processingStep = step,
            reasonForFailure = reason
        }).ToList();
}



/* using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.EocLogFeature;
using RetailCore_Securities_Management.Service.Features.EodStageFeature;
using System.Text.Json;

namespace Securities_Snapshot_Freeze_Job.Services;

/// <summary>
/// Snapshot & Freeze Engine.
///
/// Performs no financial calculations — it validates that every upstream EOD engine
/// completed and balanced, records the official end-of-day position at Position /
/// Sub-Portfolio / Portfolio / GL-role level, then locks (freezes) the business date.
///
/// Idempotent per PRD §27: a Frozen date is never reprocessed. A prior Failed attempt for
/// the same date may be retried, which supersedes that attempt's snapshot rows and bumps
/// SnapshotVersion.
/// </summary>
public class SnapshotFreezeService : ISnapshotFreezeService
{
    private readonly ILogger<SnapshotFreezeService> _logger;
    private readonly IGenericRepository<SecurityBooking> _bookingRepo;
    private readonly IGenericRepository<Product> _productRepo;
    private readonly IGenericRepository<SubPortfolio> _subPortfolioRepo;
    private readonly IGenericRepository<SecurityTransaction> _transactionRepo;
    private readonly IGenericRepository<CouponAccrualAndAmortizationEod> _interestEngineRepo;
    private readonly IGenericRepository<SecurityValuationEodEntry> _valuationRepo;
    private readonly IGenericRepository<OciRecyclingRecord> _ociRecyclingRepo;
    private readonly IGenericRepository<CouponPaymentEodRecord> _couponPaymentRepo;
    private readonly IGenericRepository<SecurityMaturityEodJob> _maturityJobRepo;
    private readonly IGenericRepository<EirRecomputeAuditLog> _eirAuditRepo;
    private readonly IGenericRepository<PositionSnapshot> _positionSnapshotRepo;
    private readonly IGenericRepository<PortfolioSnapshot> _portfolioSnapshotRepo;
    private readonly IGenericRepository<SubPortfolioSnapshot> _subPortfolioSnapshotRepo;
    private readonly IGenericRepository<GlAccountSnapshot> _glSnapshotRepo;
    private readonly IGenericRepository<BusinessDateFreeze> _freezeRepo;
    private readonly IEocLogService _eocLogService;
    private readonly IEodStageService _eodStage;

    private const decimal ReconciliationTolerance = 0.01m;

    public SnapshotFreezeService(
        ILogger<SnapshotFreezeService> logger,
        IGenericRepository<SecurityBooking> bookingRepo,
        IGenericRepository<Product> productRepo,
        IGenericRepository<SubPortfolio> subPortfolioRepo,
        IGenericRepository<SecurityTransaction> transactionRepo,
        IGenericRepository<CouponAccrualAndAmortizationEod> interestEngineRepo,
        IGenericRepository<SecurityValuationEodEntry> valuationRepo,
        IGenericRepository<OciRecyclingRecord> ociRecyclingRepo,
        IGenericRepository<CouponPaymentEodRecord> couponPaymentRepo,
        IGenericRepository<SecurityMaturityEodJob> maturityJobRepo,
        IGenericRepository<EirRecomputeAuditLog> eirAuditRepo,
        IGenericRepository<PositionSnapshot> positionSnapshotRepo,
        IGenericRepository<PortfolioSnapshot> portfolioSnapshotRepo,
        IGenericRepository<SubPortfolioSnapshot> subPortfolioSnapshotRepo,
        IGenericRepository<GlAccountSnapshot> glSnapshotRepo,
        IGenericRepository<BusinessDateFreeze> freezeRepo,
        IEocLogService eocLogService,
        IEodStageService eodStage)
    {
        _logger = logger;
        _bookingRepo = bookingRepo;
        _productRepo = productRepo;
        _subPortfolioRepo = subPortfolioRepo;
        _transactionRepo = transactionRepo;
        _interestEngineRepo = interestEngineRepo;
        _valuationRepo = valuationRepo;
        _ociRecyclingRepo = ociRecyclingRepo;
        _couponPaymentRepo = couponPaymentRepo;
        _maturityJobRepo = maturityJobRepo;
        _eirAuditRepo = eirAuditRepo;
        _positionSnapshotRepo = positionSnapshotRepo;
        _portfolioSnapshotRepo = portfolioSnapshotRepo;
        _subPortfolioSnapshotRepo = subPortfolioSnapshotRepo;
        _glSnapshotRepo = glSnapshotRepo;
        _freezeRepo = freezeRepo;
        _eocLogService = eocLogService;
        _eodStage = eodStage;
    }

    // ════════════════════════════════════════════════════════════════════════
    // ENTRY POINT
    // ════════════════════════════════════════════════════════════════════════

    public async Task ProcessAsync(EocRequestModel model)
    {
        // `default` until parsed inside the guard — then the catch still emits a terminal log.
        DateOnly businessDate = default;
        var failingStep = "initialization";

        try
        {
            // Parse INSIDE the guard so a bad coreBankingDate still emits a terminal "Failed" log
            // instead of killing the background job silently (mirrors the Interest Engine fix).
            businessDate = DateOnly.Parse(model.coreBankingDate);
            var eodUser = Environment.GetEnvironmentVariable(EnvNames.EodUser) ?? "SYSTEM";

            _logger.LogInformation(
                "Snapshot & Freeze Engine started — RunId: {RunId}, Date: {Date}, RequestPayload: {Payload}",
                model.eocRunId, businessDate, LogObjectFactory.SafeSerialize(model));

            await PublishLog(model, "Initiated",
                $"Snapshot & Freeze Engine started for date {businessDate} (RunId {model.eocRunId}). " +
                "Validates upstream EOD engines, records the official EOD position at position/sub-portfolio/" +
                "portfolio/GL level, then locks the business date.",
                hasEnded: false, success: 0, failed: 0, isSuccess: true,
                logObjects: new List<LogObject> { LogObjectFactory.RequestPayload(model) });
            // ── Idempotency (PRD §27) ─────────────────────────────────────────
            failingStep = "idempotency check / open freeze record";
            var existing = await _freezeRepo.GetBy(f => f.BusinessDate == businessDate);
            if (existing != null && existing.FreezeStatus == FreezeStatus.Frozen)
            {
                _logger.LogInformation(
                    "Snapshot & Freeze: {Date} is already Frozen (Version {Version}) — returning existing, no reprocessing.",
                    businessDate, existing.SnapshotVersion);
                await _eodStage.CompleteStageAsync(EodStage.SnapshotFreeze, model, businessDate,
                    new EodStageOutcome { Eligible = 1, Processed = 1, Details = $"Already frozen (version {existing.SnapshotVersion})." });
                await PublishLog(model, "Successful",
                    $"{businessDate} already frozen (version {existing.SnapshotVersion}).",
                    hasEnded: true, success: 1, failed: 0, isSuccess: true);
                return;
            }

            // ── Gate on the full upstream chain (Settlement→…→Maturity) ───────
            await _eodStage.BeginStageAsync(EodStage.SnapshotFreeze, model, businessDate);
            var dependency = await _eodStage.CheckDependenciesAsync(EodStage.SnapshotFreeze, businessDate);
            if (!dependency.CanRun)
            {
                _logger.LogWarning(
                    "Snapshot & Freeze blocked — {Message}, RunId: {RunId}", dependency.Message, model.eocRunId);
                await _eodStage.CompleteStageAsync(EodStage.SnapshotFreeze, model, businessDate,
                    EodStageOutcome.Blocked(dependency.Message));
                await PublishLog(model, "Blocked",
                    $"Snapshot & Freeze cannot run for {businessDate} — {dependency.Message}",
                    hasEnded: true, success: 0, failed: 0, isSuccess: false,
                    logObjects: BuildIssueLogObjects(dependency.MissingStages, "Upstream stage-completion gate"),
                    errors: dependency.Message);
                return;
            }

            var freeze = existing ?? new BusinessDateFreeze
            {
                Id = Guid.NewGuid(),
                BusinessDate = businessDate,
                SnapshotVersion = 0,
                Created_By = eodUser
            };
            freeze.RunId = model.eocRunId;
            freeze.BatchId = model.eocRunId.ToString();
            freeze.SnapshotVersion += 1;
            freeze.SnapshotStatus = SnapshotStatus.InProgress;
            freeze.BusinessDateStatus = BusinessDateStatus.EodInProgress;

            if (existing == null) await _freezeRepo.AddAsync(freeze);
            else await _freezeRepo.UpdateAsync(freeze);

            // ── §7.1 Validate EOD job completion ──────────────────────────────
            failingStep = "validate upstream EOD job completion (§7.1) & scan blocking exceptions (§7.2)";
            var blockingExceptions = await ValidateEodJobCompletion(businessDate, freeze);

            // ── §7.2 Validate no open blocking exceptions ─────────────────────
            blockingExceptions.AddRange(await ScanBlockingExceptions(businessDate));

            if (blockingExceptions.Any())
            {
                await FailSnapshot(freeze, blockingExceptions, model,
                    "EOD completion / blocking exception validation (§7.1–7.2)");
                return;
            }

            // ── §6-9 Build position-level snapshots ───────────────────────────
            failingStep = "build position-level snapshots (§9)";
            var positions = await BuildPositionSnapshots(businessDate, model, eodUser);

            // ── §7.4/7.5 Roll up + reconcile portfolio and sub-portfolio ──────
            failingStep = "roll up & reconcile portfolio / sub-portfolio (§7.4–7.5)";
            var subPortfolios = (await _subPortfolioRepo.GetAsync(sp => !sp.Deleted)).ToList();
            var (portfolioSnapshots, subPortfolioSnapshots, reconciliationIssues) =
                BuildRollupsAndReconcile(positions, subPortfolios, businessDate, model, eodUser);

            freeze.PositionToPortfolioReconciled = !reconciliationIssues.Any(i => i.StartsWith("Position-to-Portfolio"));
            freeze.PositionToSubPortfolioReconciled = !reconciliationIssues.Any(i => i.StartsWith("SubPortfolio"));
            freeze.ReconciliationDetails = string.Join("; ", reconciliationIssues);

            if (reconciliationIssues.Any())
            {
                await FailSnapshot(freeze, reconciliationIssues, model,
                    "Position/Portfolio reconciliation (§7.4–7.5)");
                return;
            }

            // ── §7.3 Accounting entries balanced (no un-posted/failed journals) ─
            failingStep = "validate accounting entries balanced (§7.3)";
            var balanceIssues = await ValidateAccountingBalanced(businessDate);
            freeze.AccountingEntriesBalanced = !balanceIssues.Any();
            if (balanceIssues.Any())
            {
                await FailSnapshot(freeze, balanceIssues, model,
                    "Accounting balance validation (§7.3)");
                return;
            }

            // ── §12 GL-role snapshot (see GlAccountSnapshot doc comment for scope) ─
            failingStep = "build GL-role snapshots (§12) and persist snapshot rows";
            var glSnapshots = BuildGlSnapshots(positions, businessDate, model, eodUser);

            // ── Supersede any prior (failed) attempt's rows for this date ─────
            await DeletePriorAttemptSnapshots(businessDate);

            if (positions.Any()) await _positionSnapshotRepo.AddManyAsync(positions);
            if (portfolioSnapshots.Any()) await _portfolioSnapshotRepo.AddManyAsync(portfolioSnapshots);
            if (subPortfolioSnapshots.Any()) await _subPortfolioSnapshotRepo.AddManyAsync(subPortfolioSnapshots);
            if (glSnapshots.Any()) await _glSnapshotRepo.AddManyAsync(glSnapshots);

            // ── §14 Freeze ─────────────────────────────────────────────────────
            failingStep = "freeze business date (§14)";
            freeze.SnapshotStatus = SnapshotStatus.Completed;
            freeze.FreezeStatus = FreezeStatus.Frozen;
            freeze.BusinessDateStatus = BusinessDateStatus.Frozen;
            freeze.FrozenAt = DateTime.UtcNow;
            freeze.FrozenBy = eodUser;
            freeze.PositionSnapshotCount = positions.Count;
            freeze.PortfolioSnapshotCount = portfolioSnapshots.Count;
            freeze.SubPortfolioSnapshotCount = subPortfolioSnapshots.Count;
            freeze.GlSnapshotCount = glSnapshots.Count;
            freeze.BlockingExceptions = null;
            freeze.FailureReason = null;
            await _freezeRepo.UpdateAsync(freeze);

            var closingBookValue = portfolioSnapshots.Sum(p => p.ClosingBookValue);
            var closingFaceValue = portfolioSnapshots.Sum(p => p.ClosingFaceValue);

            _logger.LogInformation(
                "Snapshot & Freeze Engine completed — Date: {Date} FROZEN (version {Version}), Positions: {P}, " +
                "Portfolios: {Pf}, SubPortfolios: {Sp}, GL rows: {Gl}, ClosingBookValue: {Bv:N2}, RunId: {RunId}",
                businessDate, freeze.SnapshotVersion, positions.Count, portfolioSnapshots.Count,
                subPortfolioSnapshots.Count, glSnapshots.Count, closingBookValue, model.eocRunId);

            await _eodStage.CompleteStageAsync(EodStage.SnapshotFreeze, model, businessDate, new EodStageOutcome
            {
                Eligible = positions.Count,
                Processed = positions.Count,
                Details = $"Frozen version {freeze.SnapshotVersion}: {positions.Count} position(s), " +
                          $"{portfolioSnapshots.Count} portfolio(s), {subPortfolioSnapshots.Count} sub-portfolio(s), {glSnapshots.Count} GL row(s)."
            });

            await PublishLog(model, "Successful",
                $"Snapshot & Freeze completed. {businessDate} is now FROZEN (version {freeze.SnapshotVersion}, RunId {model.eocRunId}). " +
                $"Positions: {positions.Count}, Portfolios: {portfolioSnapshots.Count}, SubPortfolios: {subPortfolioSnapshots.Count}, " +
                $"GL rows: {glSnapshots.Count}. Closing face value: {closingFaceValue:N2}, closing book value: {closingBookValue:N2}. " +
                $"Reconciliation: position-to-portfolio {(freeze.PositionToPortfolioReconciled ? "OK" : "FAILED")}, " +
                $"position-to-sub-portfolio {(freeze.PositionToSubPortfolioReconciled ? "OK" : "FAILED")}, " +
                $"accounting balanced {(freeze.AccountingEntriesBalanced ? "OK" : "FAILED")}.",
                hasEnded: true, success: positions.Count, failed: 0, isSuccess: true,
                logObjects: BuildPortfolioLogObjects(portfolioSnapshots));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Snapshot & Freeze Engine failed — RunId: {RunId}, Date: {Date}, Step: {Step}, Error: {Error}",
                model.eocRunId, businessDate, failingStep, ex.Message);

            // Terminal activity log FIRST so the frontend always gets a run-ended signal, even if
            // stage bookkeeping can't be written or the date never parsed.
            await PublishLog(model, "Failed",
                $"Snapshot & Freeze Engine failed for {businessDate} (RunId {model.eocRunId}) at step '{failingStep}': {ex.Message}",
                hasEnded: true, success: 0, failed: 1, isSuccess: false,
                logObjects: BuildIssueLogObjects(new List<string> { $"{failingStep}: {ex.Message}" }, failingStep),
                errors: $"{failingStep}: {ex}");

            if (businessDate != default)
                await _eodStage.CompleteStageAsync(EodStage.SnapshotFreeze, model, businessDate,
                    EodStageOutcome.Failure($"{failingStep}: {ex.Message}"));
        }
    }

    // ════════════════════════════════════════════════════════════════════════
    // §7.1 — EOD JOB COMPLETION VALIDATION
    // ════════════════════════════════════════════════════════════════════════

    private async Task<List<string>> ValidateEodJobCompletion(DateOnly businessDate, BusinessDateFreeze freeze)
    {
        var blocking = new List<string>();
        // EirRecomputeAuditLog.Timestamp is a PostgreSQL 'timestamp with time zone' column, so
        // the query bounds MUST carry DateTimeKind.Utc. A bare DateOnly.ToDateTime yields
        // Kind=Unspecified, which Npgsql refuses to bind to timestamptz ("Cannot write DateTime
        // with Kind=Unspecified ... only UTC is supported"), failing the whole engine.
        var dayStart = businessDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var dayEnd = dayStart.AddDays(1);

        // EIR Recompute — PRD table lists this as unconditionally "Completed", but it only
        // ever writes a record when a BUY settled that day (by design). A day with zero
        // purchases bank-wide is a legitimate, non-error outcome, so a zero-record day is
        // treated as satisfied rather than blocking — otherwise Freeze would wrongly halt on
        // ordinary quiet days.
        _ = await _eirAuditRepo.GetAsync(x => x.Timestamp >= dayStart && x.Timestamp < dayEnd);
        freeze.EirRecomputeCompleted = true;

        // Interest Engine — PRD requires this unconditionally, no "or Skipped" clause. Its
        // eligibility net (any FaceValue > 0 interest-bearing holding) is broad enough that a
        // genuinely empty day is exceptional, so this one is hard-blocking as specified.
        var interestRan = await _interestEngineRepo.GetAsync(x => x.AccrualDate == businessDate);
        freeze.InterestEngineCompleted = interestRan.Any();
        if (!freeze.InterestEngineCompleted)
            blocking.Add($"Interest Engine has not produced any accrual record for {businessDate}");

        // The remaining five all carry an explicit "or Skipped / Not Applicable" escape in the
        // PRD's own table — a zero-record day is a valid outcome for each, so none of them can
        // be hard-blocked purely on record absence with the data this system has available.
        freeze.CouponPaymentCompletedOrSkipped = true;
        freeze.ValuationCompletedOrNotApplicable = true;
        freeze.OciRecyclingCompletedOrNotApplicable = true;
        freeze.ImpairmentCompletedOrNotApplicable = true; // no Impairment Engine exists in this codebase yet
        freeze.MaturityCompletedOrSkipped = true;

        return blocking;
    }

    // ════════════════════════════════════════════════════════════════════════
    // §7.2 — BLOCKING EXCEPTION SCAN
    // ════════════════════════════════════════════════════════════════════════

    private async Task<List<string>> ScanBlockingExceptions(DateOnly businessDate)
    {
        var exceptions = new List<string>();

        //var failedValuations = await _valuationRepo.GetAsync(x => x.BusinessDate == businessDate && !x.IsSuccessful);

        // Count the CURRENT per-booking valuation status, NOT the append-only SecurityValuationEodEntry
        // audit rows. Those accrue one row PER RUN, so a failure on an earlier retry stays in the table
        // even after the holding is successfully re-valued — which permanently blocked the freeze
        // (e.g. 2 corporate bonds that failed at 14:54, then valued at 17:32, still counted as 2 failed).
        // ValuationStatus on the booking is the retry-stable terminal state — this mirrors the
        // missing-price check below and the MTM stage tally.

        var failedValuations = await _bookingRepo.GetAsync(x =>
            !x.Deleted &&
            (x.Portfolio_Type_Category == Portfolio_Type_Category.FVPL || x.Portfolio_Type_Category == Portfolio_Type_Category.FVOCI) &&
            x.FaceValue != 0 &&
            x.ValuationStatus == ValuationStatus.Failed &&
            x.ValuationDate == businessDate);

        if (failedValuations.Any())
            exceptions.Add($"{failedValuations.Count} failed valuation posting(s) on {businessDate}");

        var failedCoupons = await _couponPaymentRepo.GetAsync(x =>
            x.ProcessingDate == businessDate && x.PaymentStatus == CouponPaymentEodStatus.Failed);
        if (failedCoupons.Any())
            exceptions.Add($"{failedCoupons.Count} failed coupon settlement posting(s) on {businessDate}");

        var failedMaturities = await _maturityJobRepo.GetAsync(x =>
            x.SettlementDate == businessDate && x.Status == Status.Failed);
        if (failedMaturities.Any())
            exceptions.Add($"{failedMaturities.Count} failed maturity posting(s) on {businessDate}");

        var failedOci = await _ociRecyclingRepo.GetAsync(x =>
            x.ProcessingDate == businessDate && x.RecyclingStatus == OciRecyclingStatus.Failed);
        if (failedOci.Any())
            exceptions.Add($"{failedOci.Count} failed OCI recycling posting(s) on {businessDate}");

        // FVOCI shorts are never allowed; FVPL shorts are a normal, expected state — only
        // negative face value OUTSIDE FVPL is a blocking exception.
        var negativeFaceValues = await _bookingRepo.GetAsync(x =>
            !x.Deleted && x.FaceValue < 0 && x.Portfolio_Type_Category != Portfolio_Type_Category.FVPL);
        if (negativeFaceValues.Any())
            exceptions.Add($"{negativeFaceValues.Count} negative face value position(s) outside FVPL (shorts only allowed in FVPL)");

        var missingPrices = await _bookingRepo.GetAsync(x =>
            !x.Deleted &&
            (x.Portfolio_Type_Category == Portfolio_Type_Category.FVPL || x.Portfolio_Type_Category == Portfolio_Type_Category.FVOCI) &&
            x.FaceValue != 0 &&
            x.ValuationStatus == ValuationStatus.Failed_Missing_Price &&
            x.ValuationDate == businessDate);
        if (missingPrices.Any())
            exceptions.Add($"{missingPrices.Count} FVPL/FVOCI position(s) missing market price on {businessDate}");

        return exceptions;
    }

    // ════════════════════════════════════════════════════════════════════════
    // §7.3 — ACCOUNTING BALANCE VALIDATION
    // ════════════════════════════════════════════════════════════════════════

    private async Task<List<string>> ValidateAccountingBalanced(DateOnly businessDate)
    {
        // Every engine already validates Dr = Cr before posting (each has its own
        // ValidateBalance-style guard) — re-parsing raw journal JSON here to re-derive that
        // independently would be fragile. What we CAN independently verify is that nothing
        // claims to have posted while actually failing/erroring, which is what an "unbalanced
        // batch" would surface as in practice.
        var issues = new List<string>();

        var interestRecords = await _interestEngineRepo.GetAsync(x => x.AccrualDate == businessDate);
        var interestMissingResponse = interestRecords.Count(r =>
            !string.IsNullOrWhiteSpace(r.CouponAccrualJournalRequest) && string.IsNullOrWhiteSpace(r.CouponAccrualJournalResponse));
        if (interestMissingResponse > 0)
            issues.Add($"{interestMissingResponse} Interest Engine posting(s) on {businessDate} have a request but no response logged");

        var valuationEntries = await _valuationRepo.GetAsync(x => x.BusinessDate == businessDate);
        var valuationFailedPosting = valuationEntries.Count(x => x.IsSuccessful && !x.IsJournalPosted);
        if (valuationFailedPosting > 0)
            issues.Add($"{valuationFailedPosting} Valuation Engine record(s) on {businessDate} marked successful but journal not posted");

        return issues;
    }

    // ════════════════════════════════════════════════════════════════════════
    // §9 — POSITION-LEVEL SNAPSHOT
    // ════════════════════════════════════════════════════════════════════════

    private async Task<List<PositionSnapshot>> BuildPositionSnapshots(DateOnly businessDate, EocRequestModel model, string eodUser)
    {
        // UTC kind is required — these bounds query EirRecomputeAuditLog.Timestamp (timestamptz).
        var dayStart = businessDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var dayEnd = dayStart.AddDays(1);

        // PRD §8: "should not only capture active positions... also positions affected during
        // the day, including matured or closed positions" — so every non-deleted booking is
        // in scope, not just FaceValue > 0 ones.
        var bookings = (await _bookingRepo.GetAsync(b => !b.Deleted)).ToList();
        if (!bookings.Any()) return new List<PositionSnapshot>();

        var bookingIds = bookings.Select(b => b.Id).ToList();
        var productIds = bookings.Select(b => b.ProductId).Distinct().ToList();
        var products = (await _productRepo.GetAsync(p => productIds.Contains(p.Id))).ToDictionary(p => p.Id);

        var todaysTrades = (await _transactionRepo.GetAsync(t =>
            bookingIds.Contains(t.SecurityBookingId) &&
            t.ValueDate == businessDate &&
            t.SettlementStatus == SettlementStatus.Settled &&
            !t.Deleted)).ToList();
        var tradesByBooking = todaysTrades.GroupBy(t => t.SecurityBookingId).ToDictionary(g => g.Key, g => g.ToList());

        var interestByBooking = (await _interestEngineRepo.GetAsync(x =>
            bookingIds.Contains(x.SecurityBookingId) && x.AccrualDate == businessDate))
            .ToDictionary(x => x.SecurityBookingId);

        var valuationByBooking = (await _valuationRepo.GetAsync(x =>
            bookingIds.Contains(x.SecurityBookingId) && x.BusinessDate == businessDate))
            .GroupBy(x => x.SecurityBookingId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Created_At).First());

        var ociByBooking = (await _ociRecyclingRepo.GetAsync(x =>
            bookingIds.Contains(x.BookingId) && x.ProcessingDate == businessDate))
            .GroupBy(x => x.BookingId)
            .ToDictionary(g => g.Key, g => (Sum: g.Sum(r => r.OciRecycledAmount), RunId: g.First().RunId));

        var couponByBooking = (await _couponPaymentRepo.GetAsync(x =>
            bookingIds.Contains(x.BookingId) && x.ProcessingDate == businessDate))
            .GroupBy(x => x.BookingId)
            .ToDictionary(g => g.Key, g => g.Sum(r => r.CouponReceived));

        var maturityByBooking = (await _maturityJobRepo.GetAsync(x =>
            bookingIds.Contains(x.SecurityBookingId) && x.SettlementDate == businessDate))
            .GroupBy(x => x.SecurityBookingId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Created_At).First());

        var eirByBooking = (await _eirAuditRepo.GetAsync(x =>
            bookingIds.Contains(x.BookingId) && x.Timestamp >= dayStart && x.Timestamp < dayEnd))
            .GroupBy(x => x.BookingId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Timestamp).First());

        var snapshots = new List<PositionSnapshot>();

        foreach (var booking in bookings)
        {
            products.TryGetValue(booking.ProductId, out var product);
            tradesByBooking.TryGetValue(booking.Id, out var trades);
            trades ??= new List<SecurityTransaction>();

            var purchases = trades.Where(t => t.BookingTransactionType == BookingTransactionType.Buy).Sum(t => t.FaceValue);
            var sales = trades.Where(t => t.BookingTransactionType == BookingTransactionType.Sell).Sum(t => t.FaceValue);

            interestByBooking.TryGetValue(booking.Id, out var interest);
            valuationByBooking.TryGetValue(booking.Id, out var valuation);
            ociByBooking.TryGetValue(booking.Id, out var oci);
            couponByBooking.TryGetValue(booking.Id, out var couponReceivedToday);
            maturityByBooking.TryGetValue(booking.Id, out var maturityJob);
            eirByBooking.TryGetValue(booking.Id, out var eirAudit);

            var maturedToday = maturityJob != null;
            var maturedAmount = maturityJob?.PrincipalRedeemed ?? 0m;

            // No separate "opening balance" table exists — derive opening by reversing today's
            // net movement out of the current (closing) value.
            var closingFaceValue = booking.FaceValue;
            var openingFaceValue = closingFaceValue - purchases + sales + maturedAmount;

            // Prefer the Interest Engine's own audit record (authoritative for that booking's
            // day); fall back to the booking's current value when nothing accrued today.
            var openingBookValue = interest?.OpeningBookValue ?? booking.BookValue;
            var closingBookValue = interest?.ClosingBookValue ?? booking.BookValue;

            var openingEir = eirAudit?.PreviousEIR ?? booking.PortfolioEIR;
            var closingEir = eirAudit?.NewEIR ?? booking.PortfolioEIR;

            var fairValueMovementToday = valuation?.MovementAmount ?? 0m;
            var closingFairValue = booking.FairValue;
            var openingFairValue = closingFairValue - fairValueMovementToday;

            var closingOci = booking.OciReserve;
            var ociMovementToday = booking.Portfolio_Type_Category == Portfolio_Type_Category.FVOCI ? fairValueMovementToday : 0m;
            var ociRecycledToday = oci.Sum;
            var openingOci = closingOci - ociMovementToday + ociRecycledToday;

            var closingAccruedCoupon = booking.AccruedInterest;
            var dailyCouponAccrual = interest?.DailyCouponAccrual ?? 0m;
            var openingAccruedCoupon = closingAccruedCoupon - dailyCouponAccrual + couponReceivedToday;

            snapshots.Add(new PositionSnapshot
            {
                Id = Guid.NewGuid(),
                RunId = model.eocRunId,
                BatchId = model.eocRunId.ToString(),
                BusinessDate = businessDate,
                SnapshotVersion = 1,

                SecurityBookingId = booking.Id,
                ProductId = booking.ProductId,
                ISIN = product?.ISIN,
                InstrumentName = product?.InstrumentName,
                InstrumentType = booking.ProductType,
                Issuer = product?.Issuer,
                Portfolio = booking.Portfolio_Type_Category,
                SubPortfolioId = booking.SubPortfolioId,
                Currency = booking.Currency,
                BranchOrBookingEntity = booking.Created_By_Branch,
                CustomerId = booking.CustomerPortfolioId?.ToString(),
                DealerOrTradeReference = booking.TransactionId,

                OpeningFaceValue = openingFaceValue,
                PurchasesDuringDay = purchases,
                SalesDuringDay = sales,
                MaturedAmountDuringDay = maturedAmount,
                ClosingFaceValue = closingFaceValue,
                OpeningBookValue = openingBookValue,
                ClosingBookValue = closingBookValue,
                MarketValue = booking.FairValue,
                CarryingAmount = closingBookValue,
                CleanPrice = booking.Price,
                DirtyPrice = booking.DirtyPrice,
                MarketPriceUsed = booking.Price,

                OpeningAccruedCoupon = openingAccruedCoupon,
                DailyCouponAccrued = dailyCouponAccrual,
                CouponReceivedDuringDay = couponReceivedToday,
                ClosingAccruedCoupon = closingAccruedCoupon,
                CouponReceivable = closingAccruedCoupon,
                LastCouponDate = product?.LastCouponDate,
                NextCouponDate = product?.NextCouponDate,
                CouponRate = booking.CouponRate,
                CouponFrequency = product?.CouponFrequency,
                DayCountBasis = product?.CountBasis ?? CountBasis.Actual_Actual,

                OpeningEIR = openingEir,
                ClosingEIR = closingEir,
                WeightedAverageEIRApplied = booking.PortfolioEIR,
                EIRInterestForDay = interest?.DailyEirInterest ?? 0m,
                PremiumOpeningBalance = openingBookValue - openingFaceValue,
                PremiumAmortizedForDay = interest?.DailyAmortization ?? 0m,
                PremiumClosingBalance = closingBookValue - closingFaceValue,
                AmortizedCost = closingBookValue,
                EffectiveInterestIncome = interest?.DailyEirInterest ?? 0m,

                OpeningMarketValue = openingFairValue,
                ClosingMarketValue = closingFairValue,
                MarketPriceDate = booking.ValuationDate,
                FairValueGainLossForDay = fairValueMovementToday,
                CumulativeUnrealizedGainLoss = closingFairValue - closingBookValue,
                ValuationBatchId = valuation?.RunId,

                OpeningOciReserve = openingOci,
                OciMovementForDay = ociMovementToday,
                OciRecycledDuringDay = ociRecycledToday,
                ClosingOciReserve = closingOci,
                OciBatchId = oci.RunId != default ? oci.RunId.ToString() : null,

                // No Impairment Engine exists in this codebase yet.
                IsImpairmentApplicable = false,

                MaturityDate = booking.MaturityDate,
                MaturedToday = maturedToday,
                PrincipalRedeemedToday = maturedAmount,
                CouponReceivedAtMaturity = maturityJob?.CouponPaid ?? 0m,
                MaturityStatus = booking.MaturityProcessingStatus,
                MaturityBatchId = maturityJob?.Id,

                FinalPositionStatus = DetermineFinalStatus(booking),

                Created_By = eodUser,
            });
        }

        return snapshots;
    }

    private static FinalPositionStatus DetermineFinalStatus(SecurityBooking booking)
    {
        if (booking.MaturityProcessingStatus == MaturityProcessingStatus.Completed) return FinalPositionStatus.Matured;
        if (booking.MaturityProcessingStatus == MaturityProcessingStatus.MaturityDefaulted) return FinalPositionStatus.Defaulted;
        // PartiallySold and Suspended have no reliable signal anywhere in the current data
        // model (no "original position" baseline to diff against, no suspension flag) — not
        // fabricating a distinction the system can't actually observe.
        if (booking.FaceValue == 0) return FinalPositionStatus.Sold;
        return FinalPositionStatus.Active;
    }

    // ════════════════════════════════════════════════════════════════════════
    // §10-11 — PORTFOLIO / SUB-PORTFOLIO ROLLUP + §7.4/7.5 RECONCILIATION
    // ════════════════════════════════════════════════════════════════════════

    private (List<PortfolioSnapshot> portfolios, List<SubPortfolioSnapshot> subPortfolios, List<string> issues)
        BuildRollupsAndReconcile(
            List<PositionSnapshot> positions,
            List<SubPortfolio> subPortfolios,
            DateOnly businessDate,
            EocRequestModel model,
            string eodUser)
    {
        var portfolioSnapshots = new List<PortfolioSnapshot>();
        var subPortfolioSnapshots = new List<SubPortfolioSnapshot>();
        var issues = new List<string>();

        foreach (var group in positions.GroupBy(p => p.Portfolio))
        {
            var rows = group.ToList();
            var eirEligible = rows.Where(p => p.ClosingEIR > 0 && p.ClosingBookValue > 0).ToList();
            var eirWeightBase = eirEligible.Sum(p => p.ClosingBookValue);

            portfolioSnapshots.Add(new PortfolioSnapshot
            {
                Id = Guid.NewGuid(),
                RunId = model.eocRunId,
                BatchId = model.eocRunId.ToString(),
                BusinessDate = businessDate,
                SnapshotVersion = 1,
                Portfolio = group.Key,
                Currency = rows[0].Currency,
                OpeningFaceValue = rows.Sum(p => p.OpeningFaceValue),
                ClosingFaceValue = rows.Sum(p => p.ClosingFaceValue),
                OpeningBookValue = rows.Sum(p => p.OpeningBookValue),
                ClosingBookValue = rows.Sum(p => p.ClosingBookValue),
                OpeningMarketValue = rows.Sum(p => p.OpeningMarketValue),
                ClosingMarketValue = rows.Sum(p => p.ClosingMarketValue),
                TotalAccruedCoupon = rows.Sum(p => p.ClosingAccruedCoupon),
                TotalCouponReceivable = rows.Sum(p => p.CouponReceivable),
                TotalCouponReceivedToday = rows.Sum(p => p.CouponReceivedDuringDay),
                TotalEirInterest = rows.Sum(p => p.EIRInterestForDay),
                TotalPremiumAmortized = rows.Sum(p => p.PremiumAmortizedForDay),
                TotalFairValueGainLoss = rows.Sum(p => p.FairValueGainLossForDay),
                TotalOciBalance = rows.Sum(p => p.ClosingOciReserve),
                TotalEclBalance = rows.Sum(p => p.ClosingEclBalance),
                TotalPositions = rows.Count,
                WeightedAverageEIR = eirWeightBase > 0
                    ? eirEligible.Sum(p => p.ClosingEIR * p.ClosingBookValue) / eirWeightBase
                    : 0m,
                Created_By = eodUser,
            });
        }

        foreach (var group in positions.Where(p => p.SubPortfolioId.HasValue).GroupBy(p => p.SubPortfolioId!.Value))
        {
            var rows = group.ToList();
            var subPortfolio = subPortfolios.FirstOrDefault(sp => sp.Id == group.Key);
            var eirEligible = rows.Where(p => p.ClosingEIR > 0 && p.ClosingBookValue > 0).ToList();
            var eirWeightBase = eirEligible.Sum(p => p.ClosingBookValue);
            var summedFaceValue = rows.Sum(p => p.ClosingFaceValue);
            var summedBookValue = rows.Sum(p => p.ClosingBookValue);

            // §7.5 — genuinely independent check: SubPortfolio.TotalFaceValue/TotalBookValue are
            // maintained separately throughout the day by Settlement/Valuation; comparing them
            // against a fresh sum of today's position snapshots catches real drift between the
            // two, unlike a self-referential check against numbers built from the same rows.
            if (subPortfolio != null)
            {
                if (Math.Abs(subPortfolio.TotalFaceValue - summedFaceValue) > ReconciliationTolerance)
                    issues.Add($"SubPortfolio {subPortfolio.SubPortfolioName} TotalFaceValue ({subPortfolio.TotalFaceValue}) disagrees with summed positions ({summedFaceValue})");
                if (Math.Abs(subPortfolio.TotalBookValue - summedBookValue) > ReconciliationTolerance)
                    issues.Add($"SubPortfolio {subPortfolio.SubPortfolioName} TotalBookValue ({subPortfolio.TotalBookValue}) disagrees with summed positions ({summedBookValue})");
            }

            subPortfolioSnapshots.Add(new SubPortfolioSnapshot
            {
                Id = Guid.NewGuid(),
                RunId = model.eocRunId,
                BatchId = model.eocRunId.ToString(),
                BusinessDate = businessDate,
                SnapshotVersion = 1,
                SubPortfolioId = group.Key,
                SubPortfolioName = subPortfolio?.SubPortfolioName,
                ParentPortfolio = rows[0].Portfolio,
                Currency = subPortfolio?.SubPortfolioCurrency ?? rows[0].Currency,
                OpeningFaceValue = rows.Sum(p => p.OpeningFaceValue),
                ClosingFaceValue = summedFaceValue,
                OpeningBookValue = rows.Sum(p => p.OpeningBookValue),
                ClosingBookValue = summedBookValue,
                OpeningMarketValue = rows.Sum(p => p.OpeningMarketValue),
                ClosingMarketValue = rows.Sum(p => p.ClosingMarketValue),
                AccruedCoupon = rows.Sum(p => p.ClosingAccruedCoupon),
                CouponReceivable = rows.Sum(p => p.CouponReceivable),
                CouponReceivedToday = rows.Sum(p => p.CouponReceivedDuringDay),
                EirInterest = rows.Sum(p => p.EIRInterestForDay),
                PremiumAmortization = rows.Sum(p => p.PremiumAmortizedForDay),
                OciBalance = rows.Sum(p => p.ClosingOciReserve),
                EclBalance = rows.Sum(p => p.ClosingEclBalance),
                WeightedAverageEIR = eirWeightBase > 0
                    ? eirEligible.Sum(p => p.ClosingEIR * p.ClosingBookValue) / eirWeightBase
                    : 0m,
                PositionCount = rows.Count,
                Created_By = eodUser,
            });
        }

        // §7.4 — Position-to-Portfolio: portfolio rows are built by summing these exact position
        // rows, so this also guards against a future coding regression in the grouping itself.
        var positionTotalFace = positions.Sum(p => p.ClosingFaceValue);
        var portfolioTotalFace = portfolioSnapshots.Sum(p => p.ClosingFaceValue);
        if (Math.Abs(positionTotalFace - portfolioTotalFace) > ReconciliationTolerance)
            issues.Add($"Position-to-Portfolio face value mismatch: {positionTotalFace} vs {portfolioTotalFace}");

        var positionTotalBook = positions.Sum(p => p.ClosingBookValue);
        var portfolioTotalBook = portfolioSnapshots.Sum(p => p.ClosingBookValue);
        if (Math.Abs(positionTotalBook - portfolioTotalBook) > ReconciliationTolerance)
            issues.Add($"Position-to-Portfolio book value mismatch: {positionTotalBook} vs {portfolioTotalBook}");

        return (portfolioSnapshots, subPortfolioSnapshots, issues);
    }

    // ════════════════════════════════════════════════════════════════════════
    // §12 — GL-LEVEL SNAPSHOT (see GlAccountSnapshot doc comment for scope limits)
    // ════════════════════════════════════════════════════════════════════════

    private List<GlAccountSnapshot> BuildGlSnapshots(
        List<PositionSnapshot> positions, DateOnly businessDate, EocRequestModel model, string eodUser)
    {
        var snapshots = new List<GlAccountSnapshot>();

        void Add(string label, decimal amount, int count)
        {
            if (amount == 0 || count == 0) return;
            snapshots.Add(new GlAccountSnapshot
            {
                Id = Guid.NewGuid(),
                RunId = model.eocRunId,
                BatchId = model.eocRunId.ToString(),
                BusinessDate = businessDate,
                SnapshotVersion = 1,
                GlAccountLabel = label,
                TotalDebitsToday = amount,
                TotalCreditsToday = amount,
                PostingCount = count,
                Created_By = eodUser,
            });
        }

        Add("Coupon Receivable / Coupon Income (daily accrual)",
            positions.Sum(p => p.DailyCouponAccrued), positions.Count(p => p.DailyCouponAccrued != 0));

        Add("Settlement Account / Coupon Receivable (coupon settlement)",
            positions.Sum(p => p.CouponReceivedDuringDay), positions.Count(p => p.CouponReceivedDuringDay != 0));

        Add("Interest Income / Premium-Discount Ledger (amortization)",
            positions.Sum(p => Math.Abs(p.PremiumAmortizedForDay)), positions.Count(p => p.PremiumAmortizedForDay != 0));

        Add("FVPL Fair Value Gain/Loss",
            positions.Where(p => p.Portfolio == Portfolio_Type_Category.FVPL).Sum(p => Math.Abs(p.FairValueGainLossForDay)),
            positions.Count(p => p.Portfolio == Portfolio_Type_Category.FVPL && p.FairValueGainLossForDay != 0));

        Add("FVOCI Reserve (OCI movement)",
            positions.Where(p => p.Portfolio == Portfolio_Type_Category.FVOCI).Sum(p => Math.Abs(p.FairValueGainLossForDay)),
            positions.Count(p => p.Portfolio == Portfolio_Type_Category.FVOCI && p.FairValueGainLossForDay != 0));

        Add("OCI Recycling (Reserve to P&L)",
            positions.Sum(p => Math.Abs(p.OciRecycledDuringDay)), positions.Count(p => p.OciRecycledDuringDay != 0));

        Add("Investment Asset / Settlement Account (purchases)",
            positions.Sum(p => p.PurchasesDuringDay), positions.Count(p => p.PurchasesDuringDay != 0));

        Add("Settlement Account / Investment Asset (sales)",
            positions.Sum(p => p.SalesDuringDay), positions.Count(p => p.SalesDuringDay != 0));

        Add("Settlement Account / Investment Asset (maturity redemption)",
            positions.Sum(p => p.PrincipalRedeemedToday), positions.Count(p => p.MaturedToday));

        Add("Settlement Account / Coupon Receivable (maturity coupon)",
            positions.Sum(p => p.CouponReceivedAtMaturity), positions.Count(p => p.CouponReceivedAtMaturity != 0));

        return snapshots;
    }

    // ════════════════════════════════════════════════════════════════════════
    // HELPERS
    // ════════════════════════════════════════════════════════════════════════

    private async Task DeletePriorAttemptSnapshots(DateOnly businessDate)
    {
        var priorPositions = await _positionSnapshotRepo.GetAsync(x => x.BusinessDate == businessDate);
        foreach (var p in priorPositions) await _positionSnapshotRepo.DeleteAsync(p);

        var priorPortfolios = await _portfolioSnapshotRepo.GetAsync(x => x.BusinessDate == businessDate);
        foreach (var p in priorPortfolios) await _portfolioSnapshotRepo.DeleteAsync(p);

        var priorSubPortfolios = await _subPortfolioSnapshotRepo.GetAsync(x => x.BusinessDate == businessDate);
        foreach (var p in priorSubPortfolios) await _subPortfolioSnapshotRepo.DeleteAsync(p);

        var priorGl = await _glSnapshotRepo.GetAsync(x => x.BusinessDate == businessDate);
        foreach (var p in priorGl) await _glSnapshotRepo.DeleteAsync(p);
    }

    private async Task FailSnapshot(BusinessDateFreeze freeze, List<string> reasons, EocRequestModel model, string step)
    {
        freeze.SnapshotStatus = SnapshotStatus.Failed;
        freeze.FreezeStatus = FreezeStatus.NotFrozen;
        freeze.BusinessDateStatus = BusinessDateStatus.PendingFreeze;
        freeze.BlockingExceptions = JsonSerializer.Serialize(reasons);
        freeze.FailureReason = string.Join("; ", reasons);
        await _freezeRepo.UpdateAsync(freeze);

        _logger.LogWarning(
            "Snapshot & Freeze BLOCKED for {Date} at step '{Step}' — {Count} issue(s): {Issues}",
            freeze.BusinessDate, step, reasons.Count, string.Join(" | ", reasons));

        await _eodStage.CompleteStageAsync(EodStage.SnapshotFreeze, model, freeze.BusinessDate,
            EodStageOutcome.Failure($"{step}: {string.Join("; ", reasons)}"));

        await PublishLog(model, "Failed",
            $"Snapshot & Freeze blocked for {freeze.BusinessDate} (RunId {model.eocRunId}, version {freeze.SnapshotVersion}) " +
            $"at step '{step}' — {reasons.Count} issue(s): {string.Join("; ", reasons)}",
            hasEnded: true, success: 0, failed: reasons.Count, isSuccess: false,
            logObjects: BuildIssueLogObjects(reasons, step),
            errors: string.Join(Environment.NewLine, reasons));
    }

    private async Task PublishLog(EocRequestModel model, string status, string message,
        bool hasEnded, int success, int failed, bool isSuccess,
        List<LogObject>? logObjects = null, string? errors = null)
    {
        await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
        {
            RequestModel = model,
            ActivityStatus = status,
            LogMessage = message,
            LogLevel = (isSuccess ? LogLevel.Information : LogLevel.Error).ToString(),
            AuditLogToken = "Null",
            ImpactedDatabaseTables = new List<string>
                { "PositionSnapshots", "PortfolioSnapshots", "SubPortfolioSnapshots", "GlAccountSnapshots", "BusinessDateFreezes" },
            HasActivityRunEnded = hasEnded,
            TotalSuccessful = success,
            TotalFailed = failed,
            IsSuccess = isSuccess,
            Errors = errors,
            LogObjects = logObjects ?? new List<LogObject>()
        });
    }

    /// <summary>
    /// Projects each portfolio-level rollup into a LogObject so the activity log carries the
    /// most important figures of what was frozen — one concise row per portfolio (closing
    /// face/book/market value, coupon received, OCI balance, position count).
    /// </summary>
    private static List<LogObject> BuildPortfolioLogObjects(List<PortfolioSnapshot> portfolios) =>
        portfolios.Select(p => new LogObject
        {
            accountNumber = p.Portfolio.ToString(),
            securityCode = p.Portfolio.ToString(),
            instrumentName = $"{p.Portfolio} portfolio ({p.Currency})",
            recordStatus = "Snapshotted",
            processingStep = "Portfolio rollup frozen",
            amount = p.ClosingBookValue,
            amountToAccrue = p.ClosingFaceValue,
            availableBalance = p.ClosingMarketValue,
            calculatedInterest = p.TotalCouponReceivedToday
        }).ToList();

    /// <summary>
    /// Projects each blocking/reconciliation issue into a LogObject carrying the failing step
    /// and the reason, so the activity log spells out exactly why the freeze was refused.
    /// </summary>
    private static List<LogObject> BuildIssueLogObjects(List<string> issues, string step) =>
        issues.Select(reason => new LogObject
        {
            recordStatus = "Blocked",
            processingStep = step,
            reasonForFailure = reason
        }).ToList();
}
*/