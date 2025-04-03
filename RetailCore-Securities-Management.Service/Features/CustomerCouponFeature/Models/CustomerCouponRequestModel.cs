using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.CustomerCouponFeature.Models
{
    public class CustomerCouponRequestModel
    {
        public Guid SecurityBookdingId { get; set; }
        public string SecurityCode { get; set; }
        public DateOnly CouponDate { get; set; }
    }
}
