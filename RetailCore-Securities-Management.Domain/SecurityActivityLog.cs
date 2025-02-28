
using RetailCore_Securities_Management.Domain.Entities;
using System.Buffers.Text;

namespace RetailCore_Securities_Management.Service.Features.ActivityLogFeatures
{
    public class SecurityActivityLog:BaseEntity
    {
       
        public Guid? SecurityBookingId { get; set; }
        public Guid? SecurityBookingRequestId { get; set; }
        public object Description { get; set; }
        
    }
}