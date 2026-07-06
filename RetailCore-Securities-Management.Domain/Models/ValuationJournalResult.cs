namespace RetailCore_Securities_Management.Domain.Models
{
    public class ValuationJournalResult
    {
        public string TransactionId { get; set; }
        public string Payload { get; set; }
        public string Response { get; set; }
        public bool IsSuccess { get; set; }
        public string Error { get; set; }
    }
}