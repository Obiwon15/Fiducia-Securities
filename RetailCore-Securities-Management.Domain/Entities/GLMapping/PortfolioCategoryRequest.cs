using RetailCore_Securities_Management.Domain.Common;

namespace RetailCore_Securities_Management.Domain.Entities.GLMapping
{
    public class PortfolioCategoryRequest : BaseEntity
    {
        public string Request { get; set; }
        public RequestType RequestType { get; set; }
        public Guid InitiatorId { get; set; }
        public string InitiatorName { get; set; }
        public RequestStatus RequestStatus { get; set; }
        public string MetaInfo { get; set; }
        public string LastComment { get; set; }
        public Guid? PortfolioCategoryId { get; set; }
        public bool RecentlyUpdated { get; set; }
        public string RecentlyUpdatedMeta { get; set; }
        public string Reason { get; set; }
        public Portfolio_Type_Category Portfolio_Type_Category { get; set; }
        // Third Party Settlement GL Mapping
        public string InterestBearingNetSettlementAccount { get; set; }
        public string InterestBearingNetSettlementAccountName { get; set; }
        public string DiscountNetSettlementAccount { get; set; }
        public string DiscountNetSettlementAccountName { get; set; }
        // Third Party Solo Trade GL Mapping
        public string InterestBearingConsiderationAccount { get; set; }
        public string InterestBearingConsiderationAccountName { get; set; }
        public string DiscountConsiderationAccount { get; set; }
        public string DiscountConsiderationAccountName { get; set; }

    }
}
