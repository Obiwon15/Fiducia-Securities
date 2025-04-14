using RetailCore_Securities_Management.Domain.Entities.Booking;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Entities.CorporateAction
{
    public class CustomerCoupon:BaseEntity
    {
        public SecurityBooking SecurityBooking { get; set; }
        public Guid SecurityBookingId { get; set; }
        public string Security { get; set; }

        public decimal Position { get; set; }
        public decimal AmountDue { get; set; }
        public DateOnly CouponDate { get; set; }
        public CouponApprovalStatus CouponApprovalStatus { get; set; }
        public Guid PortfolioId { get; set; }
    }
}
