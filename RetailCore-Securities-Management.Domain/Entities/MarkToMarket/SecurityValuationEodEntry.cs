using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities.Booking;

namespace RetailCore_Securities_Management.Domain.Entities.MarkToMarket
{
    public class SecurityValuationEodEntry : BaseEntity
    {
        public Guid SecurityBookingId { get; set; }
        public Guid ProductId { get; set; }
        public Guid RunId { get; set; }
        public DateOnly BusinessDate { get; set; }

        public string InstrumentName { get; set; }
        public string SecurityName { get; set; }
        public Portfolio_Type_Category PortfolioCategory { get; set; }

        public decimal FaceValue { get; set; }
        public decimal MarketPrice { get; set; }
        public decimal PreviousFairValue { get; set; }
        public decimal CurrentFairValue { get; set; }
        public decimal MovementAmount { get; set; }
        public decimal BookValue { get; set; }
        public bool IsShortPosition { get; set; }

        public string JournalPayload { get; set; }
        public string JournalResponse { get; set; }
        public string JournalTransactionId { get; set; }
        public bool IsJournalPosted { get; set; }
        public string JournalPostingError { get; set; }

        public ValuationStatus ValuationStatus { get; set; }
        public bool IsSuccessful { get; set; }
        public string FailureReason { get; set; }
        public string EocRequestModel { get; set; }
        public Status Status { get; set; }
    }
}