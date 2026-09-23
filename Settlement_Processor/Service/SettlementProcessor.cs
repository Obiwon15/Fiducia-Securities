using Dapper;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.AccountEntryFeature;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model;
using RetailCore_Securities_Management.Service.Features.CustomerTradeFeature;
using RetailCore_Securities_Management.Service.Features.EirRecomputeFeature;
using RetailCore_Securities_Management.Service.Features.EocLogFeature;
using RetailCore_Securities_Management.Service.Features.EodStageFeature;
using RetailCore_Securities_Management.Service.Features.LoginFeature;
using Securities.Functions.Features.Bonds;
using Settlement_Processor.Service.Models;
using System.Security.Claims;

namespace Settlement_Processor.Service
{
    public class SettlementProcessor : ISettlementProcessor
    {
        private readonly ILogger<SettlementProcessor> _logger;
        private readonly SecurityDbContext _dbContext;
        private readonly IGenericRepository<SecurityBooking> _securityBookingRepo;
        private readonly IGenericRepository<SecurityTransaction> _securityTrxRepo;
        private readonly IGenericRepository<Product> _productRepo;
        private readonly IGenericRepository<SubPortfolio> _subPortfolioRepo;
        private readonly IGenericRepository<PortfolioCategory> _glMappingRepo;
        private readonly IEocLogService _eocLogService;
        private readonly IAccountEntry _accountEntry;
        private readonly ILoginService _loginService;
        private readonly IEirRecomputeService _eirRecomputeService;
        private readonly IEodStageService _eodStage;
        private readonly ICustomerTradeService _customerTradeService;

        public SettlementProcessor(ILogger<SettlementProcessor> logger, SecurityDbContext dbContext, IGenericRepository<SecurityBooking> securityBookingRepo, IGenericRepository<SecurityTransaction> securityTrxRepo, IGenericRepository<Product> productRepo, IGenericRepository<SubPortfolio> subPortfolioRepo, IGenericRepository<PortfolioCategory> glMappingRepo, IEocLogService eocLogService, IAccountEntry accountEntry, ILoginService loginService, IEirRecomputeService eirRecomputeService, IEodStageService eodStage, ICustomerTradeService customerTradeService)
        {
            _logger = logger;
            _dbContext = dbContext;
            _securityBookingRepo = securityBookingRepo;
            _securityTrxRepo = securityTrxRepo;
            _productRepo = productRepo;
            _subPortfolioRepo = subPortfolioRepo;
            _glMappingRepo = glMappingRepo;
            _eocLogService = eocLogService;
            _accountEntry = accountEntry;
            _loginService = loginService;
            _eirRecomputeService = eirRecomputeService;
            _eodStage = eodStage;
            _customerTradeService = customerTradeService;
        }

        // ════════════════════════════════════════════════════════════════
        // MAIN ENTRY POINT
        // ════════════════════════════════════════════════════════════════

        public async Task ProcessAsync(EocRequestModel? model = null)
        {
            var batch = new SettlementBatchResult
            {
                BatchId = model?.eocRunId ?? Guid.NewGuid(),
                BusinessDate = DateOnly.TryParse(model?.coreBankingDate, out var parsedDate)
                ? parsedDate
                : DateOnly.FromDateTime(DateTime.Now),
                StartedAt = DateTime.UtcNow
            };

            _logger.LogInformation("═══ Settlement Batch {BatchId} STARTED for {BusinessDate} ═══", batch.BatchId, batch.BusinessDate);

            // Chain head — no upstream dependency, just record the stage start.
            if (model != null)
                await _eodStage.BeginStageAsync(EodStage.SettlementAndEir, model, batch.BusinessDate);

            var lockAcquired = false;

            try
            {
                // ── STEP 1: Job Initialization ──
                lockAcquired = await AcquireSettlementLock(batch);
                if (!lockAcquired)
                    return;

                // ── STEP 2: Fetch Eligible Trades ──
                var eligibleTrades = await FetchEligibleTrades(batch.BusinessDate);
                batch.TotalTradesFetched = eligibleTrades.Count;

                if (eligibleTrades.Count == 0)
                {
                    _logger.LogInformation("No trades to settle for {BusinessDate}", batch.BusinessDate);
                    batch.CompletedAt = DateTime.UtcNow;
                    await LogBatchCompletion(batch, model);
                    return;
                }

                _logger.LogInformation("Found {Count} eligible trades for settlement", eligibleTrades.Count);

                // ── STEP 3: Pre-Settlement Validation ──
                var (validTrades, skippedCount) = await ValidateTrades(eligibleTrades, batch.BusinessDate);
                batch.TotalTradesSkipped = skippedCount;

                if (validTrades.Count == 0)
                {
                    _logger.LogInformation("No trades passed validation for {BusinessDate}", batch.BusinessDate);
                    batch.CompletedAt = DateTime.UtcNow;
                    await LogBatchCompletion(batch, model);
                    return;
                }

                var casaTrades = validTrades.Where(t => t.IsCasaCustomerTrade).ToList();
                var standardTrades = validTrades.Where(t => !t.IsCasaCustomerTrade).ToList();

                // ── STEP 4: Group Into Buckets ──
                var buckets = GroupIntoBuckets(standardTrades);
                _logger.LogInformation("Grouped {TradeCount} trades into {BucketCount} buckets", standardTrades.Count, buckets.Count);

                // ── STEPS 5-10: Process Each Bucket Atomically ──
                foreach (var bucket in buckets)
                {
                    var bucketResult = await ProcessBucket(bucket.Key, bucket.Value, batch.BusinessDate);
                    batch.BucketResults.Add(bucketResult);
                    batch.TotalBucketsProcessed++;

                    if (bucketResult.Success)
                    {
                        batch.TotalTradesSettled += bucketResult.TradesProcessed;
                    }
                    else
                    {
                        batch.TotalBucketsFailed++;
                        batch.TotalTradesFailed += bucketResult.TradesFailed;
                    }
                }

                if (casaTrades.Count > 0)
                {
                    var casaResults = await ProcessCasaCustomerTrades(casaTrades, batch.BusinessDate);
                    foreach (var casaResult in casaResults)
                    {
                        batch.BucketResults.Add(casaResult);
                        batch.TotalBucketsProcessed++;

                        if (casaResult.Success)
                            batch.TotalTradesSettled += casaResult.TradesProcessed;
                        else
                        {
                            batch.TotalBucketsFailed++;
                            batch.TotalTradesFailed += casaResult.TradesFailed;
                        }
                    }
                }

                // ── PHASE 2: Sub-Portfolio Aggregation (FV / BV / Premium / Discount totals) ──
                await AggregateSubPortfolios(batch);

                // ── PHASE 3: EIR Recompute ──────────────────────────────────────────────────
                var eirResult = await _eirRecomputeService.RecomputeAsync(
                    batch.BusinessDate,
                    batch.BatchId.ToString(),
                    model);

                // Fold the Phase 3 outcome into the batch so stage completion + activity log
                // reflect EIR failures (batch.IsSuccess also keys off EirFailed).
                batch.EirRecomputed = eirResult.SuccessCount;
                batch.EirFailed = eirResult.FailedCount;
                batch.EirSkipped = eirResult.SkippedCount;

                _logger.LogInformation(
                    "Phase 3 EIR Recompute — Success={S}, Failed={F}, Skipped={Sk}",
                    eirResult.SuccessCount, eirResult.FailedCount, eirResult.SkippedCount);

                if (eirResult.FailedCount > 0)
                {
                    foreach (var detail in eirResult.FailureDetails)
                        _logger.LogWarning("EIR recompute failure: {Detail}", detail);
                }

                // ── PHASE 4: Sub-Portfolio EIR Rollup ──────────────────────────────────────
                // Only run if at least one holding-level EIR was freshly computed in Phase 3.
                if (eirResult.SuccessCount > 0)
                {
                    await RollUpSubPortfolioEir(batch);
                }

                // ── AUDIT LOG + BATCH COMPLETION ────────────────────────────────────────────
                batch.CompletedAt = DateTime.UtcNow;
                await LogBatchCompletion(batch, model);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Critical error in Settlement Batch {BatchId}", batch.BatchId);
                batch.CompletedAt = DateTime.UtcNow;
                await LogBatchCompletion(batch, model);
                if (model != null)
                    await _eodStage.CompleteStageAsync(EodStage.SettlementAndEir, model, batch.BusinessDate,
                        EodStageOutcome.Failure(ex.Message));
            }
            finally
            {
                if (lockAcquired)
                    await ReleaseSettlementLock(batch);
            }
        }

