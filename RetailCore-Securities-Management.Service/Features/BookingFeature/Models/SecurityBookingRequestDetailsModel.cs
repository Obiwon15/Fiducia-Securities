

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
        
        // Bulk upload tracking
        public Guid? BulkUploadId { get; set; }
        public int? BulkUploadSequence { get; set; }
        public int? BulkUploadTotalCount { get; set; }
        public List<CustodyChargeObject> CustodyCharges { get; set; }
    }

    public class BulkUploadSummaryModel
    {
        public Guid BulkUploadId { get; set; }
        public DateTime UploadDate { get; set; }
        public string UploadedBy { get; set; }
        public BookingTransactionType TransactionType { get; set; }
        public int TotalRecords { get; set; }
        public int SuccessfulRecords { get; set; }
        public int FailedRecords { get; set; }
        public List<SecurityBookingRequestDetailsModel> Records { get; set; } = new();
    }

    public class BulkUploadResponseModel
    {
        public Guid BulkUploadId { get; set; }
        public List<Guid> RequestIds { get; set; } = new();
        public int TotalProcessed { get; set; }
        public int SuccessfulCount { get; set; }
        public int FailedCount { get; set; }
        public string Message { get; set; }
        public string Errors { get; set; }
    }
}