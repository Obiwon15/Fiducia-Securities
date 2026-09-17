namespace RetailCore_Securities_Management.Service.Features.BookingFeature.Models
{
    // ══════════════════════════════════════════════════════════════════════════
    // ENDPOINT 1 — GET v1/booking/portfolio/{category}
    // Portfolio detail page (Balances + Profitability + Charts + Sub-Portfolios)
    // ══════════════════════════════════════════════════════════════════════════

    public class PortfolioDetailResponse
    {
        public DateTime AsOfDate { get; set; }
        /// <summary>"FVPL" | "FVOCI" | "HTM"</summary>
        public string Category { get; set; }
        /// <summary>"Unrealized P&amp;L" for FVPL/HTM, "Unrealized OCI" for FVOCI</summary>
        public string UnrealizedLabel { get; set; }
        public PortfolioBalances Balances { get; set; } = new();
        public PortfolioProfitability Profitability { get; set; } = new();
        public PortfolioCharts Charts { get; set; } = new();
        public List<SubPortfolioRow> SubPortfolios { get; set; } = new();
        public int TotalSubPortfolioCount { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
    }

    public class PortfolioBalances
    {
        public decimal TotalFaceValue { get; set; }
        public decimal TotalBookValue { get; set; }
        public decimal TotalMarketValue { get; set; }
        public decimal SettledBookValue { get; set; }
        public decimal UnsettledBookValue { get; set; }
        public decimal SettledMarketValue { get; set; }
        public decimal UnsettledMarketValue { get; set; }
    }

    public class PortfolioProfitability
    {
        public decimal UnrealizedPLOrOCI { get; set; }
        public decimal RealizedPL { get; set; }
        public decimal AccruedInterest { get; set; }
        public decimal PremiumDiscountRemaining { get; set; }
        public decimal WeightedAverageEIR { get; set; }
        public decimal WeightedAverageYield { get; set; }
        /// <summary>Weighted-average cost (clean price per 100 face): Σ(BookValue) / Σ(FaceValue) × 100, over long holdings.</summary>
        public decimal WeightedAverageCost { get; set; }
    }

    public class PortfolioCharts
    {
        /// <summary>Market value distributed across 7 maturity buckets for the bucket chart.</summary>
        public List<MaturityBucketData> MaturityBuckets { get; set; } = new();
        /// <summary>Daily MTM P&amp;L totals for the line chart (date-filterable).</summary>
        public List<PLMovementPoint> PLMovementOverTime { get; set; } = new();
        /// <summary>Issuer concentration bar chart data.</summary>
        public List<IssuerConcentration> ConcentrationByIssuer { get; set; } = new();
        public HoldingsAllocationData HoldingsAllocation { get; set; } = new();
    }

    public class MaturityBucketData
    {
        /// <summary>"0-7d" | "8-30d" | "31-90d" | "91-180d" | "181-365d" | "1-3y" | "3y+"</summary>
        public string Bucket { get; set; }
        public decimal MarketValue { get; set; }
    }

    public class PLMovementPoint
    {
        public string Date { get; set; }   // "dd/MM" e.g. "04/03"
        public decimal PL { get; set; }
    }

    public class IssuerConcentration
    {
        public string Issuer { get; set; }
        public decimal Value { get; set; }
        public decimal Percentage { get; set; }
    }

    public class SubPortfolioRow
    {
        public Guid? SubPortfolioId { get; set; }
        public string SubPortfolioName { get; set; }
        public string Currency { get; set; }
        public SutValue FaceValue { get; set; }
        public SutValue BookValue { get; set; }
        public SutValue MarketValue { get; set; }
        public decimal? UnrealizedPLOrOCI { get; set; }
        public decimal? RealizedPL { get; set; }
        public decimal AccruedInterest { get; set; }
        public decimal? PremiumDiscount { get; set; }
        public decimal AverageEIRWeighted { get; set; }
        /// <summary>Weighted-average cost (clean price per 100 face) across this sub-portfolio's holdings.</summary>
        public decimal WeightedAverageCost { get; set; }
        public int InstrumentsCount { get; set; }
        public int UnsettledTrades { get; set; }
        public DateTime? LastTradeDate { get; set; }
    }

    // ══════════════════════════════════════════════════════════════════════════
    // ENDPOINT 2 — GET v1/booking/sub-portfolio/{subPortfolioId}
    // Sub-Portfolio detail page (KPI header + Instruments table)
    // ══════════════════════════════════════════════════════════════════════════

    public class SubPortfolioDetailResponse
    {
        public Guid SubPortfolioId { get; set; }
        public string SubPortfolioName { get; set; }
        public DateTime AsOfDate { get; set; }
        public string Portfolio { get; set; }
        public string BaseCurrency { get; set; }
        public decimal TotalFaceValue { get; set; }
        public decimal TotalBookValue { get; set; }
        public decimal TotalMarketValue { get; set; }
        public decimal SettledFaceValue { get; set; }
        public decimal UnsettledFaceValue { get; set; }
        public decimal SettledBookValue { get; set; }
        public decimal UnsettledBookValue { get; set; }
        public decimal UnrealizedPLOrOCI { get; set; }
        public decimal RealizedPL { get; set; }
        public decimal AccruedInterest { get; set; }
        public decimal PremiumDiscountRemaining { get; set; }
        public decimal WeightedAverageEIR { get; set; }
        /// <summary>Weighted-average cost (clean price per 100 face): Σ(BookValue) / Σ(FaceValue) × 100, over long holdings.</summary>
        public decimal WeightedAverageCost { get; set; }
        public int InstrumentsCount { get; set; }
        public int UnsettledTrades { get; set; }
        public List<InstrumentRow> Instruments { get; set; } = new();
        public int TotalInstrumentCount { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
    }

    public class InstrumentRow
    {
        public Guid BookingId { get; set; }
        public string InstrumentCode { get; set; }
        public string InstrumentName { get; set; }
        /// <summary>"Interest Bearing" | "Discount"</summary>
        public string InstrumentType { get; set; }
        public string Issuer { get; set; }
        public string Currency { get; set; }
        public DateOnly MaturityDate { get; set; }
        public string TenorRemaining { get; set; }   // e.g. "180 Days" or "2 Years 45 Days"
        public decimal? CouponRate { get; set; }
        public SutValue FaceValue { get; set; }
        public SutValue BookValue { get; set; }
        public SutValue MarketValue { get; set; }
        public decimal CleanPrice { get; set; }
        public decimal DirtyPrice { get; set; }
        public decimal? UnrealizedPLOrOCI { get; set; }
        public decimal? RealizedPL { get; set; }
        public decimal AccruedInterest { get; set; }
        public decimal? PremiumDiscount { get; set; }
        public decimal AverageEIRWeighted { get; set; }
        /// <summary>Weighted-average cost (clean price per 100 face) for this instrument position.</summary>
        public decimal WeightedAverageCost { get; set; }
        public DateTime? LastPriceDate { get; set; }
        /// <summary>"Okay" | "Missing" (Stale TBD)</summary>
        public string PriceSourceStatus { get; set; }
    }

    // ══════════════════════════════════════════════════════════════════════════
    // ENDPOINT 3 — GET v1/booking/instrument/{bookingId}
    // Instrument detail header (metadata + Position + Valuation + Trade Activity)
    // ══════════════════════════════════════════════════════════════════════════

    public class InstrumentDetailResponse
    {
        public DateTime AsOfDate { get; set; }
        public string InstrumentName { get; set; }
        public string InstrumentCode { get; set; }
        public string Portfolio { get; set; }
        public string SubPortfolio { get; set; }
        /// <summary>Expandable "Hide Details" panel populated from the Product entity.</summary>
        public InstrumentMetadata Metadata { get; set; } = new();
        // Position section
        public decimal TotalFaceValue { get; set; }
        public decimal TotalBookValue { get; set; }
        public decimal SettledFaceValue { get; set; }
        public decimal UnsettledFaceValue { get; set; }
        public decimal SettledBookValue { get; set; }
        public decimal UnsettledBookValue { get; set; }
        // Valuation section
        public decimal MarketValue { get; set; }
        public decimal? CleanPrice { get; set; }
        public decimal? DirtyPrice { get; set; }
        public decimal AccruedInterest { get; set; }
        public decimal UnrealizedPLOrOCI { get; set; }
        public decimal PremiumDiscountRemaining { get; set; }
        public decimal WeightedAverageEIR { get; set; }
        /// <summary>Weighted-average cost (clean price per 100 face) for this instrument position.</summary>
        public decimal WeightedAverageCost { get; set; }
        // Trade Activity section
        public int TradesPeriodCount { get; set; }
        public DateOnly? NextSettlementDue { get; set; }
        public DateOnly? NextCouponDate { get; set; }
        /// <summary>e.g. "1826 Days" or "5 Years"</summary>
        public string MaturityCountdown { get; set; }
    }

    public class InstrumentMetadata
    {
        public string InstrumentCode { get; set; }
        public string Issuer { get; set; }
        public string Type { get; set; }
        public string Currency { get; set; }
        public DateOnly? IssueDate { get; set; }
        public DateOnly MaturityDate { get; set; }
        public string CouponFrequency { get; set; }   // "Quarterly", "SemiAnnually", etc.
        public string DayCountBasis { get; set; }     // "Actual/Actual", "30/360", etc.
    }

    // ══════════════════════════════════════════════════════════════════════════
    // ENDPOINT 4 — GET v1/booking/instrument/{bookingId}/position
    // Position tab — purchase history
    // ══════════════════════════════════════════════════════════════════════════

    public class PositionTabResponse
    {
        public List<PurchaseHistoryRow> Purchases { get; set; } = new();
        public int TotalCount { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
    }

    public class PurchaseHistoryRow
    {
        public string Purchase { get; set; }          // "Purchase History N"
        public decimal PurchaseBookValue { get; set; }
        public DateTime PurchaseDate { get; set; }
        public decimal WeightedEIRComputation { get; set; }
    }

    // ══════════════════════════════════════════════════════════════════════════
    // ENDPOINT 5 — GET v1/booking/instrument/{bookingId}/trades
    // Trades tab — all transactions on this instrument position
    // ══════════════════════════════════════════════════════════════════════════

    public class TradesTabResponse
    {
        public List<TradeRow> Trades { get; set; } = new();
        public int TotalCount { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
    }

    public class TradeRow
    {
        public Guid TransactionId { get; set; }
        public string TradeReference { get; set; }
        public string TradeType { get; set; }          // "Buy" | "Sell" | etc.
        public decimal FaceValue { get; set; }
        public DateOnly ValueDate { get; set; }
        public decimal CleanPrice { get; set; }
        public decimal DirtyPrice { get; set; }
        public decimal Yield { get; set; }
        /// <summary>Weighted-average cost (clean price per 100 face) of the position this trade belongs to.</summary>
        public decimal WeightedAverageCost { get; set; }
        public decimal FeesChargesTaxes { get; set; }
        /// <summary>Positive for buys, negative for sells.</summary>
        public decimal BookImpact { get; set; }
        public decimal? RealizedPL { get; set; }       // null for buys
        /// <summary>"Approved" | "Pending"</summary>
        public string ApprovalStatus { get; set; }
        /// <summary>"Posted" | "Not Posted"</summary>
        public string PostingStatus { get; set; }
        /// <summary>"Settled" | "Unsettled" | "Processing" | "Failed"</summary>
        public string SettlementStatus { get; set; }
        public DateTime TradeDate { get; set; }
    }

    // ══════════════════════════════════════════════════════════════════════════
    // ENDPOINT 6 — GET v1/booking/instrument/{bookingId}/valuation-history
    // Valuation History tab — daily MTM records
    // ══════════════════════════════════════════════════════════════════════════

    public class ValuationHistoryTabResponse
    {
        public List<ValuationHistoryRow> Records { get; set; } = new();
        public int TotalCount { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
    }

    public class ValuationHistoryRow
    {
        public DateOnly Date { get; set; }
        public decimal? DailyPrice { get; set; }      // null → Missing
        public decimal MarketValue { get; set; }
        /// <summary>"Okay" | "Missing"</summary>
        public string PriceExceptionsLog { get; set; }
        public decimal UnrealizedPLOrOCI { get; set; }
    }

    // ══════════════════════════════════════════════════════════════════════════
    // ENDPOINT 7 — GET v1/booking/instrument/{bookingId}/cashflows
    // Cashflows tab — future coupon + principal repayment schedule
    // ══════════════════════════════════════════════════════════════════════════

    public class CashflowsTabResponse
    {
        public List<CashflowRow> Cashflows { get; set; } = new();
        public int TotalCount { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
    }

    public class CashflowRow
    {
        public DateOnly Date { get; set; }
        /// <summary>"Coupon Payment" | "Principal Repayment"</summary>
        public string Type { get; set; }
        public decimal CashflowAmount { get; set; }
    }

    // ══════════════════════════════════════════════════════════════════════════
    // ENDPOINT 8 — GET v1/booking/instrument/{bookingId}/gl-entries
    // GL Entries tab — journal entries parsed from JournalPayload
    // ══════════════════════════════════════════════════════════════════════════

    public class GLEntriesTabResponse
    {
        public List<GLEntryRow> Entries { get; set; } = new();
        public int TotalCount { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
    }

    public class GLEntryRow
    {
        /// <summary>"Purchase" | "Sale" | "Accrual" | "Valuation" | "Amortisation" | "Settlement"</summary>
        public string Event { get; set; }
        public DateTime TransactionDate { get; set; }
        public DateOnly ValueDate { get; set; }
        public string TransactionId { get; set; }
        public GLAccount DebitEntry { get; set; }
        public decimal DebitAmount { get; set; }
        public GLAccount CreditEntry { get; set; }
        public decimal CreditAmount { get; set; }
    }

    public class GLAccount
    {
        public string Name { get; set; }
        public string AccountNumber { get; set; }
    }

    // ══════════════════════════════════════════════════════════════════════════
    // ENDPOINT 9 — GET v1/booking/instrument/{bookingId}/audit
    // Audit tab — posting audit trail
    // ══════════════════════════════════════════════════════════════════════════

    public class AuditTabResponse
    {
        public List<AuditRow> Records { get; set; } = new();
        public int TotalCount { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
    }

    public class AuditRow
    {
        public string TransactionId { get; set; }          // internal reference
        public DateTime PostingDate { get; set; }
        public DateOnly ValueDate { get; set; }
        public string Narration { get; set; }
        public string RetrievalReferenceNumber { get; set; }  // bank's transaction ID
        public decimal DebitAmount { get; set; }
        public decimal CreditAmount { get; set; }
    }

    // ══════════════════════════════════════════════════════════════════════════
    // ENDPOINT 10 — GET v1/booking/trade/{transactionId}
    // Trade Details page (summary + GL Posting + Settlement Posting + Activity Log)
    // ══════════════════════════════════════════════════════════════════════════

    public class TradeDetailsResponse
    {
        public string TradeReference { get; set; }
        public string TradeType { get; set; }
        public string Instrument { get; set; }
        public string Portfolio { get; set; }
        public string SubPortfolio { get; set; }
        public DateTime TradeDate { get; set; }
        public DateTime ValueDate { get; set; }
        public DateOnly? SettlementDate { get; set; }
        public string Counterparty { get; set; }
        public decimal FaceValue { get; set; }
        public decimal DirtyPrice { get; set; }
        public decimal CleanPrice { get; set; }
        /// <summary>Weighted-average cost (clean price per 100 face) of the position this trade belongs to.</summary>
        public decimal WeightedAverageCost { get; set; }
        /// <summary>Weighted-average clean price used to derive the position's carrying cost (a.k.a. carrying price).</summary>
        public decimal CarryingPrice { get; set; }
        /// <summary>Number of days of accrued (purchased) interest at this trade's value date: last coupon → value date.</summary>
        public int DaysAccrued { get; set; }
        /// <summary>Accrued (purchased) interest amount in currency = FaceValue × (AccruedInterest per 100) / 100.</summary>
        public decimal AccruedInterest { get; set; }
        public decimal Consideration { get; set; }
        public decimal ChargesTaxes { get; set; }
        public decimal NetAmount { get; set; }
        /// <summary>Status stages already reached: ["Created", "Approved", "Posted", "Settled"]</summary>
        public List<string> StatusPipeline { get; set; } = new();
        public List<GLPostingRow> GLPosting { get; set; } = new();
        public List<GLPostingRow> SettlementPosting { get; set; } = new();
        public List<ActivityLogEntry> ActivityLog { get; set; } = new();
    }

    public class GLPostingRow
    {
        public DateTime PostingDate { get; set; }
        public string PostingReference { get; set; }
        public string DebitEntry { get; set; }
        public string DebitAccountNumber { get; set; }
        public decimal DebitAmount { get; set; }
        public string CreditEntry { get; set; }
        public string CreditAccountNumber { get; set; }
        public decimal CreditAmount { get; set; }
        public string PostingDescription { get; set; }
    }

    public class ActivityLogEntry
    {
        public string Description { get; set; }
        public DateTime Timestamp { get; set; }
    }

    // ══════════════════════════════════════════════════════════════════════════
    // ENDPOINT 11 — GET v1/CustomerPortfolio/subaccount/{subAccountId}/instruments
    // Customer sub-account holdings page (KPI header + Instruments table)
    // ══════════════════════════════════════════════════════════════════════════

    public class SubAccountInstrumentsResponse
    {
        public Guid SubAccountId { get; set; }
        public string SubAccountName { get; set; }
        public string DefaultAccountNumber { get; set; }
        public DateTime AsOfDate { get; set; }
        public string BaseCurrency { get; set; }
        public decimal TotalFaceValue { get; set; }
        public decimal TotalBookValue { get; set; }
        public decimal TotalMarketValue { get; set; }
        public decimal SettledFaceValue { get; set; }
        public decimal UnsettledFaceValue { get; set; }
        public decimal SettledBookValue { get; set; }
        public decimal UnsettledBookValue { get; set; }
        public decimal UnrealizedPLOrOCI { get; set; }
        public decimal RealizedPL { get; set; }
        public decimal AccruedInterest { get; set; }
        public decimal PremiumDiscountRemaining { get; set; }
        public decimal WeightedAverageEIR { get; set; }
        /// <summary>Weighted-average cost (clean price per 100 face): Σ(BookValue) / Σ(FaceValue) × 100, over long holdings.</summary>
        public decimal WeightedAverageCost { get; set; }
        public int InstrumentsCount { get; set; }
        public int UnsettledTrades { get; set; }
        public List<InstrumentRow> Instruments { get; set; } = new();
        public int TotalInstrumentCount { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
    }

    /// <summary>Flat CSV row for the sub-account "Download instrument Table" export — SutValue columns flattened.</summary>
    public class InstrumentCsvRow
    {
        public string InstrumentCode { get; set; }
        public string InstrumentName { get; set; }
        public string InstrumentType { get; set; }
        public string Issuer { get; set; }
        public decimal? CouponRate { get; set; }
        public string Currency { get; set; }
        public string TenorRemaining { get; set; }
        public DateOnly MaturityDate { get; set; }
        public decimal FaceValueSettled { get; set; }
        public decimal FaceValueUnsettled { get; set; }
        public decimal FaceValueTotal { get; set; }
        public decimal AccruedInterest { get; set; }

        public static InstrumentCsvRow From(InstrumentRow r) => new()
        {
            InstrumentCode = r.InstrumentCode,
            InstrumentName = r.InstrumentName,
            InstrumentType = r.InstrumentType,
            Issuer = r.Issuer,
            CouponRate = r.CouponRate,
            Currency = r.Currency,
            TenorRemaining = r.TenorRemaining,
            MaturityDate = r.MaturityDate,
            FaceValueSettled = r.FaceValue?.Settled ?? 0m,
            FaceValueUnsettled = r.FaceValue?.Unsettled ?? 0m,
            FaceValueTotal = r.FaceValue?.Total ?? 0m,
            AccruedInterest = r.AccruedInterest
        };
    }
}
