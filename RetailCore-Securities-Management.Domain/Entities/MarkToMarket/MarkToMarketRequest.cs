using RetailCore_Securities_Management.Domain.Common;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Entities.MarkToMarket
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
        public Guid? BatchId { get; set; }
        public int InstrumentsCount { get; set; }
        public string Comment { get; set; }
        public ProductType ProductType { get; set; }
    }
}
