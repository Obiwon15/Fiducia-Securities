using RetailCore_Securities_Management.Domain.Common;
using System.ComponentModel.DataAnnotations.Schema;

namespace RetailCore_Securities_Management.Domain.Entities.Booking
{
    public class SecurityBooking : BaseEntity
    {
        public Guid ProductId { get; set; }
        public string GroupIdentifier { get; set; }
        public string SecurityName { get; set; }
        public string SecurityCode { get; set; }

        public BookingType BookingType { get; set; }
        public Portfolio_Type_Category Portfolio_Type_Category { get; set; }
        public Portfolio_Sub Portfolio_Type_Sub_Category { get; set; }
        public DateOnly TradeDate { get; set; }
        public DateOnly ValueDate { get; set; }
        public string Depository { get; set; }
        public decimal FaceValue { get; set; }
        public decimal Price { get; set; }
        public string Narration { get; set; }
        public decimal Consideration { get; set; }
        public RedemptionApprovalStatus RedemptionApprovalStatus { get; set; }
        public int Tenor { get; set; }
        public decimal Rate { get; set; }
        public int HoldingPeriod { get; set; }

        #region for customers
        public Guid? CustomerPortfolioId { get; set; }
        public Guid? SubAccountId { get; set; }
        public Guid? SubPortfolioId { get; set; }
        #endregion


        #region for coutner party
        public string CounterPartyId { get; set; }
        public string CounterPartyName { get; set; }
        public decimal? BuyConsideration { get; set; }
        public decimal? SellConsideration { get; set; }
        public string BuyCounterParty { get; set; }
        public string SellCounterParty { get; set; }
        public decimal? BuyPrice { get; set; }
        public decimal? SellPrice { get; set; }
        public decimal? BuyYield { get; set; }
        public decimal? SellYield { get; set; }
        public decimal? NetSettlement { get; set; }
        public decimal? BuyDiscountRate { get; set; }
        public decimal? SellDiscountRate { get; set; }
        #endregion

        public decimal Position { get; set; }

        //computed
        public decimal DirtyPrice { get; set; }
        public decimal AccruedInterest { get; set; }
        public decimal Yield { get; set; }

        //for sell
        public decimal? FMDQCharge { get; set; }
        public decimal? CustodyFee { get; set; }
        public decimal? WithHoldingTax { get; set; }

        public BookingTransactionType BookingTransactionType { get; set; }

        public bool RecentlyUpdated { get; set; }
        public string RecentlyUpdatedMeta { get; set; }
        public ProductType ProductType { get; set; }
        public Guid? SecurityBookingRequestId { get; set; }
        public string Issuer { get; set; }
        public decimal Discount_Premium { get; set; }
        public DateOnly MaturityDate { get; set; }
        public decimal RedemptionAmount { get; set; }
        public decimal Mtm_Adjustment_Amount { get; set; }

        public decimal? DiscountRate { get; set; }
        public decimal? DiscountValue { get; set; }

        //solo trade
        public decimal? Commission { get; set; }
        public string Currency { get; set; }

        // Custody Charge
        public decimal? CustodyChargeRate { get; set; }
        public string CustodyChargeMetaInfo { get; set; }
        public bool TakeCustodyCharge { get; set; }
        public decimal? SecAndFMDQCharge { get; set; }
        public string TransactionId { get; set; }
        public SettlementStatus SettlementStatus { get; set; }
        public DateOnly? SettleDate { get; set; }
        public string? SettlementRemark { get; set; }
        public bool IsSettlementFinalized { get; set; }

        [NotMapped]
        public string InstrumentName { get; set; }

        [NotMapped]
        public string SubPortfolioName { get; set; }

        [NotMapped]
        public DateTime? LastMtmDate { get; set; }
        public decimal BookValue { get; set; }
        public decimal WeightedAverage { get; set; }
        public decimal Premium { get; set; }
        public decimal Discount { get; set; }
        public decimal CouponRate { get; set; }
        public decimal SettledAccruedInterest { get; set; }
        public decimal UnsettledAccruedInterest { get; set; }
        public decimal SettledBookValue { get; set; }
        public decimal UnsettledBookValue { get; set; }
        [NotMapped]
        public decimal TotalBookValue => SettledBookValue + UnsettledBookValue;
        public decimal SettledFaceValue { get; set; }
        public decimal UnsettledFaceValue { get; set; }
        public decimal SettledConsideration { get; set; }
        public decimal UnsettledConsideration { get; set; }
        public decimal SettledPremium { get; set; }
        public decimal SettledDiscount { get; set; }
        public decimal UnsettledPremium { get; set; }
        public decimal UnsettledDiscount { get; set; }
        public int CouponFrequency { get; set; }
        public decimal PortfolioEIR { get; set; }
        public bool EIR_Recompute_Flag { get; set; }
        public DateOnly? EIR_Last_Recompute_Date { get; set; }

