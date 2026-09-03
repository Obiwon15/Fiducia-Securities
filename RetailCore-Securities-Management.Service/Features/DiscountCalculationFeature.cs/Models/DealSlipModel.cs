using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.DiscountCalculationFeature.cs.Models
{
    public class DealSlipModel
    {
        public decimal? TotalPurchase { get; set; }
        public decimal TotalSale { get; set; }
        public decimal? FmdqorSecRate { get; set; }
        public decimal? CommissionRate { get; set; }
    }

    public class DealSlipResponse
    {
        public decimal IncomeOrLoss { get; set; }
        public decimal CommissionAmount { get; set; }
        public decimal FmdqorSecCharge { get; set; }
    }
}
