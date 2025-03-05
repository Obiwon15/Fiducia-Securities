using RetailCore_Securities_Management.Domain.Common;
using System;
using System.Collections.Generic;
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
        public decimal? CurrrentDiscountPremiumAmount { get; set; }
        public decimal? CurrentFaceValuePostition { get; set; }
        public decimal? CurrentMtmAdjustmentAmount { get; set; }
        public decimal? NewConsideration { get; set; }
        public decimal? PrevConsideration { get; set; }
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
    }
}
