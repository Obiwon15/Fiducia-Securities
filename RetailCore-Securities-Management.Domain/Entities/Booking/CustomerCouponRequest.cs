using RetailCore_Securities_Management.Domain.Common;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Entities.Booking
{
    public class CustomerCouponRequest:BaseEntity
    {
        public Guid InitiatorId { get; set; }
        public string InitiatorName { get; set; }
        public RequestStatus RequestStatus { get; set; }
        public string MetaInfo { get; set; }
        public string LastComment { get; set; }
        public string Reason { get; set; }
        public Guid? SecurityBookingId { get; set; }
        public string Request { get; set; }
    }
}
