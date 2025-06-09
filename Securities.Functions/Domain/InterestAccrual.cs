namespace Securities.Functions.Domain
{
    public class InterestAccrual
    {
        public Guid Id { get; set; }
        public string SecurityCode { get; set; }
        public DateOnly AccrualDate { get; set; }
        public decimal DailyAccrualAmount { get; set; }
        public decimal CumulativeAccruedInterest { get; set; }
        public decimal FaceValue { get; set; }
        public decimal CouponRate { get; set; }
        public DateOnly NextCouponDate { get; set; }
        public DateOnly MaturityDate { get; set; }
        public string Portfolio { get; set; }
        public string TransactionReference { get; set; }
    }

    public class SecurityInstrument
    {
        public Guid Id { get; set; }
        public string SecurityCode { get; set; }
        public decimal FaceValue { get; set; }
        public decimal CouponRate { get; set; }
        public DateOnly IssueDate { get; set; }
        public DateOnly MaturityDate { get; set; }
        public int CouponInterval { get; set; }
        public string DayCountBasis { get; set; }
        public string Currency { get; set; }
        public DateOnly? LastCouponDate { get; set; }
        public DateOnly NextCouponDate { get; set; }
        public decimal CurrentAccruedInterest { get; set; }
        public string Portfolio { get; set; }
    }
}