using RetailCore_Securities_Management.Domain.Common;

namespace RetailCore_Securities_Management.Domain.Entities.Booking
{
    public class SecurityTransaction : BaseEntity
    {
        public Guid SecurityBookingId { get; set; }
        public Guid SecurityBookingRequestId { get; set; }
        public DateOnly TradeDate { get; set; }
        public DateOnly ValueDate { get; set; }
        public decimal FaceValue { get; set; }
        public decimal Price { get; set; }// what is the different between faceValu and price
        public decimal Consideration { get; set; }
        public decimal DirtyPrice { get; set; }
        public decimal AccruedInterest { get; set; }
        public decimal Yield { get; set; }
        public decimal? FMDQCharge { get; set; }
        public decimal? CustodyFee { get; set; }
        public decimal? WithHoldingTax { get; set; }
        public BookingType BookingType { get; set; }
        public BookingTransactionType BookingTransactionType { get; set; }
        public BookingTransactionType? CustomerTransactionType { get; set; }
        public BookingTransactionType? TransactionType { get; set; }
        public string SecurityName { get; set; }
        public string SecurityCode { get; set; }
        public string OwnerId { get; set; }
        public string CustomerPortfolioId { get; set; }
        public string SubAccountId { get; set; }
        public decimal CouponRate { get; set; }
        public string Currency { get; set; }
        public decimal Discount_Premium { get; set; }
        public decimal Mtm_Adjustment_Amount { get; set; }
        public decimal RealizedPL { get; set; }
        public string JournalPayload { get; set; }
        public string JournalResponse { get; set; }
        public string JournalPostingReference { get; set; }
        public decimal Commission { get; set; }
        public TradeDirection? TradeDirection { get; set; }

        //public decimal Commission { get; set; }
        public string BuyCounterParty { get; set; }
        public string SellCounterParty { get; set; }
        public decimal BuyConsideration { get; set; }
        public decimal SellConsideration { get; set; }
        public decimal? BuyPrice { get; set; }
        public decimal? SellPrice { get; set; }
        public decimal? BuyYield { get; set; }
        public decimal? SellYield { get; set; }
        public decimal? NetSettlement { get; set; }
        public decimal? BuyDiscountRate { get; set; }
        public decimal? SellDiscountRate { get; set; }

        ///Newly aded
        public string TransactionId { get; set; }
        public string DestinationCasaAccount { get; set; }
        public string Narration { get; set; }
        public bool IsCompleted { get; set; }
        public bool IsJournalPosted { get; set; }
        public decimal Position { get; set; }
        public decimal? SecAndFMDQCharge { get; set; }


        public string CommissionJournalRemarks { get; set; }
        public string CommissionDebitNarration { get; set; }
        public string CommissionCreditNarration { get; set; }

        public string FmdqJournalRemarks { get; set; }
        public string FmdqDebitNarration { get; set; }
        public string FmdqCreditNarration { get; set; }

        public string ConsiderationJournalRemarks { get; set; }
        public string ConsiderationDebitNarration { get; set; }
        public string ConsiderationCreditNarration { get; set; }

        public string SecAndFmdqJournalRemarks { get; set; }
        public string SecAndFmdqDebitNarration { get; set; }
        public string SecAndFmdqCreditNarration { get; set; }

        public string CustomerAccountNumber { get; set; }
        public string BankInternalAccount { get; set; }
        public string BankCommissionAccount { get; set; }
        public string BankFmdqAccount { get; set; }
        public bool IsFutureTransaction { get; set; }
        public bool IsCasaCustomerTrade { get; set; }
        public SettlementStatus SettlementStatus { get; set; }
        public DateOnly? SettleDate { get; set; }
        public DateTime? SettlementAttemptedAt { get; set; }
        public bool IsSettlementSuccessful { get; set; }
        public string? SettlementErrorMessage { get; set; }
        public string GroupIdentifier { get; set; }
        public decimal BookValue { get; set; }
        /// <summary>
        /// Reference to parent transaction when this is a split transaction
        /// </summary>
        public Guid? ParentTransactionId { get; set; }

        /// <summary>
        /// Indicates if this transaction is part of a split (Long portion or Short portion)
        /// </summary>
        public SplitType TransactionSplitType { get; set; } = SplitType.None;

        /// <summary>
        /// Reference to the Long portion transaction when parent was split
        /// </summary>
        public Guid? SplitLongTransactionId { get; set; }

        /// <summary>
        /// Reference to the Short portion transaction when parent was split
        /// </summary>
        public Guid? SplitShortTransactionId { get; set; }
        public decimal Premium { get; set; }
        public decimal Discount { get; set; }
        /// <summary>
        /// Set to true by the OCI Recycling Engine after it has processed this sell transaction.
        /// Prevents double-recycling if the EOD job is re-run.
        /// Only meaningful for FVOCI Sell transactions.
        /// </summary>
        public bool OciRecycled { get; set; }
    }


    public class SecuritiesPurchaseDto
    {       
        public string Issuer { get; set; }
        public string Description { get; set; }
        public DateOnly? MaturityDate { get; set; }
        public DateTime? LastCouponDate { get; set; }
        public decimal CouponRate { get; set; }
        public string Currency { get; set; }
        public DateOnly TradeDate { get; set; }
        public DateOnly ValueDate { get; set; }
        public decimal Yield { get; set; }
        public decimal DirtyPrice { get; set; }
        public decimal AccruedInterest { get; set; }
        public string Counterparty { get; set; }
        public string PortfolioCategory { get; set; }
        public string PortfolioSubCategory { get; set; }
        public decimal Price { get; set; }
        public decimal FaceValue { get; set; }
        public string Narration { get; set; }
        public decimal Consideration { get; set; }
        public string SecurityCode { get; set; }
        public string SecurityName { get; set; }
        public BookingTransactionType BookingTransactionType { get; set; }

    }
}
