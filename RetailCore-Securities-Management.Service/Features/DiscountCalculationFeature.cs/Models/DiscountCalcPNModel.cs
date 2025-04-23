using RetailCore_Securities_Management.Domain.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.DiscountCalculationFeature.cs.Models
{
    public class DiscountCalcPNModel
    {
        public decimal? FaceValue { get; set; }
        public DateOnly ValueDate { get; set; }
        public DateOnly MaturityDate { get; set; }
        public decimal DiscountRate { get; set; }
        public CountBasis Basis { get; set; }
    }

    public class DiscountCalcPNResponse
    {
        public decimal? Price { get; set; }
        public decimal? DiscountValue { get; set; }
        public decimal? TrueYield { get; set; }
        public decimal? TrueYieldPercent { get; set; }
        public decimal? TotalConsideration { get; set; }
    }
}
