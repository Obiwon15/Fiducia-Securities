using RetailCore_Securities_Management.Domain.Common;

namespace RetailCore_Securities_Management.Domain.Entities.Booking
{
    /// <summary>
    /// Snapshot & Freeze Engine — position-level snapshot (PRD §9).
    /// One row per SecurityBooking per business date. Pure record: this engine does not
    /// calculate or recycle anything — every value here is read from the holding itself or
    /// from the audit table the owning EOD engine already wrote for this date.
    /// </summary>
    public class PositionSnapshot : BaseEntity
    {
        public Guid RunId { get; set; }
        public string BatchId { get; set; }
        public DateOnly BusinessDate { get; set; }
        public int SnapshotVersion { get; set; }

        // ── 9.1 Position Identity ────────────────────────────────────────────
        public Guid SecurityBookingId { get; set; }
        public Guid ProductId { get; set; }
        public string ISIN { get; set; }
        public string InstrumentName { get; set; }
        public ProductType InstrumentType { get; set; }
        public string Issuer { get; set; }
        public Portfolio_Type_Category Portfolio { get; set; }
        public Guid? SubPortfolioId { get; set; }
        public string Currency { get; set; }
        public string BranchOrBookingEntity { get; set; }
        public string CustomerId { get; set; }
        public string DealerOrTradeReference { get; set; }

        // ── 9.2 Position Quantity and Value ──────────────────────────────────
        public decimal OpeningFaceValue { get; set; }
        public decimal PurchasesDuringDay { get; set; }
        public decimal SalesDuringDay { get; set; }
        public decimal MaturedAmountDuringDay { get; set; }
        public decimal ClosingFaceValue { get; set; }
        public decimal OpeningBookValue { get; set; }
        public decimal ClosingBookValue { get; set; }
        public decimal MarketValue { get; set; }
        public decimal CarryingAmount { get; set; }
        public decimal CleanPrice { get; set; }
        public decimal DirtyPrice { get; set; }
        public decimal MarketPriceUsed { get; set; }

        // ── 9.3 Interest and Coupon Balances ─────────────────────────────────
        public decimal OpeningAccruedCoupon { get; set; }
        public decimal DailyCouponAccrued { get; set; }
        public decimal CouponReceivedDuringDay { get; set; }
        public decimal ClosingAccruedCoupon { get; set; }
        public decimal CouponReceivable { get; set; }
        public DateOnly? LastCouponDate { get; set; }
        public DateOnly? NextCouponDate { get; set; }
        public decimal CouponRate { get; set; }
        public SecurityPurchaseIntervals? CouponFrequency { get; set; }
        public CountBasis DayCountBasis { get; set; }

        // ── 9.4 EIR and Amortization Balances ────────────────────────────────
        public decimal OpeningEIR { get; set; }
        public decimal ClosingEIR { get; set; }
        public decimal WeightedAverageEIRApplied { get; set; }
        public decimal EIRInterestForDay { get; set; }
        public decimal PremiumOpeningBalance { get; set; }
        public decimal PremiumAmortizedForDay { get; set; }
        public decimal PremiumClosingBalance { get; set; }
        public decimal AmortizedCost { get; set; }
        public decimal EffectiveInterestIncome { get; set; }

        // ── 9.5 Valuation Balances (FVPL / FVOCI) ────────────────────────────
        public decimal OpeningMarketValue { get; set; }
        public decimal ClosingMarketValue { get; set; }
        public DateOnly? MarketPriceDate { get; set; }
        public decimal FairValueGainLossForDay { get; set; }
        public decimal CumulativeUnrealizedGainLoss { get; set; }
        public Guid? ValuationBatchId { get; set; }

        // ── 9.6 OCI Balances (FVOCI) — recorded only, not calculated here ────
        public decimal OpeningOciReserve { get; set; }
        public decimal OciMovementForDay { get; set; }
        public decimal OciRecycledDuringDay { get; set; }
        public decimal ClosingOciReserve { get; set; }
        public string OciBatchId { get; set; }

        // ── 9.7 Impairment Balances (HTM / FVOCI) ────────────────────────────
        // No Impairment Engine exists in this codebase yet — these fields are always
        // default/zero and IsImpairmentApplicable is always false until it's built.
        public bool IsImpairmentApplicable { get; set; }
        public decimal OpeningEclBalance { get; set; }
        public decimal EclChargeForDay { get; set; }
        public decimal EclReversalForDay { get; set; }
        public decimal ClosingEclBalance { get; set; }
        public string Ifrs9Stage { get; set; }
        public decimal? ProbabilityOfDefault { get; set; }
        public decimal? LossGivenDefault { get; set; }
        public decimal? ExposureAtDefault { get; set; }
        public string ImpairmentBatchId { get; set; }

        // ── 9.8 Maturity Status ───────────────────────────────────────────────
        public DateOnly MaturityDate { get; set; }
        public bool MaturedToday { get; set; }
        public decimal PrincipalRedeemedToday { get; set; }
        public decimal CouponReceivedAtMaturity { get; set; }
        public MaturityProcessingStatus MaturityStatus { get; set; }
        public Guid? MaturityBatchId { get; set; }

        // ── 9.9 Final Position Status ─────────────────────────────────────────
        public FinalPositionStatus FinalPositionStatus { get; set; }
    }
}
