using RetailCore_Securities_Management.Domain.Entities;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.BookingFeature.Models
{
    public class CustomerCouponPaymentList
    {
        public Guid Id { get; set; }
        public Guid SecurityBookingId { get; set; }
        public string CustomerName { get; set; }
        public string PortfolioId { get; set; }
        public string AccountNumber { get; set; }
        public decimal FaceValue { get; set; }
        public decimal RedemptionAmount { get; set; }
    }
}