        // ════════════════════════════════════════════════════════════════
        // STEP 1 — JOB INITIALIZATION
        // ════════════════════════════════════════════════════════════════

        // Fixed key for the Postgres advisory lock guarding this batch type. Arbitrary but
        // must stay constant across deploys/instances — it's the shared name two overlapping
        // runs would both try to acquire.
        private const long SettlementAdvisoryLockKey = 918273645L;

        private async Task<bool> AcquireSettlementLock(SettlementBatchResult batch)
        {
            // Atomic DB-level lock first: pg_try_advisory_lock is a single round-trip that
            // either grants exclusive ownership of this key or returns false immediately.
            // This closes the race the Processing-trades check alone can't: two overlapping
            // invocations could otherwise both observe zero Processing trades and both proceed,
            // since that check is a plain read with no exclusivity of its own.
            var connection = _dbContext.Database.GetDbConnection();
            if (connection.State != System.Data.ConnectionState.Open)
                await connection.OpenAsync();

            await using (var lockCommand = connection.CreateCommand())
            {
                lockCommand.CommandText = "SELECT pg_try_advisory_lock(@key)";
                var keyParam = lockCommand.CreateParameter();
                keyParam.ParameterName = "key";
                keyParam.Value = SettlementAdvisoryLockKey;
                lockCommand.Parameters.Add(keyParam);

                // Convert rather than unbox: Postgres returns Boolean here, but the scalar's
                // CLR type is provider-dependent (SQLite, used by the tests, returns Int64).
                // Convert.ToBoolean handles both and is identical for Postgres' Boolean.
                var acquired = Convert.ToBoolean(await lockCommand.ExecuteScalarAsync());
                if (!acquired)
                {
                    _logger.LogWarning(
                        "Settlement Batch {BatchId} ABORTED — another settlement batch instance already holds the advisory lock",
                        batch.BatchId);
                    return false;
                }
            }

            // Check for any transactions currently in Processing state
            // which indicates a previous batch is still running
            var processingTrades = await _securityTrxRepo.GetAsync(x =>
                x.SettlementStatus == SettlementStatus.Processing);

            if (processingTrades.Any())
            {
                _logger.LogWarning("Settlement Batch {BatchId} ABORTED — previous batch still has {Count} trades in Processing state",
                    batch.BatchId, processingTrades.Count());
                await ReleaseSettlementLock(batch);
                return false;
            }

            _logger.LogInformation("Settlement lock acquired for Batch {BatchId}, BusinessDate={Date}",
                batch.BatchId, batch.BusinessDate);
            return true;
        }

        private async Task ReleaseSettlementLock(SettlementBatchResult batch)
        {
            try
            {
                var connection = _dbContext.Database.GetDbConnection();
                if (connection.State != System.Data.ConnectionState.Open)
                    return; // nothing to release if the connection is already gone

                await using var unlockCommand = connection.CreateCommand();
                unlockCommand.CommandText = "SELECT pg_advisory_unlock(@key)";
                var keyParam = unlockCommand.CreateParameter();
                keyParam.ParameterName = "key";
                keyParam.Value = SettlementAdvisoryLockKey;
                unlockCommand.Parameters.Add(keyParam);
                await unlockCommand.ExecuteScalarAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to release settlement advisory lock for Batch {BatchId}", batch.BatchId);
            }
        }

        // ════════════════════════════════════════════════════════════════
        // STEP 2 — FETCH ELIGIBLE TRADES
        // ════════════════════════════════════════════════════════════════

        private async Task<List<SecurityTransaction>> FetchEligibleTrades(DateOnly businessDate)
        {
            // Fetch approved, un-journaled trades whose value date = today and are not yet
            // settled. PRD Step 2: Settlement_Status != 'Settled' — this deliberately includes
            // Failed so a trade that failed for a since-corrected reason (e.g. a GL mapping that
            // was missing and has now been fixed) is picked up again on the next run, rather than
            // being permanently excluded once marked Failed.
            var trades = await _securityTrxRepo.GetAsync(x =>
                x.ValueDate == businessDate &&
                x.SettlementStatus != SettlementStatus.Settled &&
                x.IsCompleted == true &&
                !x.IsJournalPosted);

            // Deterministic ordering:
            // SecurityBookingId groups by (SubPortfolio, Instrument) → TradeDate → Id
            return trades
                .OrderBy(t => t.SecurityBookingId)
                .ThenBy(t => t.TradeDate)
                .ThenBy(t => t.Id)
                .ToList();
        }

        // ════════════════════════════════════════════════════════════════
        // STEP 3 — PRE-SETTLEMENT VALIDATION LAYER
        // ════════════════════════════════════════════════════════════════

        private async Task<(List<SecurityTransaction> valid, int skipped)> ValidateTrades(List<SecurityTransaction> trades, DateOnly businessDate)
        {
            var validTrades = new List<SecurityTransaction>();
            int skippedCount = 0;

            foreach (var trade in trades)
            {
                var result = await ValidateSingleTrade(trade, businessDate);

                if (result.IsValid)
                {
                    validTrades.Add(trade);
                }
                else
                {
                    skippedCount++;
                    // Pre-settlement validation failed (e.g. missing/inactive GL mapping, inactive
                    // sub-portfolio, maturity lock, insufficient position, booking not found). NOTHING has
                    // been posted to the GL, so leave the trade UnSettled — not Failed. It then (a) stays in
                    // the UI "unsettled trades" count as a genuinely pending trade, and (b) is retried on the
                    // next run once the cause is corrected (FetchEligibleTrades picks up any non-Settled,
                    // un-posted trade). The failure reason and IsSettlementSuccessful=false are still recorded,
                    // and this run still reports the skip on its activity log, so the error stays visible.
                    trade.SettlementStatus = SettlementStatus.UnSettled;
                    trade.SettlementErrorMessage = $"{result.ErrorCode}: {result.ErrorMessage}";
                    trade.SettlementAttemptedAt = DateTime.UtcNow;
                    trade.IsSettlementSuccessful = false;
                    await _securityTrxRepo.UpdateAsync(trade);

                    _logger.LogWarning("Trade {TxnId} failed validation: {ErrorCode} - {ErrorMessage}",
                        trade.TransactionId, result.ErrorCode, result.ErrorMessage);
                }
            }

            return (validTrades, skippedCount);
        }

        private async Task<TradeValidationResult> ValidateSingleTrade(SecurityTransaction trade, DateOnly businessDate)
        {
            // ── Trade Integrity ──
            if (!trade.IsCompleted)
                return Fail(SettlementErrorCodes.TRADE_NOT_APPROVED, "Trade is not completed/approved");

            if (trade.SettlementStatus == SettlementStatus.Settled)
                return Fail(SettlementErrorCodes.TRADE_ALREADY_SETTLED, "Trade is already settled");

            // NOTE: We do NOT check IsJournalPosted here — the settlement engine posts
            // journals itself on value date, exactly as same-day booking does.

            // ── Booking Exists ──
            var booking = await _securityBookingRepo.GetByIdAsync(trade.SecurityBookingId);
            if (booking == null)
                return Fail(SettlementErrorCodes.BOOKING_NOT_FOUND, $"SecurityBooking {trade.SecurityBookingId} not found");

            // ── Instrument Maturity ──
            if (booking.MaturityDate < businessDate)
                return Fail(SettlementErrorCodes.INSTRUMENT_MATURED, $"Instrument matured on {booking.MaturityDate}");

            // ── Maturity Processing Lock (Maturity Engine Step 2) ──
            // The Maturity Engine locks a position while it is mid-settlement so a concurrent
            // sale/transfer can't change the balance it's about to derecognise. Distinct from the
            // date-based check above: this also blocks same-day settlement on the maturity date
            // itself while a run is in progress, and blocks a retry day for a still-partially-
            // settled position.
            if (booking.MaturityProcessingStatus == MaturityProcessingStatus.Processing)
                return Fail(SettlementErrorCodes.MATURITY_PROCESSING_LOCK,
                    "Instrument is currently locked for maturity settlement");

            // ── Sub-Portfolio Validation ──
            if (booking.SubPortfolioId.HasValue)
            {
                var subPortfolio = await _subPortfolioRepo.GetByIdAsync(booking.SubPortfolioId.Value);
                if (subPortfolio != null && subPortfolio.Status != SubPortfolioStatus.Active)
                    return Fail(SettlementErrorCodes.SUB_PORTFOLIO_INACTIVE, "Sub-portfolio is not active");
            }

            // ── Sell-Specific: Position Validation ──
            if (trade.BookingTransactionType == BookingTransactionType.Sell
                && trade.BookingType == BookingType.CouterParty)
            {
                var currentFaceValue = booking.FaceValue;

                // FVOCI & HTM: no short positions allowed
                if (booking.Portfolio_Type_Category != Portfolio_Type_Category.FVPL)
                {
                    if (Math.Abs(trade.FaceValue) > currentFaceValue)
                        return Fail(SettlementErrorCodes.INSUFFICIENT_POSITION,
                            $"Sell FV {trade.FaceValue} exceeds position {currentFaceValue}. Short not allowed for {booking.Portfolio_Type_Category}");
                }
            }

            return new TradeValidationResult { IsValid = true };
        }

