using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.CorporateRedemptionFeature.Model
{
    public class CorpRedemptionModel
    {
        public Guid Id { get; set; }
        public Guid SecurityBookingId { get; set; }
        public string Security { get; set; }
        public decimal? WithHoldingTax { get; set; }
        public decimal Position { get; set; }
        public decimal RedemptionAmount { get; set; }
        public DateOnly MaturityDate { get; set; }
        public string Issuer { get; set; }
        public string Description { get; set; }
        public RedemptionApprovalStatus RedemptionApprovalStatus { get; set; }

        public string Currency { get; set; }
        public CountBasis DayCountBasis { get; set; }
        public string CouponRate { get; set; }
        public DateOnly RedemptionDate { get; set; }
        public Portfolio_Type_Category Portfolio_Type_Category { get; set; }
    }
}
