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
        public decimal? SodConsideration { get; set; }
        public decimal? EodConsideration { get; set; }
        public decimal? TotalPosition { get; set; }
        public decimal? DiscountPremiumPrev { get; set; }
        public decimal? PrevPrice { get; set; }
        public decimal? PrevMtmAmount { get; set; }
        public decimal? PrevFaceValue { get; set; }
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
        public decimal DiscountPremium_LongBuy { get; set; }
        public decimal DiscountPremium_SOD { get; set; }
        public decimal DiscountPremium_LongSale { get; set; }
        public decimal DiscountPremium_OverSell { get; set; }
        public decimal DiscountPremium_ShortSale { get; set; }
        public decimal MtmAdjtAmt_PortfolioBalancingEod { get; set; }
        public decimal MtmAdjtAmt_LongSale { get; set; }
        public decimal MtmAdjtAmt_LongSaleEOD { get; set; }
    }
}