        private static TradeValidationResult Fail(string code, string message) =>
            new() { IsValid = false, ErrorCode = code, ErrorMessage = message };

        // ════════════════════════════════════════════════════════════════
        // STEP 4 — GROUPING & ORDERING
        // ════════════════════════════════════════════════════════════════

        private Dictionary<SettlementBucketKey, List<SecurityTransaction>> GroupIntoBuckets(
            List<SecurityTransaction> trades)
        {
            // Group by the atomic settlement unit: (Portfolio/SubPortfolio proxy, Instrument)
            // SecurityBookingId naturally groups by (SubPortfolio + Instrument) since each
            // SecurityBooking = one instrument in one sub-portfolio.
            // We use SecurityBookingId as the bucket key proxy, but structure it properly.

            var buckets = new Dictionary<SettlementBucketKey, List<SecurityTransaction>>();

            foreach (var trade in trades)
            {
                // Resolve the bucket key from the trade's booking
                var key = new SettlementBucketKey
                {
                    PortfolioId = trade.SecurityBookingId,    // Booking serves as portfolio+instrument grouping
                    SubPortfolioId = trade.SecurityBookingId,  // Same — booking IS the holding
                    InstrumentId = trade.SecurityBookingId     // SecurityBooking = (SubPortfolio, Instrument)
                };

                if (!buckets.ContainsKey(key))
                    buckets[key] = new List<SecurityTransaction>();

                buckets[key].Add(trade);
            }

            // Sort trades within each bucket by timestamp, then ID
            foreach (var bucket in buckets.Values)
            {
                bucket.Sort((a, b) =>
                {
                    var dateCompare = a.TradeDate.CompareTo(b.TradeDate);
                    return dateCompare != 0 ? dateCompare : a.Id.CompareTo(b.Id);
                });
            }

            return buckets;
        }

        // ════════════════════════════════════════════════════════════════
        // STEPS 5-10 — PER-BUCKET PROCESSING (ATOMIC)
        // ════════════════════════════════════════════════════════════════

        private async Task<BucketResult> ProcessBucket(
            SettlementBucketKey key,
            List<SecurityTransaction> trades,
            DateOnly businessDate)
        {
            var result = new BucketResult { Key = key };

            _logger.LogInformation("Processing bucket {Bucket} with {Count} trades", key.Label, trades.Count);

            // ── PRE-STEP: Obtain system auth for journal posting ──
            // Journal posting goes to the external GL system — get a system token once per bucket.
            var (systemUser, token) = await GetSystemAuthAsync();

            // ── STEP A: Post GL journals for every trade in this bucket ──
            // This mirrors what ProcessBuyTransaction / ProcessSellTransaction does on trade date.
            // Done BEFORE the DB transaction so that if a journal post fails we abort without
            // touching position state.
            //
            // Journal posting is an external GL call and cannot be rolled back by the local DB
            // transaction below. If trade N fails after trades 1..N-1 already posted, those
            // earlier journals remain live on the GL with no local settlement record — there is
            // no automated reversal path in this codebase (JournalTransactionReversal exists as
            // an entity but is never wired to a posting service). Those earlier trades must not
            // be silently marked Failed like ones that never reached the GL at all — they are
            // flagged distinctly below so the divergence is visible and reconcilable by hand.
            var journalPosted = new List<SecurityTransaction>();

            foreach (var trade in trades)
            {
                try
                {
                    await PostJournalForTrade(trade, systemUser, token, businessDate);
                    journalPosted.Add(trade);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex,
                        "Journal posting failed for trade {TxnId} in bucket {Bucket}. " +
                        "{PostedCount} trade(s) in this bucket already have journals posted to the GL " +
                        "and require manual reconciliation: {PostedTxnIds}",
                        trade.TransactionId, key.Label, journalPosted.Count,
                        string.Join(",", journalPosted.Select(t => t.TransactionId)));

                    result.Success = false;
                    result.ErrorMessage = journalPosted.Any()
                        ? $"Journal posting failed for trade {trade.TransactionId}: {ex.Message}. " +
                          $"WARNING: {journalPosted.Count} trade(s) already posted to GL and require " +
                          $"manual reversal: {string.Join(",", journalPosted.Select(t => t.TransactionId))}"
                        : $"Journal posting failed for trade {trade.TransactionId}: {ex.Message}";
                    result.TradesFailed = trades.Count;

                    // JournalPostingService attaches the serialized request/response to the exception's
                    // Data on a permanent failure (it never gets to return a JournalPostResponse in that
                    // case), so this is the only place that data is still reachable — AccountEntry.* only
                    // ever assigns transaction.JournalPayload/JournalResponse AFTER PostJournal succeeds,
                    // which this trade never reached.
                    var failedRequestPayload = ex.Data.Contains("JournalRequestPayload")
                        ? ex.Data["JournalRequestPayload"] as string : null;
                    var failedResponsePayload = ex.Data.Contains("JournalResponsePayload")
                        ? ex.Data["JournalResponsePayload"] as string : null;

                    // The trade that actually failed did NOT post to the GL — PostJournalForTrade threw
                    // before this trade was added to journalPosted, so nothing hit the ledger for it. Leave
                    // it UnSettled (not Failed) so it stays in the UI "unsettled trades" count and is retried
                    // next run, with the failure reason recorded. (The sibling trades that DID post are the
                    // ones flagged Failed + IsJournalPosted below — those genuinely need reconciliation.)
                    try
                    {
                        trade.SettlementStatus = SettlementStatus.UnSettled;
                        trade.SettlementErrorMessage = $"Journal posting failed: {ex.Message}";
                        trade.SettlementAttemptedAt = DateTime.UtcNow;
                        trade.IsSettlementSuccessful = false;
                        if (failedRequestPayload != null) trade.JournalPayload = failedRequestPayload;
                        if (failedResponsePayload != null) trade.JournalResponse = failedResponsePayload;
                        await _securityTrxRepo.UpdateAsync(trade);
                    }
                    catch (Exception markEx)
                    {
                        _logger.LogError(markEx, "Failed to flag journal-failed trade {TxnId}", trade.TransactionId);
                    }
                    result.FailedTradeDetails.Add(new SettlementFailure
                    {
                        TransactionId = trade.TransactionId,
                        SecurityCode = trade.SecurityCode,
                        Step = "GL journal posting",
                        Error = ex.Message,
                        JournalRequest = failedRequestPayload,
                        JournalResponse = failedResponsePayload
                    });

                    foreach (var posted in journalPosted)
                    {
                        posted.SettlementStatus = SettlementStatus.Failed;
                        posted.SettlementErrorMessage =
                            $"GL journal already posted but bucket aborted (trade {trade.TransactionId} failed) — REQUIRES MANUAL GL RECONCILIATION";
                        posted.SettlementAttemptedAt = DateTime.UtcNow;
                        posted.IsSettlementSuccessful = false;
                        posted.IsJournalPosted = true;
                        try { await _securityTrxRepo.UpdateAsync(posted); }
                        catch (Exception markEx)
                        {
                            _logger.LogError(markEx,
                                "Failed to flag GL-posted-but-aborted trade {TxnId}", posted.TransactionId);
                        }
                        result.FailedTradeDetails.Add(new SettlementFailure
                        {
                            TransactionId = posted.TransactionId,
                            SecurityCode = posted.SecurityCode,
                            Step = "GL posted but bucket aborted — manual reconciliation",
                            Error = $"Aborted because trade {trade.TransactionId} failed: {ex.Message}",
                            // This trade's OWN PostJournalForTrade already succeeded, so AccountEntry.*
                            // already stamped these onto the entity — just surface them in the log too.
                            JournalRequest = posted.JournalPayload,
                            JournalResponse = posted.JournalResponse
                        });
                    }

                    return result;
                }
            }

