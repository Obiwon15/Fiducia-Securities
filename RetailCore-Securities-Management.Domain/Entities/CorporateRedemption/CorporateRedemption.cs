using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.CorporateAction;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Entities.CorporateRedemption
{
    public class CorporateRedemption : BaseEntity
    {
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
        public string DayCountBasis { get; set; }
        public string CouponRate { get; set; }
        public decimal FaceValue { get; set; }
        public DateOnly RedemptionDate { get; set; }
        public bool RecentlyUpdated { get; set; }
        public string RecentlyUpdatedMeta { get; set; }
        public string Reason { get; set; }
    }

    public enum RedemptionApprovalStatus
    {
        Pending = 0,
        Approved,
        Rejected
    }
}
