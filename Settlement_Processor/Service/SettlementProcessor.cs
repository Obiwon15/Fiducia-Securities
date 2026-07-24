using Dapper;
using Npgsql;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.AccountEntryFeature;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model;
using RetailCore_Securities_Management.Service.Features.EirRecomputeFeature;
using RetailCore_Securities_Management.Service.Features.EocLogFeature;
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

        public SettlementProcessor(ILogger<SettlementProcessor> logger, SecurityDbContext dbContext, IGenericRepository<SecurityBooking> securityBookingRepo, IGenericRepository<SecurityTransaction> securityTrxRepo, IGenericRepository<Product> productRepo, IGenericRepository<SubPortfolio> subPortfolioRepo, IGenericRepository<PortfolioCategory> glMappingRepo, IEocLogService eocLogService, IAccountEntry accountEntry, ILoginService loginService, IEirRecomputeService eirRecomputeService)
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
        }

        // ════════════════════════════════════════════════════════════════
        // MAIN ENTRY POINT
        // ════════════════════════════════════════════════════════════════

        public async Task ProcessAsync(EocRequestModel? model = null)
        {
            var batch = new SettlementBatchResult
            {
                BatchId = model?.eocRunId ?? Guid.NewGuid(),
                BusinessDate = !string.IsNullOrEmpty(model?.coreBankingDate)
                    ? DateOnly.Parse(model.coreBankingDate)
                    : DateOnly.FromDateTime(DateTime.Now),
                StartedAt = DateTime.UtcNow
            };

            _logger.LogInformation("═══ Settlement Batch {BatchId} STARTED for {BusinessDate} ═══", batch.BatchId, batch.BusinessDate);

            try
            {
                // ── STEP 1: Job Initialization ──
                if (!await AcquireSettlementLock(batch))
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

                // ── STEP 4: Group Into Buckets ──
                var buckets = GroupIntoBuckets(validTrades);
                _logger.LogInformation("Grouped {TradeCount} trades into {BucketCount} buckets", validTrades.Count, buckets.Count);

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

                // ── PHASE 2: Sub-Portfolio Aggregation (FV / BV / Premium / Discount totals) ──
                await AggregateSubPortfolios(batch);

                // ── PHASE 3: EIR Recompute ──────────────────────────────────────────────────
                var eirResult = await _eirRecomputeService.RecomputeAsync(
                    batch.BusinessDate,
                    batch.BatchId.ToString());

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

                // ── STEPS 8-9: Sub-Portfolio Aggregation ──
                //await AggregateSubPortfolios(batch);

                //// ── STEPS 11-12: Audit Log + Batch Completion ──
                //batch.CompletedAt = DateTime.UtcNow;
                //await LogBatchCompletion(batch, model);
            }

            catch (Exception ex)
            {
                _logger.LogError(ex, "Critical error in Settlement Batch {BatchId}", batch.BatchId);
                batch.CompletedAt = DateTime.UtcNow;
                await LogBatchCompletion(batch, model);
            }
        }

        // ════════════════════════════════════════════════════════════════
        // STEP 1 — JOB INITIALIZATION
        // ════════════════════════════════════════════════════════════════

        private async Task<bool> AcquireSettlementLock(SettlementBatchResult batch)
        {
            // Check for any transactions currently in Processing state
            // which indicates a previous batch is still running
            var processingTrades = await _securityTrxRepo.GetAsync(x =>
                x.SettlementStatus == SettlementStatus.Processing);

            if (processingTrades.Any())
            {
                _logger.LogWarning("Settlement Batch {BatchId} ABORTED — previous batch still has {Count} trades in Processing state",
                    batch.BatchId, processingTrades.Count());
                return false;
            }

            _logger.LogInformation("Settlement lock acquired for Batch {BatchId}, BusinessDate={Date}",
                batch.BatchId, batch.BusinessDate);
            return true;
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
                x.SettlementStatus == SettlementStatus.UnSettled &&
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
                    trade.SettlementStatus = SettlementStatus.Failed;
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
            var loginResponse = await _loginService.SystemUserLogin();
            var systemUser = CreateSystemUser();
            var token = loginResponse?.access ?? string.Empty;

            // ── STEP A: Post GL journals for every trade in this bucket ──
            // This mirrors what ProcessBuyTransaction / ProcessSellTransaction does on trade date.
            // Done BEFORE the DB transaction so that if a journal post fails we abort without
            // touching position state.
            foreach (var trade in trades)
            {
                try
                {
                    await PostJournalForTrade(trade, systemUser, token, businessDate);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Journal posting failed for trade {TxnId} in bucket {Bucket}",
                        trade.TransactionId, key.Label);
                    result.Success = false;
                    result.ErrorMessage = $"Journal posting failed for trade {trade.TransactionId}: {ex.Message}";
                    result.TradesFailed = trades.Count;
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

                        // Mark trade as settled
                        trade.SettlementStatus = SettlementStatus.Settled;
                        trade.IsFutureTransaction = false;
                        trade.SettleDate = businessDate;
                        trade.SettlementAttemptedAt = DateTime.UtcNow;
                        trade.IsSettlementSuccessful = true;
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
                        trade.SettlementStatus = SettlementStatus.Failed;
                        trade.SettlementErrorMessage = $"Bucket rollback: {ex.Message}";
                        trade.SettlementAttemptedAt = DateTime.UtcNow;
                        trade.IsSettlementSuccessful = false;
                        await _securityTrxRepo.UpdateAsync(trade);
                    }
                    catch (Exception markEx)
                    {
                        _logger.LogError(markEx, "Failed to mark trade {TxnId} as failed after rollback",
                            trade.TransactionId);
                    }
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
            return new CalcInvestmentBondResponse
            {
                BondConsideration = trade.Consideration,
                Premium = trade.Premium,
                Discount = trade.Discount,
                DirtyPrice = trade.Price,
                CleanValue = booking.FaceValue > 0
                    ? trade.FaceValue * (trade.Price / 100m)
                    : 0m,
                AccruedInterest = 0,  // accrued interest was factored into Consideration at booking time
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
                    // Short position: clear premium/discount/EIR
                    booking.Premium = 0;
                    booking.Discount = 0;
                    booking.BookValue = 0;
                    booking.WeightedAverage = 0;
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

            // Publish to EOC audit system if model provided
            if (model != null)
            {
                try
                {
                    await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                    {
                        RequestModel = model,
                        ActivityStatus = batch.IsSuccess ? "Completed" : "CompletedWithErrors",
                        LogMessage = $"Trade Settlement completed. Settled:{batch.TotalTradesSettled}, Failed:{batch.TotalTradesFailed}, Skipped:{batch.TotalTradesSkipped}",
                        LogLevel = LogLevel.Information.ToString(),
                        AuditLogToken = "Null",
                        ImpactedDatabaseTables = new List<string> { "SecurityBookings", "SecurityTransactions" },
                        HasActivityRunEnded = true,
                        TotalSuccessful = batch.TotalTradesSettled,
                        TotalFailed = batch.TotalTradesFailed,
                        IsSuccess = batch.IsSuccess,
                        LogObjects = new List<LogObject>()
                    });
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to publish EOC activity log for batch {BatchId}", batch.BatchId);
                }
            }
        }

    }
}



