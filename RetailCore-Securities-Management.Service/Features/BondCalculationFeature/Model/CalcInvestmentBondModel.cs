using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics.Metrics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model
{
    public class CalcInvestmentBondModel
    {
        public decimal FaceValue { get; set; }
        public decimal InterestRate { get; set; }
        public int Tenor { get; set; }
        public DateOnly? ValueDate { get; set; }
        public DateOnly? MaturityDate { get; set; }
        public decimal? CouponRate { get; set; }
        //public Frequency? Frequency { get; set; }
        public decimal? CleanPrice { get; set; }
        public SecurityPurchaseIntervals? Interval { get; set; }
        public CountBasis? DayCountBasis { get; set; }
        public decimal? CurrrentDiscountPremiumAmount { get; set; }
        public decimal? CurrentFaceValuePostition { get; set; }
        public decimal? CurrentMtmAdjustmentAmount { get; set; }
        public decimal? NewConsideration { get; set; }
        public decimal? PrevConsideration { get; set; }

        public static int MapDayCountBasis(CountBasis DayCountBasis)
        {
            switch (DayCountBasis)
            {
                case CountBasis.Actual_Actual:
                    return 1;
                case CountBasis.Actual_360:
                    return 2;
                case CountBasis.Actual_365:
                    return 3;
                case CountBasis.Thirty_360:
                    return 4;
                default:
                    return 1;
            }
        }
    }

    public class CalcInvestmentBondResponse
    {
        public DateOnly? LastCouponDate { get; set; }
        public DateOnly? NextCouponDate { get; set; }
        public decimal AccruedInterest { get; set; }
        public decimal YieldRate { get; set; }
        public decimal DirtyPrice { get; set; }
        public decimal BondConsideration { get; set; }
        public decimal CouponReceivable { get; set; }
        public decimal DiscountPremiumAmount { get; set; }
        public decimal DiscountPremiumAmountEod { get; set; }
        public decimal DiscountPremiumAmountShortBuyLongSale { get; set; }
        public decimal MtmAdjtAmtLongBuy { get; set; }
        public decimal MtmAdjtAmtLongSaleShortBuy { get; set; }
        public decimal MtmAdjtAmtPortfolioBalancingEod { get; set; }
        public decimal CleanValue { get; set; }
        public decimal Premium { get; set; }
        public decimal Discount { get; set; }
    }

    public class CalTenorRequest
    {
        public string SecurityCode { get; set; }
        [Required]  
        public DateTime PurchaseValueDate { get; set; }
    }
}
