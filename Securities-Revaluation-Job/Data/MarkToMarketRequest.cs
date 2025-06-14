using static Securities_Revaluation_Job.Utilitites.Enums;

namespace Securities_Revaluation_Job.Data
{
    public class MarkToMarketRequest : BaseEntity
    {
        public string Request { get; set; }
        public RequestType RequestType { get; set; }
        public Guid InitiatorId { get; set; }
        public string InitiatorName { get; set; }
        public string ReviewerName { get; set; }
        public RequestStatus RequestStatus { get; set; }
        public string MetaInfo { get; set; }
        public string LastComment { get; set; }
        public bool RecentlyUpdated { get; set; }
        public string RecentlyUpdatedMeta { get; set; }
        public string Reason { get; set; }
        public Guid RequestId { get; set; }
        public int InstrumentsCount { get; set; }
        public string Comment { get; set; }
        public ProductType ProductType { get; set; }
    }
}
