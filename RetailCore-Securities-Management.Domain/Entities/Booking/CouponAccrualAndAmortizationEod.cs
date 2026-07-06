namespace RetailCore_Securities_Management.Domain.Entities.Booking
{
    public class CouponAccrualAndAmortizationEod : BaseEntity
    {
        public Guid SecurityBookingId { get; set; }
        public DateOnly AccrualDate { get; set; }
        public decimal OpeningBookValue { get; set; }
        public decimal DailyCouponAccrual { get; set; }
        public decimal DailyEirInterest { get; set; }
        public decimal DailyAmortization { get; set; }
        public decimal ClosingBookValue { get; set; }
        public string? Currency { get; set; }

        // Coupon Accrual Journal — DR CouponReceivable / CR InterestIncome
        public string? CouponAccrualJournalRequest { get; set; }
        public string? CouponAccrualJournalResponse { get; set; }

        // Premium Amortization or Discount Accretion Journal (null when not posted)
        public bool AmortizationJournalPosted { get; set; }
        public string? AmortizationJournalRequest { get; set; }
        public string? AmortizationJournalResponse { get; set; }
    }
}
