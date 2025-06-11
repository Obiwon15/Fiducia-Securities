using System;

namespace Securities.Functions.Domain
{
    public class CouponPayment
    {
        public Guid Id { get; set; }
        public string SecurityCode { get; set; }
        public DateOnly PaymentDate { get; set; }
        public decimal FaceValueHeld { get; set; }
        public decimal CouponRate { get; set; }
        public decimal CouponAmount { get; set; }
        public string BeneficiaryAccountId { get; set; }
        public string TransactionReference { get; set; }
        public DateTime ProcessingDateTime { get; set; }
        public HolderType HolderType { get; set; }
        public string Currency { get; set; }
        public bool IsProcessed { get; set; }
        public string ProcessingStatus { get; set; }
        public string ErrorMessage { get; set; }
        public Portfolio_Type_Category PortfolioType { get; set; }
        public bool IsDryRun { get; set; }
        public string ProcessedBy { get; set; }
    }

    public enum HolderType
    {
        Customer = 0,
        Proprietary = 1
    }

    public class CouponSchedule
    {
        public Guid Id { get; set; }
        public Guid SecurityBookingId { get; set; }
        public string SecurityCode { get; set; }
        public DateOnly CouponDate { get; set; }
        public decimal CouponRate { get; set; }
        public int CouponFrequency { get; set; }
        public string DayCountBasis { get; set; }
        public Portfolio_Type_Category Portfolio_Type_Category { get; set; }
        public bool IsProcessed { get; set; }
        public DateOnly? ProcessedDate { get; set; }
        public decimal? ProcessedAmount { get; set; }
    }

    public class CouponPaymentSummary
    {
        public decimal TotalCustomerPayments { get; set; }
        public decimal TotalProprietaryIncome { get; set; }
        public int ProcessedPaymentsCount { get; set; }
        public int SkippedPaymentsCount { get; set; }
        public int ErrorCount { get; set; }
        public List<string> ProcessingErrors { get; set; } = new();
    }
}