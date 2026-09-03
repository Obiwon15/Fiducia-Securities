using RetailCore_Securities_Management.Domain.Common;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.CustomerCouponFeature.Models
{
    public class CustomerSecurityCouponList
    {
        public Guid Id { get; set; }
        public string Security { get; set; }
        public decimal Position { get; set; }
        public decimal TotalCouponAmountDue { get; set; }
        public DateOnly CouponDate { get; set; }
        public Portfolio_Type_Category Portfolio_Type_Category { get; set; }
    }
}