        #region Valuation Engine fields
        /// <summary>Most recently computed fair value. FaceValue × (MarketPrice / 100).</summary>
        public decimal FairValue { get; set; }

        /// <summary>
        /// Unrealised gain/loss from the last valuation run.
        /// Long: FairValue − BookValue. Short: CurrentFairValue − PreviousFairValue.
        /// </summary>
        public decimal UnrealisedGainLoss { get; set; }

        /// <summary>
        /// Cumulative OCI reserve balance for FVOCI holdings.
        /// Accumulated as OciReserve += movementToPost each EOD.
        /// Handoff field read by OCI Recycling. Not updated for FVPL.
        /// DO NOT zero from Maturity Engine — owned by OCI Recycling engine.
        /// </summary>
        public decimal OciReserve { get; set; }

        /// <summary>Business date on which this holding was last valued.</summary>
        public DateOnly? ValuationDate { get; set; }

        /// <summary>
        /// Outcome of the last valuation attempt for this holding.
        /// DO NOT overwrite from Maturity Engine — owned by Valuation Engine.
        /// </summary>
        public ValuationStatus ValuationStatus { get; set; }
        #endregion

        // Phase 0.3 — maturity processing status (separate from ValuationStatus)
        public MaturityProcessingStatus MaturityProcessingStatus { get; set; }
        /// <summary>
        /// Amount Treasury/Ops has confirmed the issuer actually paid toward principal redemption
        /// at maturity. Null = assume the full outstanding FaceValue will be received (normal case).
        /// Set to 0 for a confirmed missed payment, or a partial value for a partial redemption.
        /// Mirrors CouponSchedule.IssuerAmountReceived. Read by the Maturity Engine at settlement
        /// time; not auto-cleared afterwards.
        /// </summary>
        public decimal? ActualPrincipalReceived { get; set; }
        [NotMapped]
        public decimal CleanValue
        {
            get
            {
                if (Price > 0)
                    return Math.Round(FaceValue * (Price / 100m), 12);
                return 0;
            }
        }
    }

    public enum BookingType
    {
        CouterParty = 0,
        Customer = 1
    }

    public enum BookingTransactionType
    {
        // Trade-Related
        Buy = 0,
        Sell = 1,
        Pledge = 2,
        ThirdParty = 3,
        SoloTrade = 4,
        Settlement = 5,

        // Interest-Related
        DailyAccrual = 10,
        CouponPayment = 11,

        // Reversals & Corrections
        AccrualReversal = 30,
        CouponReversal = 31,
        ManualCorrection = 32,
    }

    public enum RedemptionApprovalStatus
    {
        Pending = 0,
        Approved,
        Rejected
    }

    public enum TradeDirection
    {
        Buy = 0,
        Sell = 1
    }

    public class IBISecurity
    {
        public string InstrumentCode { get; set; }
        public string InstrumentName { get; set; }
        public string ProductName { get; set; }
        public DateOnly MaturityDate { get; set; }
        public decimal? CurrentPrice { get; set; }
        public decimal BookValue { get; set; }
        public decimal FaceValue { get; set; }
        public decimal DirtyPrice { get; set; }
        public decimal? CouponRate { get; set; }
        public decimal WeightedAveragePrice { get; set; }
        public string Status { get; set; }
        public DateOnly LastDate { get; set; }
        public Portfolio_Sub SubPortfolioCategory { get; set; }
        public Portfolio_Type_Category PortfolioCategory { get; set; }
        public string SubPortfolioId { get; set; }
        public string SubPortfolioName { get; set; }
        public decimal SettledBookValue { get; set; }
        public decimal UnsettledBookValue { get; set; }
        public decimal TotalBookValue { get; set; }


    }

    public class DISecurity
    {
        public string InstrumentName { get; set; }
        public string ProductName { get; set; }
        public string MaturityDate { get; set; }
        public string DaysToMaturity { get; set; }
        public decimal BookValue { get; set; }
        public decimal FaceValue { get; set; }
        public decimal Yield { get; set; }
        public decimal WeightedAverageDiscountRate { get; set; }
        public decimal WeightedAverageYield { get; set; }
        public string Status { get; set; }
        public DateOnly LastDate { get; set; }
        public Portfolio_Type_Category PortfolioCategory { get; set; }
        public string SubPortfolioId { get; set; }
        public string SubPortfolioName { get; set; }
        public decimal settledBookValue { get; set; }
        public decimal UnsettledBookValue { get; set; }
        public decimal TotalBookValue { get; set; }
    }

}
