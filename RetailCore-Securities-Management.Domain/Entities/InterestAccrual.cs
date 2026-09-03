using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities.Booking;

namespace RetailCore_Securities_Management.Domain.Entities
{
    public class InterestAccrual : BaseEntity
    {
        public Guid SecurityBookingId { get; set; }
        public string SecurityCode { get; set; }
        public DateOnly AccrualDate { get; set; }
        public decimal DailyAccrualAmount { get; set; }
        public decimal CumulativeAccruedInterest { get; set; }
        public decimal FaceValue { get; set; }
        public decimal? CouponRate { get; set; }
        public DateOnly NextCouponDate { get; set; }
        public DateOnly MaturityDate { get; set; }
        public string Portfolio { get; set; }
        public string TransactionReference { get; set; }
        public CountBasis DayCountBasis { get; set; }
        public string Currency { get; set; }
        public Portfolio_Type_Category PortfolioTypeCategory { get; set; }
        public bool IsActive { get; set; }

        public Guid ProcessingJobId { get; set; } = Guid.NewGuid();
        public DateOnly ProcessingDate { get; set; }
        public DateOnly? NextBusinessDay { get; set; }
        public int DaysAccrued { get; set; } = 1;
        public bool IsHolidayPeriod { get; set; }
        public string JournalPostingStatus { get; set; }
        public BookingType BookingType { get; set; }
        public decimal Position { get; set; }
        public string JournalPostingError { get; set; }
        public Status Status { get; set; }
    }
}
