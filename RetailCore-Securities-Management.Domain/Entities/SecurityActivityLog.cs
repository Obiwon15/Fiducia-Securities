
namespace RetailCore_Securities_Management.Domain.Entities
{
    public class SecurityActivityLog:BaseEntity
    {
        
        public object SecurityBookingId { get; set; }
        public object SecurityBookingRequestId { get; set; }
        public object Description { get; set; }
      
    }
}