namespace RetailCore_Securities_Management.Service.Features.ActivityLogFeatures
{
    public class NewSecurityBookingLogModel
    {
        public Guid? SecurityBookingId { get; set; }
        public Guid? SecurityBookingRequestId { get; set; }
        public string Description { get; set; }
        public string MakerId { get; set; }
        public string MakerName { get; set; }
    }
}