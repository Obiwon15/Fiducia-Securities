using RetailCore_Securities_Management.Domain.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.DiscountCalculationFeature.cs.Models
{
    public class DiscountCalcModel
    {
        public decimal? FaceValue { get; set; }
        public DateOnly ValueDate { get; set; }
        public DateOnly MaturityDate { get; set; }
        public decimal DiscountRate { get; set; }
        public DiscountInstrubmentType DiscountInstrumentType { get; set; }
        public CountBasis Basis { get; set; }
    }

    public class DiscountCalcResponse
    {
        public decimal AccruedInterest { get; set; }
        public decimal Price { get; set; }
        public decimal YieldRate { get; set; }
        public decimal TrueYield { get; set; }
        public decimal DirtyPrice { get; set; }
        public decimal TotalConsideration { get; set; }
        public decimal DiscountValue { get; set; }
        public decimal DiscountPremiumAmount { get; set; }
        public decimal DiscountPremiumAmountEod { get; set; }
        public decimal DiscountPremiumAmountShortBuyLongSale { get; set; }
        public decimal MtmAdjtAmtLongBuy { get; set; }
        public decimal MtmAdjtAmtLongSaleShortBuy { get; set; }
        public decimal MtmAdjtAmtPortfolioBalancingEod { get; set; }
    }
}
