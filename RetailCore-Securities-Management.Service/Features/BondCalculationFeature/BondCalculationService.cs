using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model;
using Securities.Functions.Features.Bonds;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.BondCalculationFeature
{
    public class BondCalculationService : IBondCalculationService
    {
        public BondCalculationService()
        {
                
        }

        public AppResponse<CalcInvestmentBondResponse> AllBondCalc(CalcInvestmentBondModel model)
        {
            DateOnly? lastCouponDate = null;
            DateOnly? nextCouponDate = null;
            decimal accruedInterest = 0;
            decimal yieldRate = 0;
            decimal dirtyPrice = 0;
            decimal bondConsideration = 0;
            decimal couponReceivable = 0;
            decimal discountPremiumAmount = 0;
            decimal discountPremiumAmountEod = 0;
            decimal discountPremiumAmountShortBuyLongSale = 0;
            decimal mtmAdjtAmtLongBuy = 0;
            decimal mtmAdjtAmtLongSaleShortBuy = 0;
            decimal mtmAdjtAmtPortfolioBalancingEod = 0;

            var mapBasis = CalcInvestmentBondModel.MapDayCountBasis(model.DayCountBasis.Value);

            if (model.ValueDate != null && model.MaturityDate != null && model.Interval != null)
            {
                lastCouponDate = CouponDates.COUPPCDCalc(model.ValueDate.Value, model.MaturityDate.Value, 
                    (int)model.Interval.Value);
                nextCouponDate = CouponDates.COUPNCDCalc(model.ValueDate.Value, model.MaturityDate.Value,
                    (int)model.Interval.Value);
            }
            if (model.ValueDate != null && model.MaturityDate != null && model.CleanPrice != null && model.CouponRate != null && model.Interval != null)
            {
                yieldRate = BondsCalculator.YieldRate(model.CleanPrice.Value, model.CouponRate.Value,
                    model.ValueDate.Value, model.MaturityDate.Value,
                    (int)model.Interval.Value, mapBasis);
            }
            if (model.ValueDate != null && model.MaturityDate != null && model.CouponRate != null && model.Interval != null)
            {
                var perCouponRate  = model.CouponRate.Value / 100;
                accruedInterest = BondsCalculator.AccruedInterestCalc(model.ValueDate.Value, model.MaturityDate.Value,
                    perCouponRate, (int)model.Interval.Value, mapBasis);
            }
            if (model.ValueDate != null && model.MaturityDate != null && model.CleanPrice != null && model.CouponRate != null && model.Interval != null)
            {
                var perCouponRate = model.CouponRate.Value / 100;
                dirtyPrice = BondsCalculator.CalcDirtyPrice(model.CleanPrice.Value, perCouponRate, 
                    model.ValueDate.Value, model.MaturityDate.Value, 
                    (int)model.Interval.Value, mapBasis);
            }
            if (model.ValueDate != null && model.MaturityDate != null && model.CouponRate != null && model.Interval != null)
            {
                bondConsideration = BondsCalculator.CalcBondsTotalConsideration(model.FaceValue, model.CleanPrice.Value, 
                    model.CouponRate.Value, model.ValueDate.Value, 
                    model.MaturityDate.Value, (int)model.Interval.Value, mapBasis);
            }
            if (model.CouponRate != null && model.FaceValue != 0 && model.ValueDate != null && model.MaturityDate != null)
            {
                couponReceivable = BondsCalculator.CouponReceivableCalc(model.FaceValue, model.ValueDate.Value, 
                    model.MaturityDate.Value, model.CouponRate.Value, 
                    (int)model.Interval.Value, mapBasis);
            }
            if (model.CleanPrice != null && model.FaceValue != null)
            {
                discountPremiumAmount = BondsCalculator.DiscountOrPremiumAmount(model.FaceValue, model.CleanPrice.Value);
            }
            if (model.CurrrentDiscountPremiumAmount != null && model.ValueDate != null && model.MaturityDate != null)
            {
                discountPremiumAmountEod = BondsCalculator.DiscountOrPremiumAmountEod(model.CurrrentDiscountPremiumAmount.Value,
                    model.MaturityDate.Value, model.ValueDate.Value);
            }
            if (model.CurrrentDiscountPremiumAmount != null && model.CurrentFaceValuePostition != null && model.FaceValue != null)
            {
                discountPremiumAmountShortBuyLongSale = BondsCalculator.DiscountOrPremiumAmountShortBuyLongSale(model.CurrentFaceValuePostition.Value, 
                    model.CurrrentDiscountPremiumAmount.Value, model.FaceValue);
            }
            if (model.CurrrentDiscountPremiumAmount != null && model.CurrentFaceValuePostition != null && 
                model.FaceValue != null && model.CleanPrice != null && model.CurrentMtmAdjustmentAmount != null )
            {
                mtmAdjtAmtPortfolioBalancingEod = BondsCalculator.MtmAdjtAmtPortfolioBalancingEod(model.FaceValue, model.CleanPrice.Value, model.CurrentFaceValuePostition.Value, 
                    model.CurrrentDiscountPremiumAmount.Value, model.CurrentMtmAdjustmentAmount.Value);
            }
            if (model.FaceValue != null && model.CurrentFaceValuePostition != null && model.CurrentMtmAdjustmentAmount != null)
            {
                mtmAdjtAmtLongSaleShortBuy = BondsCalculator.MtmAdjtAmtLongSaleShortBuy(model.FaceValue, model.CurrentFaceValuePostition.Value,
                    model.CurrentMtmAdjustmentAmount.Value);
            }
            if (model.NewConsideration != null && model.PrevConsideration != null)
            {
                mtmAdjtAmtLongBuy = BondsCalculator.MtmAdjtAmtLongBuy(model.NewConsideration.Value, model.PrevConsideration.Value);
            }
            var result = new CalcInvestmentBondResponse
            {
                AccruedInterest = Math.Round(accruedInterest, 2),
                YieldRate = Math.Round((yieldRate * 100), 2),
                LastCouponDate = lastCouponDate,
                NextCouponDate = nextCouponDate,
                DirtyPrice = Math.Round(dirtyPrice, 2),
                BondConsideration = bondConsideration,
                CouponReceivable = couponReceivable,
                DiscountPremiumAmount = Math.Round(discountPremiumAmount, 2),
                DiscountPremiumAmountEod = Math.Round(discountPremiumAmountEod, 2),
                DiscountPremiumAmountShortBuyLongSale = Math.Round(discountPremiumAmountShortBuyLongSale, 2),
                MtmAdjtAmtLongBuy = Math.Round(mtmAdjtAmtLongBuy, 2),
                MtmAdjtAmtLongSaleShortBuy = Math.Round(mtmAdjtAmtLongSaleShortBuy, 2),
                MtmAdjtAmtPortfolioBalancingEod = Math.Round(mtmAdjtAmtPortfolioBalancingEod, 2)
            };
            return new AppResponse<CalcInvestmentBondResponse>(result, "Success");
        }
    }
}
