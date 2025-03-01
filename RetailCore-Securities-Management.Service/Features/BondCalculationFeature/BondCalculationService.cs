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

        public Task<AppResponse<CalcInvestmentBondResponse>> AllBondCalc(CalcInvestmentBondModel model)
        {
            DateTime? lastCouponDate = null;
            DateTime? nextCouponDate = null;
            decimal accruedInterest = 0;
            decimal dirtyPrice = 0;
            decimal bondConsideration = 0;
            decimal couponReceivable = 0;

            if (model.ValueDate != null && model.MaturityDate != null && model.Interval != null)
            {
                lastCouponDate = CouponDates.COUPPCDCalc(model.ValueDate.Value, model.MaturityDate.Value, 
                    (int)model.Interval.Value);
                nextCouponDate = CouponDates.COUPNCDCalc(model.ValueDate.Value, model.MaturityDate.Value,
                    (int)model.Interval.Value);
            }
            if (model.ValueDate != null && model.MaturityDate != null && model.CouponRate != null && model.Interval != null)
            {
                accruedInterest = BondsCalculator.AccruedInterestCalc(model.ValueDate.Value, model.MaturityDate.Value, 
                    model.CouponRate.Value, (int)model.Interval.Value, 1);
            }
            if (model.ValueDate != null && model.MaturityDate != null && model.CouponRate != null && model.Interval != null)
            {
                accruedInterest = BondsCalculator.CalcBondsTotalConsideration(model.FaceValue, model.CleanPrice.Value, 
                    model.CouponRate.Value, model.ValueDate.Value, 
                    model.MaturityDate.Value, (int)model.Interval.Value);
            }
            if (model.CouponRate != null && model.FaceValue != 0 && model.ValueDate != null && model.MaturityDate != null)
            {
                couponReceivable = BondsCalculator.CouponReceivableCalc(model.FaceValue, model.ValueDate.Value, 
                    model.MaturityDate.Value, model.CouponRate.Value, 
                    (int)model.Interval.Value);
            }
            var result = new CalcInvestmentBondResponse
            {
                AccruedInterest = Math.Round(accruedInterest, 2),
                LastCouponDate = lastCouponDate,
                NextCouponDate = nextCouponDate,
                DirtyPrice = dirtyPrice,
                BondConsideration = bondConsideration,
                CouponReceivable = couponReceivable
            };
            return Ok(new AppResponse<CalcInvestmentBondResponse>(result));
        }
    }
}