            // ── STEP 10: Per-bucket atomic DB transaction (position updates only) ──
            await using var transaction = await _dbContext.Database.BeginTransactionAsync();

            try
            {
                // STEP 5.1: Load holding state (SecurityBooking)
                var bookingId = trades.First().SecurityBookingId;
                var booking = await _securityBookingRepo.GetByIdAsync(bookingId);

                if (booking == null)
                {
                    result.Success = false;
                    result.ErrorMessage = $"Booking {bookingId} not found";
                    result.TradesFailed = trades.Count;
                    await transaction.RollbackAsync();

                    foreach (var trade in trades)
                    {
                        try
                        {
                            trade.SettlementStatus = SettlementStatus.Failed;
                            trade.SettlementErrorMessage = $"Booking {bookingId} not found";
                            trade.SettlementAttemptedAt = DateTime.UtcNow;
                            trade.IsSettlementSuccessful = false;
                            await _securityTrxRepo.UpdateAsync(trade);
                        }
                        catch (Exception markEx)
                        {
                            _logger.LogError(markEx, "Failed to flag booking-not-found trade {TxnId}", trade.TransactionId);
                        }
                        result.FailedTradeDetails.Add(new SettlementFailure
                        {
                            TransactionId = trade.TransactionId,
                            SecurityCode = trade.SecurityCode,
                            Step = "Load holding (SecurityBooking)",
                            Error = $"Booking {bookingId} not found"
                        });
                    }
                    return result;
                }

                // Load product for EIR computation
                var product = await _productRepo.GetByIdAsync(booking.ProductId);

                // Mark all trades as Processing
                foreach (var trade in trades)
                {
                    trade.SettlementStatus = SettlementStatus.Processing;
                    await _securityTrxRepo.UpdateAsync(trade);
                }

                // STEP 5.2/6: Apply each trade to position sequentially
                bool eirRecomputeRequired = false;

                foreach (var trade in trades)
                {
                    try
                    {
                        ApplyTradeToHolding(booking, trade);

                        //// STEP 7: Track EIR recompute flag
                        //if (trade.BookingTransactionType == BookingTransactionType.Buy
                        //    && trade.BookingType == BookingType.CouterParty)
                        //{
                        //    eirRecomputeRequired = true;
                        //}

                        // STEP 7: Track EIR recompute flag.
                        // PRD §3: trigger on any BUY settlement (FVPL/FVOCI/HTM, both CouterParty
                        // and Customer). SELL settlements must NOT set this flag.
                        if (trade.BookingTransactionType == BookingTransactionType.Buy)
                        {
                            eirRecomputeRequired = true;
                        }

                        // Mark trade as settled.
                        // The GL journal was already posted for every trade in this bucket during
                        // STEP 9 (PostJournalForTrade) before this atomic block began — so flag the
                        // trade posted here. Without this, a settled trade shows "Not Posted" in the
                        // Trades tab (PostingStatus binds to IsJournalPosted) even though its journal
                        // is live on the GL and visible in the Audit tab.
                        trade.SettlementStatus = SettlementStatus.Settled;
                        trade.IsFutureTransaction = false;
                        trade.SettleDate = businessDate;
                        trade.SettlementAttemptedAt = DateTime.UtcNow;
                        trade.IsSettlementSuccessful = true;
                        trade.IsJournalPosted = true;
                        // Clear any reason left by a prior failed/retried attempt now that it settled,
                        // so a settled trade never carries a stale failure message.
                        trade.SettlementErrorMessage = null;
                        await _securityTrxRepo.UpdateAsync(trade);

                        result.TradesProcessed++;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Trade {TxnId} position update failed in bucket {Bucket}",
                            trade.TransactionId, key.Label);

                        trade.SettlementStatus = SettlementStatus.Failed;
                        trade.SettlementErrorMessage = ex.Message;
                        trade.SettlementAttemptedAt = DateTime.UtcNow;
                        trade.IsSettlementSuccessful = false;
                        result.TradesFailed++;

                        // Per spec: If any trade in the bucket fails, rollback entire bucket
                        throw;
                    }
                }

                // STEP 7: Flag holding for EIR recompute if any BUY settled in this bucket.
                // Phase 3 (IEirRecomputeService) processes all flagged holdings AFTER all
                // buckets complete, using the final post-settlement BookValue as the anchor.
                // PRD §3: only BUY triggers recompute; §5.2: shorts/flat clear the flag.
                if (eirRecomputeRequired && booking.FaceValue > 0)
                {
                    booking.EIR_Recompute_Flag = true;
                    result.EirRecomputeRequired = true;
                    _logger.LogInformation(
                        "EIR_Recompute_Flag set for booking {BookingId} — BUY settled, FaceValue={FV}",
                        booking.Id, booking.FaceValue);
                }
                else if (booking.FaceValue <= 0)
                {
                    // Short or flat position — clear flag and EIR per PRD §5.2
                    booking.EIR_Recompute_Flag = false;
                    booking.PortfolioEIR = 0;
                }

                // STEP 6: Finalize holding state
                booking.SettlementStatus = SettlementStatus.Settled;
                booking.SettleDate = businessDate;
                booking.SettlementRemark = $"Batch settled {result.TradesProcessed} trades";
                booking.IsSettlementFinalized = true;
                await _securityBookingRepo.UpdateAsync(booking);

                // STEP 8-9: SubPortfolio aggregation happens after all buckets complete (AggregateSubPortfolios).
                // EIR_Recompute_Flag is set on the holding (SecurityBooking) for BUY settlements —
                // see STEP 7 above. NeedsEirRecompute on SubPortfolio removed (holding-level flag is
                // the single source of truth per PRD §3).

                //// STEP 7: Compute Portfolio EIR if any buy settled in this bucket
                //if (eirRecomputeRequired && booking.FaceValue > 0)
                //{
                //    ComputePortfolioEir(booking, product, businessDate);
                //    result.EirRecomputeRequired = true;
                //}
                //else if (booking.FaceValue <= 0)
                //{
                //    // Short or flat position — clear EIR
                //    booking.PortfolioEIR = 0;
                //}

                //// STEP 6: Finalize holding state
                //booking.SettlementStatus = SettlementStatus.Settled;
                //booking.SettleDate = businessDate;
                //booking.SettlementRemark = $"Batch settled {result.TradesProcessed} trades";
                //booking.IsSettlementFinalized = true;
                //await _securityBookingRepo.UpdateAsync(booking);

                //// STEP 8-9: Flag SubPortfolio for aggregation (done after all buckets complete)
                //if (result.EirRecomputeRequired && booking.SubPortfolioId.HasValue)
                //{
                //    var subPortfolio = await _subPortfolioRepo.GetByIdAsync(booking.SubPortfolioId.Value);
                //    if (subPortfolio != null)
                //    {
                //        subPortfolio.NeedsEirRecompute = true;
                //        await _subPortfolioRepo.UpdateAsync(subPortfolio);
                //    }
                //}

                // COMMIT the atomic bucket transaction
                await transaction.CommitAsync();

