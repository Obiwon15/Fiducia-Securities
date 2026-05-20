using RetailCore_Securities_Management.Domain.Common;

namespace RetailCore_Securities_Management.Domain.Entities.GLMapping
{
    public class CustomerTradeGLMappingRequest : BaseEntity
    {
        public string Request { get; set; }
        public RequestType RequestType { get; set; }
        public Guid InitiatorId { get; set; }
        public string InitiatorName { get; set; }
        public RequestStatus RequestStatus { get; set; }
        public string MetaInfo { get; set; }
        public string LastComment { get; set; }
        public string Reason { get; set; }
        public Guid? CustomerTradeGLMappingId { get; set; }
        public bool RecentlyUpdated { get; set; }
        public string RecentlyUpdatedMeta { get; set; }

        public Guid SubPortfolioId { get; set; }
        public SubPortfolio SubPortfolio { get; set; }
        public Security_Category SecurityCategory { get; set; }

        // Mandatory GL Accounts
        public string CustomerSecuritiesAssetAccount { get; set; }
        public string CustomerSecuritiesAssetAccountName { get; set; }

        public string CustomerAccruedInterestAccount { get; set; }
        public string CustomerAccruedInterestAccountName { get; set; }

        public string CustomerSettlementControlAccount { get; set; }
        public string CustomerSettlementControlAccountName { get; set; }

        public string PendingSettlementAccount { get; set; }
        public string PendingSettlementAccountName { get; set; }

        public string FailedSettlementAccount { get; set; }
        public string FailedSettlementAccountName { get; set; }

        public string SuspenseAccount { get; set; }
        public string SuspenseAccountName { get; set; }

        public string ReversalAccount { get; set; }
        public string ReversalAccountName { get; set; }

        // Optional GL Accounts
        public string TradeReceivableAccount { get; set; }
        public string TradeReceivableAccountName { get; set; }

        public string TradePayableAccount { get; set; }
        public string TradePayableAccountName { get; set; }

        public string ExternalSettlementAccount { get; set; }
        public string ExternalSettlementAccountName { get; set; }
    }
}
