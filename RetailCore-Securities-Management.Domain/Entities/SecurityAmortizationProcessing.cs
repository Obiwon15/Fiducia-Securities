using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Entities
{
    public class SecurityAmortizationProcessing
    {
        public Guid Id { get; set; }
        public string SecurityName { get; set; }
        public decimal Consideration { get; set; }
        public decimal FaceValue { get; set; }
        public decimal PurchasePrice { get; set; }
        public decimal Price { get; set; }
        public decimal DailyAmortizationAmount { get; set; }
        public decimal CouponRate { get; set; }
        public decimal TotalDiscount { get; set; }
        public string Request { get; set; }
        public string Response { get; set; }
        public string Message { get; set; }
        public DateTime MaturityDate { get; set; }
        public DateTime PurchaseDate { get; set; }
        public DateTime LastAmortizationDate { get; set; }
        public DateTime CreatedAt { get; set; }
    }
}
