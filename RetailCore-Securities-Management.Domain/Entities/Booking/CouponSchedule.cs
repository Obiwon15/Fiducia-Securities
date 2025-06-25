using RetailCore_Securities_Management.Domain.Common;

namespace RetailCore_Securities_Management.Domain.Entities.Booking
{
    public class CouponSchedule : BaseEntity
    {
        public SecurityBooking SecurityBooking { get; set; }
        public Guid SecurityBookingId { get; set; }
        public Portfolio_Type_Category Portfolio_Type_Category { get; set; }
        public DateOnly CouponDate { get; set; }

        public string SecurityCode { get; set; }
        public decimal CouponRate { get; set; }
        public SecurityPurchaseIntervals CouponFrequency { get; set; }
        public CountBasis DayCountBasis { get; set; }
        public bool IsProcessed { get; set; }
        public DateOnly? ProcessedDate { get; set; }
        public decimal? ProcessedAmount { get; set; }
        public string Currency { get; set; }
    }

}
