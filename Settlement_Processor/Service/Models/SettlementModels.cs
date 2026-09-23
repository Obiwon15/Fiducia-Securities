using RetailCore_Securities_Management.Domain.Models;

namespace Settlement_Processor.Service.Models
{
    /// <summary>
    /// Atomic settlement unit: (Portfolio, SubPortfolio, Instrument).
    /// All trades within a bucket are processed in a single DB transaction.
    /// </summary>
    public class SettlementBucketKey
    {
        public Guid PortfolioId { get; set; }  // SubPortfolio.Id (portfolio-level grouping)
        public Guid SubPortfolioId { get; set; }
        public Guid InstrumentId { get; set; }  // Product.Id
        public string Label => $"{PortfolioId}/{SubPortfolioId}/{InstrumentId}";

        public override int GetHashCode() => HashCode.Combine(PortfolioId, SubPortfolioId, InstrumentId);
        public override bool Equals(object? obj) =>
            obj is SettlementBucketKey other
            && PortfolioId == other.PortfolioId
            && SubPortfolioId == other.SubPortfolioId
            && InstrumentId == other.InstrumentId;
    }

    /// <summary>
    /// Result of processing a single settlement bucket.
    /// </summary>
    public class BucketResult
    {
        public SettlementBucketKey Key { get; set; } = new();
        public int TradesProcessed { get; set; }
        public int TradesFailed { get; set; }
        public bool Success { get; set; }
        public bool EirRecomputeRequired { get; set; }
        public string? ErrorMessage { get; set; }
        /// <summary>
        /// Per-trade failure detail, captured so the activity log and the trade row both
        /// carry WHY a settlement failed (previously the reason lived only in the app logs).
        /// </summary>
        public List<SettlementFailure> FailedTradeDetails { get; set; } = new();
    }

    /// <summary>One failed trade with the reason and the step it failed at.</summary>
    public class SettlementFailure
    {
        public string? TransactionId { get; set; }
        public string? SecurityCode { get; set; }
        public string? Step { get; set; }
        public string? Error { get; set; }
        /// <summary>Serialized journal request/response, when the failure happened at the GL journal
        /// posting step (JournalPostingService attaches these to the thrown exception's Data since it
        /// never returns a response on failure). Null for failures at any other step.</summary>
        public string? JournalRequest { get; set; }
        public string? JournalResponse { get; set; }
    }

    /// <summary>
    /// Overall batch result for the settlement run.
    /// </summary>
    public class SettlementBatchResult
    {
        public Guid BatchId { get; set; }
        public DateOnly BusinessDate { get; set; }
        public DateTime StartedAt { get; set; }
        public DateTime CompletedAt { get; set; }
        public int TotalTradesFetched { get; set; }
        public int TotalTradesSettled { get; set; }
        public int TotalTradesFailed { get; set; }
        public int TotalTradesSkipped { get; set; }
        public int TotalBucketsProcessed { get; set; }
        public int TotalBucketsFailed { get; set; }
        // Phase 3 (EIR recompute) outcome — folded into the SettlementAndEir stage completion so
        // an EIR recompute failure is not silently reported as a clean settlement run.
        public int EirRecomputed { get; set; }
        public int EirFailed { get; set; }
        public int EirSkipped { get; set; }
        // Per-holding EIR failure detail bubbled up from Phase 3 so the settlement activity log shows
        // the actual reasons (not just a pointer to the EIR log).
        public List<LogObject> EirFailureLogObjects { get; set; } = new();
        public List<string> EirFailureDetails { get; set; } = new();
        public List<BucketResult> BucketResults { get; set; } = new();
        public bool IsSuccess => TotalBucketsFailed == 0 && TotalTradesFailed == 0 && EirFailed == 0;
    }

    /// <summary>
    /// Validation result for a single trade before settlement.
    /// </summary>
    public class TradeValidationResult
    {
        public bool IsValid { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
    }

    /// <summary>
    /// Error codes for settlement validation failures.
    /// </summary>
    public static class SettlementErrorCodes
    {
        public const string TRADE_NOT_APPROVED = "TRADE_NOT_APPROVED";
        public const string TRADE_ALREADY_SETTLED = "TRADE_ALREADY_SETTLED";
        public const string TRADE_CANCELLED = "TRADE_CANCELLED";
        public const string INSTRUMENT_INACTIVE = "INSTRUMENT_INACTIVE";
        public const string INSTRUMENT_MATURED = "INSTRUMENT_MATURED";
        public const string MATURITY_PROCESSING_LOCK = "MATURITY_PROCESSING_LOCK";
        public const string JOURNAL_NOT_POSTED = "JOURNAL_NOT_POSTED";
        public const string INVALID_HIERARCHY_MAPPING = "INVALID_HIERARCHY_MAPPING";
        public const string SUB_PORTFOLIO_INACTIVE = "SUB_PORTFOLIO_INACTIVE";
        public const string INSUFFICIENT_POSITION = "INSUFFICIENT_POSITION";
        public const string GL_MAPPING_MISSING = "GL_MAPPING_MISSING";
        public const string BOOKING_NOT_FOUND = "BOOKING_NOT_FOUND";
        public const string SHORT_NOT_ALLOWED = "SHORT_NOT_ALLOWED";
        public const string DUPLICATE_BATCH = "DUPLICATE_BATCH";
    }
}
