using RetailCore_Securities_Management.Domain.Entities.CorporateAction;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.CouporateActionFeatures.Model
{
    public class CorporateCouponModel
    {
        public Guid SecurityBookingId { get; set; }
        public string Security { get; set; }

        public decimal Position { get; set; }
        public decimal AmountDue { get; set; }
        public DateTime CouponDate { get; set; }
        public CouponApprovalStatus CouponApprovalStatus { get; set; }

        public decimal? WithHoldingTax { get; set; }
        public DateOnly MaturityDate { get; set; }
        public string Issuer { get; set; }
        public string Description { get; set; }

        public string Currency { get; set; }
        public CouponPaymentFrequency CouponPaymentFrequency { get; set; }
        public string CouponRate { get; set; }
        public bool RecentlyUpdated { get; set; }
        public string RecentlyUpdatedMeta { get; set; }
        public string Reason { get; set; }
    }
}
