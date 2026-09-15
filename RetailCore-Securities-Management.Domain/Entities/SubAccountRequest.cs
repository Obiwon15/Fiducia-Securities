using RetailCore_Securities_Management.Domain.Common;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Entities
{
    public class SubAccountRequest : BaseEntity
    {
        public string CustomerName { get; set; }
        public string CustomerId { get; set; }
        public string Request { get; set; }
        public RequestType RequestType { get; set; }
        public Guid InitiatorId { get; set; }
        public string InitiatorName { get; set; }
        public string ReviewerName { get; set; }
        public RequestStatus RequestStatus { get; set; }
        public string MetaInfo { get; set; }
        public string LastComment { get; set; }
        public Guid? CustomerPortfolioId { get; set; }
        public bool RecentlyUpdated { get; set; }
        public string RecentlyUpdatedMeta { get; set; }
        public string Reason { get; set; }
        public Guid RequestId { get; set; }
        public string AccountId { get; set; }
        /// <summary>
        /// The CASA account number captured at submission time.
        /// Bound to the SubAccount as its default trading account upon approval.
        /// </summary>
        public string AccountNumber { get; set; }
    }
}
