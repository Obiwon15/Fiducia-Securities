using RetailCore_Securities_Management.Domain.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.CustomerCouponFeature.Models
{
    public class DueCouponFilter : BaseFilter
    {
        public Guid SecurityBookingId { get; set; }
        public DateOnly  CouponDate { get; set; }

    }

    public class DueCustomerCouponFilter : BaseFilter
    {
        public DateOnly CouponDate { get; set; }    

    }
}
