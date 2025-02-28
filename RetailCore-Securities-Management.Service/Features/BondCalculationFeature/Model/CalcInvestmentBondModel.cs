using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model
{
    public class CalcInvestmentBondModel
    {
        public decimal Principal { get; set; }
        public decimal InterestRate { get; set; }
        public int Tenor { get; set; }
        public DateTime? ValueDate { get; set; }
        public DateTime? MaturityDate { get; set; }
        public decimal? CouponRate { get; set; }
        //public Frequency? Frequency { get; set; }
        public decimal? CleanPrice { get; set; }
        public SecurityPurchaseIntervals? Interval { get; set; }
    }
}
