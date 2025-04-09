using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;

namespace RetailCore_Securities_Management.Service.Features.CustomerRedemptionFeature
{
    public class CustomerRedemptionDetialsModel
    {
        public Guid Id { get; set; }
        public Guid SecurityBookingId { get; set; }
        public string Security { get; set; }
        public string Issuer { get; set; }
        public string Description { get; set; }
        public DateOnly MaturityDate { get; set; }

        public string Currency { get; set; }
        public CountBasis DayCountBasis { get; set; }
        public decimal Position { get; set; }
        public decimal? WithHoldingTax { get; set; }
        public string CouponRate { get; set; }

        public decimal RedemptionAmount { get; set; }
        public DateOnly CouponDate { get; set; }
        public SecurityPurchaseIntervals? CouponPaymentFrequency { get; set; }
        public decimal TotalCouponAmountDue { get; set; }

        public RedemptionApprovalStatus RedemptionApprovalStatus { get; set; }



        public DateOnly RedemptionDate { get; set; }
        public Portfolio_Type_Category Portfolio_Type_Category { get; set; }
    }
}
