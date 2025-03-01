

using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;

namespace RetailCore_Securities_Management.Service.Features.BookingFeature.Models
{
    public class SecurityBookingRequestDetailsModel
    {
        public Guid Id { get; set; }
        public Guid? SecurityBookingId { get; set; }
        public string Request { get; set; }
        public RequestType RequestType { get; set; }
        public Guid InitiatorId { get; set; }
        public string InitiatorName { get; set; }
        public RequestStatus RequestStatus { get; set; }
        public string MetaInfo { get; set; }
        public string LastComment { get; set; }
        public bool RecentlyUpdated { get; set; }
        public string RecentlyUpdatedMeta { get; set; }
        public string Reason { get; set; }
        public BookingTransactionType BookingTransactionType { get; set; }
    }
}