                result.Success = true;
                _logger.LogInformation("Bucket {Bucket} settled successfully: {Processed} trades",
                    key.Label, result.TradesProcessed);
            }
            catch (Exception ex)
            {
                // STEP 10: Rollback entire bucket on failure
                await transaction.RollbackAsync();

                result.Success = false;
                result.ErrorMessage = ex.Message;
                if (result.TradesFailed == 0)
                    result.TradesFailed = trades.Count;

                _logger.LogError(ex, "Bucket {Bucket} ROLLED BACK: {Error}", key.Label, ex.Message);

                // Mark all trades in the bucket as failed (outside the rolled-back transaction)
                foreach (var trade in trades)
                {
                    try
                    {
                        // The GL journals for this bucket were already posted (STEP 9) before the
                        // atomic position block that just rolled back. The rollback reverts only local
                        // position state — it cannot un-post the GL entries. Flag the trade journal-
                        // posted so (a) the Trades tab reflects the live GL entry rather than showing
                        // "Not Posted", and (b) the re-run guard (!IsJournalPosted in FetchEligibleTrades)
                        // does not re-post and double-count. These trades need manual GL reconciliation.
                        trade.SettlementStatus = SettlementStatus.Failed;
                        trade.SettlementErrorMessage =
                            $"Bucket rollback after GL post — REQUIRES MANUAL GL RECONCILIATION: {ex.Message}";
                        trade.SettlementAttemptedAt = DateTime.UtcNow;
                        trade.IsSettlementSuccessful = false;
                        trade.IsJournalPosted = true;
                        await _securityTrxRepo.UpdateAsync(trade);
                    }
                    catch (Exception markEx)
                    {
                        _logger.LogError(markEx, "Failed to mark trade {TxnId} as failed after rollback",
                            trade.TransactionId);
                    }
                    result.FailedTradeDetails.Add(new SettlementFailure
                    {
                        TransactionId = trade.TransactionId,
                        SecurityCode = trade.SecurityCode,
                        Step = "Position update / bucket commit",
                        Error = ex.Message
                    });
                }
            }

