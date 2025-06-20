namespace RetailCore_Securities_Management.Domain.Models;
public class AccrualDetailsResponse
{
    public Guid AccrualId { get; set; }
    public string SecurityCode { get; set; }
    public DateOnly AccrualDate { get; set; }
    public Guid ProcessingJobId { get; set; }
    public decimal DailyAccrualAmount { get; set; }
    public decimal CumulativeAccruedInterest { get; set; }
    public decimal CouponRate { get; set; }
    public DateOnly NextCouponDate { get; set; }
    public DateOnly MaturityDate { get; set; }
    public string PortfolioType { get; set; }
    public string DayCountBasis { get; set; }
    public string Currency { get; set; }
    public string TransactionReference { get; set; }
    public int DaysAccrued { get; set; }
    public decimal Position { get; set; }
    public string BookingType { get; set; }
    public string JournalPostingStatus { get; set; }
    public string JournalPostingError { get; set; }
    public bool IsHolidayPeriod { get; set; }
    public DateOnly? NextBusinessDay { get; set; }
    public DateTime CreatedDate { get; set; }
    public string CreatedBy { get; set; }
}
