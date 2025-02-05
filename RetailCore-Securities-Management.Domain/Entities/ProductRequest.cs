using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Entities
{
    public class ProductRequest:BaseEntity
    {
        public string Request { get; set; }
        public RequestType RequestType { get; set; }
        public Guid InitiatorId { get; set; }
        public string InitiatorName { get; set; }
        public RequestStatus RequestStatus { get; set; }
        public string MetaInfo { get; set; }
        public string LastComment { get; set; }
        public Guid? ProductId { get; set; }
        public bool RecentUpdated { get; set; }
        public string RecentlyUpdatedMeta { get; set; }
        public string Reason { get; set; }
        public ProductType? ProductType { get; set; }
    }

    public enum RequestType
    {
        Create = 0,
        Modify = 1,
        Deactivation = 2,
        Reactivation = 3       
    }

    public enum RequestStatus
    {
        Draft = 0,
        InReview = 1,
        Approved = 2,
        InIssue = 3
    }

    public enum ProductType
    {
        Interest_Bearing=0,
        Discounted=1
    }
}