            return result;
        }

        // ════════════════════════════════════════════════════════════════
        // JOURNAL POSTING — fires GL entries on value date
        // Mirrors ProcessBuyTransaction / ProcessSellTransaction in
        // SecurityBookingRequestService for same-day (non-future) trades.
        // ════════════════════════════════════════════════════════════════

        private async Task PostJournalForTrade(
            SecurityTransaction trade, AppUser systemUser, string token, DateOnly businessDate)
        {
            // Load the booking to get portfolio type (needed for routing)
            var booking = await _securityBookingRepo.GetByIdAsync(trade.SecurityBookingId);
            if (booking == null)
                throw new InvalidOperationException($"Booking {trade.SecurityBookingId} not found for journal posting");

            var calc = BuildCalcFromTransaction(trade, booking);

            // The requestId in AccountEntry is used as a GL reference identifier.
            // In settlement context we use the booking ID as the reference anchor.
            var bookingId = booking.Id;
            var requestId = booking.Id;

            if (trade.BookingTransactionType == BookingTransactionType.Buy)
            {
                await DispatchBuyJournal(booking, trade, calc, systemUser, token, bookingId, requestId, businessDate);
            }
            else if (trade.BookingTransactionType == BookingTransactionType.Sell)
            {
                await DispatchSellJournal(booking, trade, calc, systemUser, token, bookingId, requestId);
            }

            _logger.LogInformation(
                "Journal posted for trade {TxnId} — {Type} {Portfolio}",
                trade.TransactionId, trade.BookingTransactionType, booking.Portfolio_Type_Category);
        }

        private async Task DispatchBuyJournal(
            SecurityBooking booking, SecurityTransaction trade,
            CalcInvestmentBondResponse calc, AppUser user, string token,
            Guid bookingId, Guid requestId, DateOnly businessDate)
        {
            var portfolioType = booking.Portfolio_Type_Category;
            var isCounterPartyBuy = trade.BookingType == BookingType.CouterParty;

            if (isCounterPartyBuy)
            {
                // Counter-party buy: bank is purchasing (long buy / additional buy)
                switch (portfolioType)
                {
                    case Portfolio_Type_Category.FVPL:
                        await _accountEntry.LongBuy(bookingId, requestId, user, trade, token, calc);
                        break;
                    case Portfolio_Type_Category.FVOCI:
                        await _accountEntry.Fvoci_LongBuy(bookingId, requestId, user, trade, token, calc);
                        break;
                    case Portfolio_Type_Category.Amortized_Cost:
                        await _accountEntry.Amortised_Buy(bookingId, requestId, user, trade, token, calc);
                        break;
                    default:
                        _logger.LogWarning("Unknown portfolio type {Type} for buy journal — skipped", portfolioType);
                        break;
                }
            }
            else
            {
                // Customer buy: bank is selling to customer (short buy to close / top-up)
                if (booking.FaceValue < 0)
                {
                    // Closing a short position
                    await _accountEntry.ShortBuy(bookingId, requestId, user, businessDate, trade, 0, token);
                }
                else
                {
                    switch (portfolioType)
                    {
                        case Portfolio_Type_Category.FVPL:
                            await _accountEntry.LongBuy(bookingId, requestId, user, trade, token, calc);
                            break;
                        case Portfolio_Type_Category.FVOCI:
                            await _accountEntry.Fvoci_LongBuy(bookingId, requestId, user, trade, token, calc);
                            break;
                        case Portfolio_Type_Category.Amortized_Cost:
                            await _accountEntry.Amortised_Buy(bookingId, requestId, user, trade, token, calc);
                            break;
                    }
                }
            }
        }

        private async Task DispatchSellJournal(
            SecurityBooking booking, SecurityTransaction trade,
            CalcInvestmentBondResponse calc, AppUser user, string token,
            Guid bookingId, Guid requestId)
        {
            var portfolioType = booking.Portfolio_Type_Category;
            var isCounterPartySell = trade.BookingType == BookingType.CouterParty;

            if (isCounterPartySell)
            {
                // Counter-party sell: bank is selling from its position
                bool isShortSale = booking.FaceValue <= 0
                    || Math.Abs(trade.FaceValue) > booking.FaceValue;

                if (isShortSale && portfolioType == Portfolio_Type_Category.FVPL)
                {
                    await _accountEntry.ShortSale(bookingId, requestId, trade, user, token, calc);
                }
                else
                {
                    switch (portfolioType)
                    {
                        case Portfolio_Type_Category.FVPL:
                            await _accountEntry.LongplusSell(bookingId, requestId, user, trade, token, booking);
                            break;
                        case Portfolio_Type_Category.FVOCI:
                            await _accountEntry.Fvoci_LongplusSell(bookingId, requestId, user, trade, token, booking);
                            break;
                        case Portfolio_Type_Category.Amortized_Cost:
                            await _accountEntry.Amortised_LongplusSell(bookingId, requestId, user, trade, token, booking);
                            break;
                        default:
                            _logger.LogWarning("Unknown portfolio type {Type} for sell journal — skipped", portfolioType);
                            break;
                    }
                }
            }
            else
            {
                // Customer sell: bank is buying back from customer
                switch (portfolioType)
                {
                    case Portfolio_Type_Category.FVPL:
                        await _accountEntry.LongplusSell(bookingId, requestId, user, trade, token, booking);
                        break;
                    case Portfolio_Type_Category.FVOCI:
                        await _accountEntry.Fvoci_LongplusSell(bookingId, requestId, user, trade, token, booking);
                        break;
                    case Portfolio_Type_Category.Amortized_Cost:
                        await _accountEntry.Amortised_LongplusSell(bookingId, requestId, user, trade, token, booking);
                        break;
                }
            }
        }

        /// <summary>
        /// Reconstructs a CalcInvestmentBondResponse from persisted transaction data.
        /// The trade already has all calculated values stored from when it was originally booked.
        /// </summary>
        private static CalcInvestmentBondResponse BuildCalcFromTransaction(
            SecurityTransaction trade, SecurityBooking booking)
        {
            // Clean (dirty-price) value of THIS trade — what the buy journal debits as face + premium/discount.
            var cleanValue = trade.FaceValue * (trade.Price / 100m);

            // Consideration = CleanValue + Accrued Interest (accrued was folded into it at booking time).
            // The AccountEntry buy builders post accrued and premium/discount as SEPARATE journal legs, read
            // from CouponReceivable / DiscountPremiumAmount / Premium / Discount — so every one of those must
            // be populated here or the leg is dropped and the journal fails "Total Debits != total credits".
            var accruedInterest = trade.Consideration - cleanValue;
            var premium = cleanValue > trade.FaceValue ? cleanValue - trade.FaceValue : 0m;   // FVOCI premium leg
            var discount = cleanValue < trade.FaceValue ? trade.FaceValue - cleanValue : 0m;   // FVOCI discount leg

            return new CalcInvestmentBondResponse
            {
                BondConsideration = trade.Consideration,
                CleanValue = cleanValue,
                CouponReceivable = accruedInterest,                 // FVPL/FVOCI/HTM accrued-interest debit leg
                DiscountPremiumAmount = trade.FaceValue - cleanValue, // FVPL leg: <0 = premium, >0 = discount
                Premium = premium,
                Discount = discount,
                AccruedInterest = accruedInterest,
                DirtyPrice = trade.Price,
                YieldRate = 0
            };
        }

        /// <summary>
        /// Creates a minimal system-identity AppUser for background journal posting.
        /// </summary>
        private static AppUser CreateSystemUser()
        {
            var identity = new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.Name,           "EOC_Settlement"),
                new Claim(ClaimTypes.NameIdentifier, "SYSTEM"),
                new Claim("branch",                  "HQ"),
                new Claim("branch_name",             "Head Office"),
                new Claim("branch_code",             "001"),
                new Claim("tenant_id",               "SYSTEM"),
                new Claim("roles",                   "EOC"),
            }, "System");

            return new AppUser(new ClaimsPrincipal(identity));
        }

        private async Task<(AppUser systemUser, string token)> GetSystemAuthAsync()
        {
            var loginResponse = await _loginService.SystemUserLogin();
            return (CreateSystemUser(), loginResponse?.access ?? string.Empty);
        }

        // ════════════════════════════════════════════════════════════════
        // CASA CUSTOMER TRADES — settled individually, not bucketed
        // ════════════════════════════════════════════════════════════════

        /// <summary>
        /// Settles CASA/interest-bearing customer trades deferred by
        /// CustomerTradeService.ApproveFromBookingRequestAsync. Unlike counter-party trades,
        /// each customer trade is its own settlement unit — it doesn't share a booking with
        /// other pending trades the way FVPL/FVOCI positions in the same bucket do — so these
        /// are processed one at a time rather than grouped into SettlementBucketKey buckets.
        /// Each outcome is still returned as a BucketResult so the caller can fold it into
        /// batch.BucketResults and reuse AggregateSubPortfolios/RollUpSubPortfolioEir/
        /// LogBatchCompletion unchanged.
        /// </summary>
        private async Task<List<BucketResult>> ProcessCasaCustomerTrades(
            List<SecurityTransaction> casaTrades, DateOnly businessDate)
        {
            var (systemUser, token) = await GetSystemAuthAsync();
            var results = new List<BucketResult>();

            foreach (var trade in casaTrades)
            {
                var key = new SettlementBucketKey
                {
                    PortfolioId = trade.SecurityBookingId,
                    SubPortfolioId = trade.SecurityBookingId,
                    InstrumentId = trade.SecurityBookingId
                };
                var result = new BucketResult { Key = key };

                try
                {
                    await _customerTradeService.SettleDeferredTradeAsync(trade, systemUser, token);

                    trade.SettlementStatus = SettlementStatus.Settled;
                    trade.IsFutureTransaction = false;
                    trade.SettleDate = businessDate;
                    trade.SettlementAttemptedAt = DateTime.UtcNow;
                    trade.IsSettlementSuccessful = true;
                    // Clear any reason left by a prior failed/retried attempt now that it settled.
                    trade.SettlementErrorMessage = null;
                    await _securityTrxRepo.UpdateAsync(trade);

                    result.Success = true;
                    result.TradesProcessed = 1;

                    _logger.LogInformation(
                        "CASA customer trade {TxnId} settled for value date {BusinessDate}",
                        trade.TransactionId, businessDate);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "CASA customer trade {TxnId} settlement failed", trade.TransactionId);

                    trade.SettlementStatus = SettlementStatus.Failed;
                    trade.SettlementErrorMessage = ex.Message;
                    trade.SettlementAttemptedAt = DateTime.UtcNow;
                    trade.IsSettlementSuccessful = false;
                    try { await _securityTrxRepo.UpdateAsync(trade); }
                    catch (Exception markEx)
                    {
                        _logger.LogError(markEx, "Failed to flag failed CASA trade {TxnId}", trade.TransactionId);
                    }

                    result.Success = false;
                    result.TradesFailed = 1;
                    result.ErrorMessage = ex.Message;
                    result.FailedTradeDetails.Add(new SettlementFailure
                    {
                        TransactionId = trade.TransactionId,
                        SecurityCode = trade.SecurityCode,
                        Step = "CASA customer trade settlement",
                        Error = ex.Message
                    });
                }

                results.Add(result);
            }

            return results;
        }

        // ════════════════════════════════════════════════════════════════
        // STEP 5/6 — APPLY TRADE TO HOLDING (Position Update Logic)
        // ════════════════════════════════════════════════════════════════

        private void ApplyTradeToHolding(SecurityBooking booking, SecurityTransaction trade)
        {
            if (trade.BookingTransactionType == BookingTransactionType.Buy)
            {
                ApplyBuyToHolding(booking, trade);
            }
            else if (trade.BookingTransactionType == BookingTransactionType.Sell)
            {
                ApplySellToHolding(booking, trade);
            }
        }

        private void ApplyBuyToHolding(SecurityBooking booking, SecurityTransaction trade)
        {
            // This buy is settling now (the settlement engine only picks up deferred future trades),
            // so move its quantity out of the pending bucket as it enters the live settled position
            // below. Floor at zero to stay safe against any drift. For discount instruments (which
            // still book their whole face onto the booking) UnsettledFaceValue is 0, so this is a no-op.
            booking.UnsettledFaceValue = Math.Max(0m, booking.UnsettledFaceValue - trade.FaceValue);
            // Move the lot's pending book value into the settled BookValue (recalculated below).
            booking.UnsettledBookValue = Math.Max(0m, booking.UnsettledBookValue - trade.BookValue);

            if (trade.BookingType == BookingType.CouterParty)
            {
                // Counter-party buy: increases position
                booking.FaceValue += trade.FaceValue;
                booking.Position += trade.FaceValue;
                booking.Consideration += trade.Consideration;
            }
            else
            {
                // Customer buy: bank is selling (decreases position)
                booking.FaceValue -= trade.FaceValue;
                booking.Position -= trade.FaceValue;
                booking.Consideration -= trade.Consideration;
            }

            // Accumulate premium/discount from trade
            booking.Premium += trade.Premium;
            booking.Discount += trade.Discount;

            // Recalculate derived fields
            RecalculateHoldingState(booking);
        }

        private void ApplySellToHolding(SecurityBooking booking, SecurityTransaction trade)
        {
            if (trade.BookingType == BookingType.CouterParty)
            {
                // Counter-party sell: decreases position
                var saleRatio = booking.FaceValue > 0
                    ? trade.FaceValue / booking.FaceValue
                    : 0m;

                var premiumUnwind = booking.Premium * saleRatio;
                var discountUnwind = booking.Discount * saleRatio;

                booking.FaceValue -= trade.FaceValue;
                booking.Position -= trade.FaceValue;
                booking.Consideration -= trade.Consideration;
                booking.Premium -= premiumUnwind;
                booking.Discount -= discountUnwind;

                // FVPL: handle short creation
                if (booking.FaceValue < 0 && booking.Portfolio_Type_Category == Portfolio_Type_Category.FVPL)
                {
                    // Short position: clear premium/discount/EIR — shorts are trading
                    // liabilities measured at fair value, not amortized cost (PRD Step 5).
                    booking.Premium = 0;
                    booking.Discount = 0;
                    // Book Value = negative market-proceeds equivalent for the short portion
                    // (PRD: "New Holding State (After Short Creation) — Book Value = negative
                    // Market Proceeds equivalent"), using this trade's execution price.
                    var shortFace = -booking.FaceValue;
                    booking.BookValue = -(shortFace * (trade.Price / 100m));
                    // A short carries its weighted-average clean SALE price (the FVPL PRD "no weighted
                    // average for shorts" rule was cancelled) — blend this trade's price with any
                    // pre-existing short, face-weighted; still no premium/discount. (booking.WeightedAverage
                    // still holds the prior value here.) Mirrors PortFolioBalancing.porfolioUpdateForShortSale/
                    // ExtendShort on the booking path.
                    var priorShortFace = Math.Max(0m, -(booking.FaceValue + trade.FaceValue)); // 0 if was long/flat
                    var addedShortFace = shortFace - priorShortFace;
                    booking.WeightedAverage = shortFace > 0m
                        ? (priorShortFace * booking.WeightedAverage + addedShortFace * trade.Price) / shortFace
                        : trade.Price;
                    booking.PortfolioEIR = 0;
                    booking.Discount_Premium = 0;
                    return; // Skip normal recalculation
                }
            }
            else
            {
                // Customer sell: bank is buying (increases position)
                booking.FaceValue += trade.FaceValue;
                booking.Position += trade.FaceValue;
                booking.Consideration += trade.Consideration;
                booking.Premium += trade.Premium;
                booking.Discount += trade.Discount;
            }

            RecalculateHoldingState(booking);
        }

        private static void RecalculateHoldingState(SecurityBooking booking)
        {
            booking.Discount_Premium = booking.Premium - booking.Discount;
            booking.BookValue = booking.FaceValue + booking.Premium - booking.Discount;

            if (booking.FaceValue > 0)
                booking.WeightedAverage = (booking.BookValue / booking.FaceValue) * 100m;
            else
                booking.WeightedAverage = 0;
        }

        //// ════════════════════════════════════════════════════════════════
        //// STEP 7 — EIR RECOMPUTATION
        //// ════════════════════════════════════════════════════════════════

        //private void ComputePortfolioEir(SecurityBooking booking, Product? product, DateOnly businessDate)
        //{
        //    if (product == null || !product.CouponRate.HasValue || !product.CouponFrequency.HasValue)
        //    {
        //        _logger.LogWarning("Cannot compute EIR for booking {BookingId}: product data missing", booking.Id);
        //        return;
        //    }

        //    if (product.MaturityDate <= businessDate)
        //    {
        //        _logger.LogWarning("Cannot compute EIR for booking {BookingId}: instrument matured", booking.Id);
        //        return;
        //    }

        //    try
        //    {
        //        booking.PortfolioEIR = BondsCalculator.ComputePortfolioEir(
        //            booking.BookValue,
        //            booking.FaceValue,
        //            product.CouponRate.Value,
        //            businessDate,
        //            product.MaturityDate,
        //            (int)product.CouponFrequency.Value,
        //            (int)product.CountBasis);

        //        _logger.LogInformation("Portfolio EIR recomputed for booking {BookingId}: {EIR}",
        //            booking.Id, booking.PortfolioEIR);
        //    }
        //    catch (InvalidOperationException ex)
        //    {
        //        _logger.LogError(ex, "Portfolio EIR validation failed for booking {BookingId}. EIR not updated.", booking.Id);
        //    }
        //}

        // ════════════════════════════════════════════════════════════════
        // STEPS 8-9 — SUB-PORTFOLIO AGGREGATION
        // ════════════════════════════════════════════════════════════════

        private async Task AggregateSubPortfolios(SettlementBatchResult batch)
        {
            // Collect distinct SubPortfolio IDs from successfully processed buckets
            var affectedSubPortfolioIds = new HashSet<Guid>();

            foreach (var bucketResult in batch.BucketResults.Where(b => b.Success))
            {
                // Resolve SubPortfolioId from the booking
                var bookingId = bucketResult.Key.PortfolioId; // PortfolioId = SecurityBookingId in our bucket key
                var booking = await _securityBookingRepo.GetByIdAsync(bookingId);
                if (booking?.SubPortfolioId != null)
                    affectedSubPortfolioIds.Add(booking.SubPortfolioId.Value);
            }

            if (affectedSubPortfolioIds.Count == 0)
            {
                _logger.LogInformation("No sub-portfolios to aggregate");
                return;
            }

            _logger.LogInformation("Aggregating {Count} sub-portfolios after settlement", affectedSubPortfolioIds.Count);

            foreach (var subPortfolioId in affectedSubPortfolioIds)
            {
                try
                {
                    await AggregateOneSubPortfolio(subPortfolioId, batch.BusinessDate);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to aggregate SubPortfolio {SubPortfolioId}", subPortfolioId);
                }
            }
        }

        private async Task AggregateOneSubPortfolio(Guid subPortfolioId, DateOnly businessDate)
        {
            var subPortfolio = await _subPortfolioRepo.GetByIdAsync(subPortfolioId);
            if (subPortfolio == null)
            {
                _logger.LogWarning("SubPortfolio {Id} not found for aggregation", subPortfolioId);
                return;
            }

            // Query all active bookings under this sub-portfolio with positive positions
            var bookings = await _securityBookingRepo.GetAsync(b =>
                b.SubPortfolioId == subPortfolioId
                && b.FaceValue > 0
                && b.SettlementStatus == SettlementStatus.Settled);

            var bookingList = bookings.ToList();

            // Roll up totals
            subPortfolio.TotalFaceValue = bookingList.Sum(b => b.FaceValue);
            subPortfolio.TotalBookValue = bookingList.Sum(b => b.BookValue);
            subPortfolio.TotalPremium = bookingList.Sum(b => b.Premium);
            subPortfolio.TotalDiscount = bookingList.Sum(b => b.Discount);


            // NOTE: SubPortfolioEIR is NOT set here. Phase 4 (RollUpSubPortfolioEir) owns
            // the weighted-average EIR rollup and runs after Phase 3 has produced fresh
            // holding-level EIRs from the EirRecomputeService.

            subPortfolio.LastAggregatedAt = DateTime.UtcNow;
            await _subPortfolioRepo.UpdateAsync(subPortfolio);

            _logger.LogInformation(
                "SubPortfolio {Id} aggregated: FV={FaceValue}, BV={BookValue}, EIR={EIR}",
                subPortfolioId, subPortfolio.TotalFaceValue, subPortfolio.TotalBookValue, subPortfolio.SubPortfolioEIR);

            //// Compute Sub-Portfolio EIR (weighted average by BookValue)
            //if (subPortfolio.NeedsEirRecompute && subPortfolio.TotalBookValue > 0)
            //{
            //    ComputeSubPortfolioEir(subPortfolio, bookingList);
            //}

            //subPortfolio.NeedsEirRecompute = false;
            //subPortfolio.LastAggregatedAt = DateTime.UtcNow;
            //await _subPortfolioRepo.UpdateAsync(subPortfolio);

            //_logger.LogInformation(
            //    "SubPortfolio {Id} aggregated: FV={FaceValue}, BV={BookValue}, EIR={EIR}",
            //    subPortfolioId, subPortfolio.TotalFaceValue, subPortfolio.TotalBookValue, subPortfolio.SubPortfolioEIR);
        }

        private void ComputeSubPortfolioEir(SubPortfolio subPortfolio, List<SecurityBooking> bookings)
        {
            // Sub-Portfolio EIR = Weighted average of booking-level EIRs, weighted by BookValue
            // Only include bookings that have a valid EIR (> 0) and positive BookValue
            var eirBookings = bookings
                .Where(b => b.PortfolioEIR > 0 && b.BookValue > 0)
                .ToList();

            if (eirBookings.Count == 0)
            {
                subPortfolio.SubPortfolioEIR = 0;
                return;
            }

            var totalWeight = eirBookings.Sum(b => b.BookValue);
            if (totalWeight <= 0)
            {
                subPortfolio.SubPortfolioEIR = 0;
                return;
            }

            var weightedEir = eirBookings.Sum(b => b.PortfolioEIR * b.BookValue) / totalWeight;
            subPortfolio.SubPortfolioEIR = Math.Round(weightedEir, 6);

            _logger.LogInformation(
                "SubPortfolio {Id} EIR recomputed: {EIR} (from {Count} bookings, total weight {Weight})",
                subPortfolio.Id, subPortfolio.SubPortfolioEIR, eirBookings.Count, totalWeight);
        }

        // ════════════════════════════════════════════════════════════════
        // PHASE 4 — SUB-PORTFOLIO EIR ROLLUP
        // ════════════════════════════════════════════════════════════════

        /// <summary>
        /// Phase 4: After Phase 3 has written fresh holding-level EIRs, re-read every
        /// affected SubPortfolio's bookings and persist the weighted-average SubPortfolioEIR.
        /// Runs AFTER EirRecomputeService so SubPortfolioEIR always reflects the latest
        /// recomputed holding-level rates.
        /// </summary>
        private async Task RollUpSubPortfolioEir(SettlementBatchResult batch)
        {
            // Collect the same SubPortfolio IDs that were touched in this batch
            var affectedSubPortfolioIds = new HashSet<Guid>();

            foreach (var bucketResult in batch.BucketResults.Where(b => b.Success))
            {
                var bookingId = bucketResult.Key.PortfolioId;
                var booking = await _securityBookingRepo.GetByIdAsync(bookingId);
                if (booking?.SubPortfolioId != null)
                    affectedSubPortfolioIds.Add(booking.SubPortfolioId.Value);
            }

            if (affectedSubPortfolioIds.Count == 0)
                return;

            _logger.LogInformation(
                "Phase 4 EIR Rollup — processing {Count} sub-portfolio(s)", affectedSubPortfolioIds.Count);

            foreach (var subPortfolioId in affectedSubPortfolioIds)
            {
                try
                {
                    var subPortfolio = await _subPortfolioRepo.GetByIdAsync(subPortfolioId);
                    if (subPortfolio == null)
                    {
                        _logger.LogWarning("SubPortfolio {Id} not found for EIR rollup", subPortfolioId);
                        continue;
                    }

                    // Reload bookings — these now carry EIRs freshly written by Phase 3.
                    var bookings = (await _securityBookingRepo.GetAsync(b =>
                        b.SubPortfolioId == subPortfolioId
                        && b.FaceValue > 0
                        && b.SettlementStatus == SettlementStatus.Settled)).ToList();

                    ComputeSubPortfolioEir(subPortfolio, bookings);
                    await _subPortfolioRepo.UpdateAsync(subPortfolio);

                    _logger.LogInformation(
                        "Phase 4 EIR Rollup — SubPortfolio {Id}: SubPortfolioEIR={EIR}",
                        subPortfolioId, subPortfolio.SubPortfolioEIR);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex,
                        "Phase 4 EIR Rollup failed for SubPortfolio {SubPortfolioId}", subPortfolioId);
                }
            }
        }

        // ════════════════════════════════════════════════════════════════
        // STEPS 11-12 — AUDIT LOG & BATCH COMPLETION
        // ════════════════════════════════════════════════════════════════

        private async Task LogBatchCompletion(SettlementBatchResult batch, EocRequestModel? model)
        {
            var duration = batch.CompletedAt - batch.StartedAt;

            _logger.LogInformation(
                "═══ Settlement Batch {BatchId} COMPLETED ═══\n" +
                "  BusinessDate:   {BusinessDate}\n" +
                "  Duration:       {Duration:F1}s\n" +
                "  Trades Fetched: {Fetched}\n" +
                "  Trades Settled: {Settled}\n" +
                "  Trades Failed:  {Failed}\n" +
                "  Trades Skipped: {Skipped}\n" +
                "  Buckets Total:  {Buckets}\n" +
                "  Buckets Failed: {BucketsFailed}\n" +
                "  Status:         {Status}",
                batch.BatchId,
                batch.BusinessDate,
                duration.TotalSeconds,
                batch.TotalTradesFetched,
                batch.TotalTradesSettled,
                batch.TotalTradesFailed,
                batch.TotalTradesSkipped,
                batch.TotalBucketsProcessed,
                batch.TotalBucketsFailed,
                batch.IsSuccess ? "SUCCESS" : "COMPLETED WITH ERRORS");

            // Aggregate every failed trade's reason so the activity log spells out WHY a
            // settlement failed instead of publishing an empty Log Object.
            var failures = batch.BucketResults.SelectMany(b => b.FailedTradeDetails).ToList();
            var failureLogObjects = failures.Select(f => new LogObject
            {
                accountNumber = f.SecurityCode,
                securityCode = f.SecurityCode,
                transactionId = f.TransactionId,
                recordStatus = "Failed",
                processingStep = f.Step,
                reasonForFailure = f.Error,
                journalRequest = f.JournalRequest,
                journalResponse = f.JournalResponse
            }).ToList();
            var failureSummary = failures.Any()
                ? string.Join(" | ", failures.Select(f =>
                    $"{f.SecurityCode}/{f.TransactionId}: {f.Step} — {f.Error}"))
                : null;

            // Phase 3 (EIR recompute) is part of THIS combined stage. Fold its failure count into
            // the batch-completion summary + stage outcome so an EIR failure is not reported as a
            // clean run. Per-holding EIR detail is published separately by the EIR Recompute log.
            var totalStageFailed = batch.TotalTradesFailed + batch.EirFailed;
            if (batch.EirFailed > 0)
            {
                failureLogObjects.Add(new LogObject
                {
                    recordStatus = "Failed",
                    processingStep = "EIR Recompute (Phase 3)",
                    reasonForFailure = $"{batch.EirFailed} holding EIR recompute(s) failed — see the 'EIR Recompute' activity log for per-holding detail."
                });
            }
            var eirReason = batch.EirFailed > 0
                ? $"EIR recompute failed for {batch.EirFailed} holding(s) — see the 'EIR Recompute' activity log for per-holding detail."
                : null;
            var combinedFailureReason = string.Join(" || ",
                new[] { failureSummary, eirReason }.Where(s => !string.IsNullOrEmpty(s)));
            if (string.IsNullOrEmpty(combinedFailureReason)) combinedFailureReason = null;

            var settlementMessage =
                $"Trade Settlement completed. Settled:{batch.TotalTradesSettled}, Failed:{batch.TotalTradesFailed}, Skipped:{batch.TotalTradesSkipped}."
                + $" EIR Recompute: recomputed {batch.EirRecomputed}, failed {batch.EirFailed}, skipped {batch.EirSkipped}."
                + (failures.Any() ? $" First settlement failure: {failures[0].SecurityCode}/{failures[0].TransactionId} — {failures[0].Step}: {failures[0].Error}" : "");

            // Publish to EOC audit system if model provided
            if (model != null)
            {
                try
                {
                    await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                    {
                        RequestModel = model,
                        ActivityStatus = batch.IsSuccess ? "Completed" : "CompletedWithErrors",
                        LogMessage = settlementMessage,
                        LogLevel = (batch.IsSuccess ? LogLevel.Information : LogLevel.Error).ToString(),
                        AuditLogToken = "Null",
                        ImpactedDatabaseTables = new List<string> { "SecurityBookings", "SecurityTransactions" },
                        HasActivityRunEnded = true,
                        TotalSuccessful = batch.TotalTradesSettled,
                        TotalFailed = totalStageFailed,
                        IsSuccess = batch.IsSuccess,
                        Errors = combinedFailureReason,
                        LogObjects = failureLogObjects
                    });
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to publish EOC activity log for batch {BatchId}", batch.BatchId);
                }

                // Record the SettlementAndEir stage outcome (chain head) so successors can gate on it.
                await _eodStage.CompleteStageAsync(EodStage.SettlementAndEir, model, batch.BusinessDate, new EodStageOutcome
                {
                    Eligible = batch.TotalTradesFetched,
                    Processed = batch.TotalTradesSettled,
                    Skipped = batch.TotalTradesSkipped,
                    Failed = totalStageFailed,
                    Details = $"Settlement: fetched {batch.TotalTradesFetched}, settled {batch.TotalTradesSettled}, " +
                              $"failed {batch.TotalTradesFailed}, skipped {batch.TotalTradesSkipped}. " +
                              $"EIR Recompute: recomputed {batch.EirRecomputed}, failed {batch.EirFailed}, skipped {batch.EirSkipped}.",
                    FailureReason = combinedFailureReason
                });
            }
        }

    }
}
