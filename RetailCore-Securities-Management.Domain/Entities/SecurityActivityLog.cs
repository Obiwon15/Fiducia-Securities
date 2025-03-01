
namespace RetailCore_Securities_Management.Domain.Entities
{
    public class SecurityActivityLog:BaseEntity
    {
        
        public Guid? SecurityBookingId { get; set; }
        public Guid? SecurityBookingRequestId { get; set; }
        public string Description { get; set; }
      
    }
}