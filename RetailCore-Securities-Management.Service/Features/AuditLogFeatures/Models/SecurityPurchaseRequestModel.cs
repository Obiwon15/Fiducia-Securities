using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.AuditLogFeatures.Models
{
    public class SecurityPurchaseRequestModel
    {
        public string Request { get; set; }
        public RequestType RequestType { get; set; }
        public RequestStatus RequestStatus { get; set; }

        public ActionType ActionType { get; set; }
        public Guid InitiatorId { get; set; }
        public string InitiatorName { get; set; }

        public Guid SecurityPurchaseId { get; set; }

        public object MetaInfo { get; set; }
        public string LastComment { get; set; }
        public bool RecentUpdated { get; set; }
        public string RecentlyUpdatedMeta { get; set; }
        public string Reason { get; set; }
    }
}
