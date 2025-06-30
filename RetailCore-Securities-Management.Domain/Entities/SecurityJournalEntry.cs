namespace RetailCore_Securities_Management.Domain.Entities
{
    public class SecurityJournalEntry : BaseEntity
    {

        public Guid SecurityPurchaseId { get; set; }
        public string TransactionId { get; set; }
        public SecuryTransactionType TransactionType { get; set; }
        public string Narration { get; set; }
        public string JournalPostingPayLoad { get; set; }
        public bool? JournalPostingStatus { get; set; }
        public bool Completed { get; set; } = false;
        public Guid? RequestId { get; set; }
    }


    public enum SecuryTransactionType
    {
        Buy = 0,
        Sell = 1,

    }
}
