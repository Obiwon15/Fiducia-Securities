using RetailCore_Securities_Management.Domain.Common;

namespace RetailCore_Securities_Management.Domain.Entities.Booking
{
    public class SecurityBookingRequest : BaseEntity
    {
        public string Request { get; set; }
        public RequestType RequestType { get; set; }
        public Guid InitiatorId { get; set; }
        public string InitiatorName { get; set; }
        public RequestStatus RequestStatus { get; set; }
        public string MetaInfo { get; set; }
        public string LastComment { get; set; }

        public string SecurityBookingNumber { get; set; }

        public bool RecentlyUpdated { get; set; }
        public string RecentlyUpdatedMeta { get; set; }
        public string Reason { get; set; }
        public Guid? SecurityBookingId { get; set; }

        public BookingTransactionType BookingTransactionType { get; set; }
        public string JournalPostingReference { get; set; }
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

        public decimal? Commission { get; set; }
        public decimal? SECAndFMDQCharges { get; set; }

        // Bulk upload tracking
        public Guid? BulkUploadId { get; set; }
        public int? BulkUploadSequence { get; set; }
        public int? BulkUploadTotalCount { get; set; }
        public int Tenor { get; set; }
        public decimal Rate { get; set; }
        public int HoldingPeriod { get; set; }
        public decimal? CustodyChargeRate { get; set; }
        public string CustodyChargeMetaInfo { get; set; }
        public bool TakeCustodyCharge { get; set; }
        public string GroupIdentifier { get; set; }

        /// <summary>
        /// The CASA account number captured at trade submission time.
        /// Surfaced directly on this record so the authorizer's review screen can display
        /// Account Name / Account Number without deserialising the full MetaInfo JSON.
        /// May differ from the sub-account's permanent default account if the trader overrode it.
        /// </summary>
        public string CustomerAccountNumber { get; set; }
    }
}