/*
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
        private readonly string _connectionString;

        public SettlementProcessor(
            IConfiguration configuration,
            ILogger<SettlementProcessor> logger,
            SecurityDbContext dbContext,
            IGenericRepository<SecurityBooking> securityBookingRepo,
            IGenericRepository<SecurityTransaction> securityTrxRepo,
            IGenericRepository<Product> productRepo,
            IGenericRepository<SubPortfolio> subPortfolioRepo,
            IGenericRepository<PortfolioCategory> glMappingRepo,
            IEocLogService eocLogService)
        {
            _connectionString = configuration.GetConnectionString("JournalPostingConnectionString")
                           ?? throw new Exception("Database connection string not found in environment variables.");
            _logger = logger;
            _dbContext = dbContext;
            _securityBookingRepo = securityBookingRepo;
            _securityTrxRepo = securityTrxRepo;
            _productRepo = productRepo;
            _subPortfolioRepo = subPortfolioRepo;
            _glMappingRepo = glMappingRepo;
            _eocLogService = eocLogService;
        }

        // ════════════════════════════════════════════════════════════════
        // MAIN ENTRY POINT
        // ════════════════════════════════════════════════════════════════

        public async Task ProcessAsync(EocRequestModel? model = null)
        {
            var batch = new SettlementBatchResult
            {
                BatchId = model?.eocRunId ?? Guid.NewGuid(),
                BusinessDate = !string.IsNullOrEmpty(model?.coreBankingDate)
                    ? DateOnly.Parse(model.coreBankingDate)
                    : DateOnly.FromDateTime(DateTime.Now),
                StartedAt = DateTime.UtcNow
            };

            _logger.LogInformation("═══ Settlement Batch {BatchId} STARTED for {BusinessDate} ═══",
                batch.BatchId, batch.BusinessDate);

            try
            {
                // ── STEP 1: Job Initialization ──
                if (!await AcquireSettlementLock(batch))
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

                // ── STEP 4: Group Into Buckets ──
                var buckets = GroupIntoBuckets(validTrades);
                _logger.LogInformation("Grouped {TradeCount} trades into {BucketCount} buckets",
                    validTrades.Count, buckets.Count);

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

                // ── STEPS 8-9: Sub-Portfolio Aggregation ──
                await AggregateSubPortfolios(batch);

                // ── STEPS 11-12: Audit Log + Batch Completion ──
                batch.CompletedAt = DateTime.UtcNow;
                await LogBatchCompletion(batch, model);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Critical error in Settlement Batch {BatchId}", batch.BatchId);
                batch.CompletedAt = DateTime.UtcNow;
                await LogBatchCompletion(batch, model);
            }
        }

        // ════════════════════════════════════════════════════════════════
        // STEP 1 — JOB INITIALIZATION
        // ════════════════════════════════════════════════════════════════

        private async Task<bool> AcquireSettlementLock(SettlementBatchResult batch)
        {
            // Check for any transactions currently in Processing state
            // which indicates a previous batch is still running
            var processingTrades = await _securityTrxRepo.GetAsync(x =>
                x.SettlementStatus == SettlementStatus.Processing);

            if (processingTrades.Any())
            {
                _logger.LogWarning("Settlement Batch {BatchId} ABORTED — previous batch still has {Count} trades in Processing state",
                    batch.BatchId, processingTrades.Count());
                return false;
            }

            _logger.LogInformation("Settlement lock acquired for Batch {BatchId}, BusinessDate={Date}",
                batch.BatchId, batch.BusinessDate);
            return true;
        }

        // ════════════════════════════════════════════════════════════════
        // STEP 2 — FETCH ELIGIBLE TRADES
        // ════════════════════════════════════════════════════════════════

        private async Task<List<SecurityTransaction>> FetchEligibleTrades(DateOnly businessDate)
        {
            // Query: all trades with ValueDate = BusinessDate that are not yet settled
            // Ordered by: SubPortfolioId (portfolio proxy), ProductId (instrument), then timestamp
            var trades = await _securityTrxRepo.GetAsync(x =>
                x.ValueDate == businessDate &&
                x.SettlementStatus != SettlementStatus.Settled &&
                x.IsJournalPosted == true &&
                x.IsCompleted == true);

            // Apply deterministic ordering per spec:
            // Portfolio_ID → SubPortfolio_ID → Instrument_ID → Trade_Timestamp → Trade_ID
            return trades
                .OrderBy(t => t.SecurityBookingId)   // groups by booking (portfolio proxy)
                .ThenBy(t => t.TradeDate)
                .ThenBy(t => t.Id)
                .ToList();
        }

        // ════════════════════════════════════════════════════════════════
        // STEP 3 — PRE-SETTLEMENT VALIDATION LAYER
        // ════════════════════════════════════════════════════════════════

        private async Task<(List<SecurityTransaction> valid, int skipped)> ValidateTrades(
            List<SecurityTransaction> trades, DateOnly businessDate)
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
                    trade.SettlementStatus = SettlementStatus.Failed;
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

            if (!trade.IsJournalPosted)
                return Fail(SettlementErrorCodes.JOURNAL_NOT_POSTED, "Journal has not been posted");

            // ── Journal Confirmation (for future trades, verify CAMS posted) ──
            if (trade.IsFutureTransaction)
            {
                var journalConfirmed = await IsJournalPostedSuccessfullyAsync(trade.TransactionId, trade.ValueDate);
                if (!journalConfirmed)
                    return Fail(SettlementErrorCodes.JOURNAL_NOT_POSTED, "Journal not confirmed by CAMS");
            }

            // ── Booking Exists ──
            var booking = await _securityBookingRepo.GetByIdAsync(trade.SecurityBookingId);
            if (booking == null)
                return Fail(SettlementErrorCodes.BOOKING_NOT_FOUND, $"SecurityBooking {trade.SecurityBookingId} not found");

            // ── Instrument Maturity ──
            if (booking.MaturityDate < businessDate)
                return Fail(SettlementErrorCodes.INSTRUMENT_MATURED, $"Instrument matured on {booking.MaturityDate}");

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

            // STEP 10: Per-bucket atomic transaction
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

                // STEP 5.2/6: Process each trade sequentially, updating holding state
                bool eirRecomputeRequired = false;

                foreach (var trade in trades)
                {
                    try
                    {
                        ApplyTradeToHolding(booking, trade);

                        // STEP 7: Track EIR recompute flag
                        if (trade.BookingTransactionType == BookingTransactionType.Buy
                            && trade.BookingType == BookingType.CouterParty)
                        {
                            eirRecomputeRequired = true;
                        }

                        // Mark trade as settled
                        trade.SettlementStatus = SettlementStatus.Settled;
                        trade.IsFutureTransaction = false;
                        trade.SettleDate = businessDate;
                        trade.SettlementAttemptedAt = DateTime.UtcNow;
                        trade.IsSettlementSuccessful = true;
                        await _securityTrxRepo.UpdateAsync(trade);

                        result.TradesProcessed++;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Trade {TxnId} failed in bucket {Bucket}",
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

                // STEP 7: Compute Portfolio EIR if any buy settled in this bucket
                if (eirRecomputeRequired && booking.FaceValue > 0)
                {
                    ComputePortfolioEir(booking, product, businessDate);
                    result.EirRecomputeRequired = true;
                }
                else if (booking.FaceValue <= 0)
                {
                    // Short or flat position — clear EIR
                    booking.PortfolioEIR = 0;
                }

                // STEP 6: Finalize holding state
                booking.SettlementStatus = SettlementStatus.Settled;
                booking.SettleDate = businessDate;
                booking.SettlementRemark = $"Batch settled {result.TradesProcessed} trades";
                booking.IsSettlementFinalized = true;
                await _securityBookingRepo.UpdateAsync(booking);

                // STEP 8-9: Flag SubPortfolio for aggregation (done after all buckets complete)
                if (result.EirRecomputeRequired && booking.SubPortfolioId.HasValue)
                {
                    var subPortfolio = await _subPortfolioRepo.GetByIdAsync(booking.SubPortfolioId.Value);
                    if (subPortfolio != null)
                    {
                        subPortfolio.NeedsEirRecompute = true;
                        await _subPortfolioRepo.UpdateAsync(subPortfolio);
                    }
                }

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
                        trade.SettlementStatus = SettlementStatus.Failed;
                        trade.SettlementErrorMessage = $"Bucket rollback: {ex.Message}";
                        trade.SettlementAttemptedAt = DateTime.UtcNow;
                        trade.IsSettlementSuccessful = false;
                        await _securityTrxRepo.UpdateAsync(trade);
                    }
                    catch (Exception markEx)
                    {
                        _logger.LogError(markEx, "Failed to mark trade {TxnId} as failed after rollback",
                            trade.TransactionId);
                    }
                }
            }

            return result;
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
                    // Short position: clear premium/discount/EIR
                    booking.Premium = 0;
                    booking.Discount = 0;
                    booking.BookValue = 0;
                    booking.WeightedAverage = 0;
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

        // ════════════════════════════════════════════════════════════════
        // STEP 7 — EIR RECOMPUTATION
        // ════════════════════════════════════════════════════════════════

        private void ComputePortfolioEir(SecurityBooking booking, Product? product, DateOnly businessDate)
        {
            if (product == null || !product.CouponRate.HasValue || !product.CouponFrequency.HasValue)
            {
                _logger.LogWarning("Cannot compute EIR for booking {BookingId}: product data missing", booking.Id);
                return;
            }

            if (product.MaturityDate <= businessDate)
            {
                _logger.LogWarning("Cannot compute EIR for booking {BookingId}: instrument matured", booking.Id);
                return;
            }

            try
            {
                booking.PortfolioEIR = BondsCalculator.ComputePortfolioEir(
                    booking.BookValue,
                    booking.FaceValue,
                    product.CouponRate.Value,
                    businessDate,
                    product.MaturityDate,
                    (int)product.CouponFrequency.Value,
                    (int)product.CountBasis);

                _logger.LogInformation("Portfolio EIR recomputed for booking {BookingId}: {EIR}",
                    booking.Id, booking.PortfolioEIR);
            }
            catch (InvalidOperationException ex)
            {
                _logger.LogError(ex, "Portfolio EIR validation failed for booking {BookingId}. EIR not updated.", booking.Id);
            }
        }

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

            // Compute Sub-Portfolio EIR (weighted average by BookValue)
            if (subPortfolio.NeedsEirRecompute && subPortfolio.TotalBookValue > 0)
            {
                ComputeSubPortfolioEir(subPortfolio, bookingList);
            }

            subPortfolio.NeedsEirRecompute = false;
            subPortfolio.LastAggregatedAt = DateTime.UtcNow;
            await _subPortfolioRepo.UpdateAsync(subPortfolio);

            _logger.LogInformation(
                "SubPortfolio {Id} aggregated: FV={FaceValue}, BV={BookValue}, EIR={EIR}",
                subPortfolioId, subPortfolio.TotalFaceValue, subPortfolio.TotalBookValue, subPortfolio.SubPortfolioEIR);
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

            // Publish to EOC audit system if model provided
            if (model != null)
            {
                try
                {
                    await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                    {
                        RequestModel = model,
                        ActivityStatus = batch.IsSuccess ? "Completed" : "CompletedWithErrors",
                        LogMessage = $"Trade Settlement completed. Settled:{batch.TotalTradesSettled}, Failed:{batch.TotalTradesFailed}, Skipped:{batch.TotalTradesSkipped}",
                        LogLevel = LogLevel.Information.ToString(),
                        AuditLogToken = "Null",
                        ImpactedDatabaseTables = new List<string> { "SecurityBookings", "SecurityTransactions" },
                        HasActivityRunEnded = true,
                        TotalSuccessful = batch.TotalTradesSettled,
                        TotalFailed = batch.TotalTradesFailed,
                        IsSuccess = batch.IsSuccess,
                        LogObjects = new List<LogObject>()
                    });
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to publish EOC activity log for batch {BatchId}", batch.BatchId);
                }
            }
        }

        // ════════════════════════════════════════════════════════════════
        // INFRASTRUCTURE — Journal Confirmation
        // ════════════════════════════════════════════════════════════════

        private async Task<bool> IsJournalPostedSuccessfullyAsync(string transactionId, DateOnly valueDate)
        {
            const string sql = @"
                SELECT 1
                FROM public.""FutureTransactions""
                WHERE ""TRANSACTION_ID"" = @TransactionId
                  AND ""VALUE_DATE"" = @ValueDate
                  AND ""IS_POSTED"" = TRUE
                  AND ""TRANSACTION_STATUS"" = 'Successful'
                LIMIT 1;
            ";

            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();

            return await connection.ExecuteScalarAsync<bool>(
                sql,
                new
                {
                    TransactionId = transactionId,
                    ValueDate = valueDate
                });
        }
    }

    public class FutureTransactions
    {
        public string Account_No { get; set; }
        public string Transaction_Id { get; set; }
        public DateTime ValueDate { get; set; }
        public bool IsPosted { get; set; }
        public string Transaction_status { get; set; }
    }
}

/*
namespace Settlement_Processor.Service
{
    public class SettlementProcessor : ISettlementProcessor
    {
        private readonly ILogger<SettlementProcessor> _logger;
        private readonly IGenericRepository<SecurityBooking> _securityBookingRepo;
        private readonly IGenericRepository<FutureTransactions> _futureTransactionRepo;
        private readonly IGenericRepository<SecurityTransaction> _securityTrxRepo;
        private readonly IEocLogService _eocLogService;
        private readonly string _connectionString;

        public SettlementProcessor(IConfiguration configuration, ILogger<SettlementProcessor> logger, IGenericRepository<SecurityBooking> securityBookingRepo, IGenericRepository<FutureTransactions> futureTransactionRepo, IGenericRepository<SecurityTransaction> securityTrxRepo, IEocLogService eocLogService)
        {
            _connectionString = configuration.GetConnectionString("JournalPostingConnectionString")
                           ?? throw new Exception("Database connection string not found in environment variables.");
            _logger = logger;
            _securityBookingRepo = securityBookingRepo;
            _futureTransactionRepo = futureTransactionRepo;
            _securityTrxRepo = securityTrxRepo; 
            _eocLogService = eocLogService;
        }
       
        public async Task ProcessAsync(EocRequestModel? model = null)
        {
            var today = DateOnly.FromDateTime(DateTime.Now);

            var dueTxns = await _securityTrxRepo.GetAsync(x =>
                x.ValueDate == today &&
                x.IsFutureTransaction &&
                x.SettlementStatus == SettlementStatus.UnSettled);

            foreach (var txn in dueTxns)
            {
                try
                {
                    _logger.LogInformation("Processing settlement for Transaction {TxnId}", txn.TransactionId);

                    var journalConfirmed = await IsJournalPostedSuccessfullyAsync(txn.TransactionId, txn.ValueDate);

                    if (!journalConfirmed)
                    {
                        _logger.LogInformation("Journal not posted for Transaction {TxnId}", txn.TransactionId);
                        
                        continue;
                    }

                    var booking = await _securityBookingRepo.GetByIdAsync(txn.SecurityBookingId);

                    if (booking == null)
                    {
                        _logger.LogWarning("SecurityBooking not found for Transaction {TxnId}", txn.TransactionId);
                        continue;
                    }

                    if (booking.SettlementStatus == SettlementStatus.Settled)
                    {
                        _logger.LogInformation("Already settled for Transaction {TxnId}", txn.TransactionId);
                        continue;
                    }

                    // ✅ APPLY POSITION EFFECTS (THIS WAS MISSING)
                    booking.FaceValue += txn.FaceValue;
                    booking.Position += txn.FaceValue;
                    booking.Consideration += txn.Consideration;

                    booking.SettlementStatus = SettlementStatus.Settled;
                    booking.SettleDate = today;
                    booking.SettlementRemark = "success";
                    booking.IsSettlementFinalized = true;

                    txn.SettlementStatus = SettlementStatus.Settled;
                    txn.IsFutureTransaction = false;
                    txn.SettleDate = today;
                    txn.SettlementAttemptedAt = DateTime.UtcNow;
                    txn.IsSettlementSuccessful = true;


                    await _securityBookingRepo.UpdateAsync(booking);
                    await _securityTrxRepo.UpdateAsync(txn);

                    //await _eocLogService.LogAsync($"Settlement completed for Transaction {txn.TransactionId}");

                    _logger.LogInformation("Settlement completed for Transaction {TxnId}", txn.TransactionId);
                }
                catch (Exception ex)
                {
                    txn.SettlementAttemptedAt = DateTime.UtcNow;
                    txn.IsSettlementSuccessful = false;
                    txn.SettlementErrorMessage = ex.Message;

                    await _securityTrxRepo.UpdateAsync(txn);

                    _logger.LogError(ex, "Settlement failed for TransactionId: {TxnId}", txn.TransactionId);
                    _logger.LogError(ex,"Failed settling Transaction {TxnId}", txn.TransactionId);
                }
            }
        }

        private async Task<bool> IsJournalPostedSuccessfullyAsync(string transactionId, DateOnly valueDate)
        {
            const string sql = @"
                                    SELECT 1
                                    FROM public.""FutureTransactions""
                                    WHERE ""TRANSACTION_ID"" = @TransactionId
                                      AND ""VALUE_DATE"" = @ValueDate
                                      AND ""IS_POSTED"" = TRUE
                                      AND ""TRANSACTION_STATUS"" = 'Successful'
                                    LIMIT 1;
                                ";

            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();

            return await connection.ExecuteScalarAsync<bool>(
                sql,
                new
                {
                    TransactionId = transactionId,
                    ValueDate = valueDate
                });
        }
    }

    public class FutureTransactions
    {
        public string Account_No { get; set; }
        public string Transaction_Id { get; set; }
        public DateTime ValueDate { get; set; }
        public bool IsPosted { get; set; }
        public string Transaction_status { get; set; }
    }
}
*/