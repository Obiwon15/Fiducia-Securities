using RetailCore_Securities_Management.Domain.Common;

namespace RetailCore_Securities_Management.Domain.Entities
{
    public class InterestAccrual
    {
        public Guid Id { get; set; }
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
    }
}
