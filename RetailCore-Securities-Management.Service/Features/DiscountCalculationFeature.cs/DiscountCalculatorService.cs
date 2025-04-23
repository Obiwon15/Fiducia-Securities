using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model;
using RetailCore_Securities_Management.Service.Features.DiscountCalculationFeature.cs.Models;
using Securities.Functions.Features.Bonds;
using Securities.Functions.Features.Discounts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.DiscountCalculationFeature.cs
{
    public class DiscountCalculatorService : IDiscountCalculatorService
    {
        public AppResponse<DiscountCalcPNResponse> All_PN_Calculation(DiscountCalcPNModel model)
        {
            decimal price = 0;
            decimal discountValue = 0;
            decimal trueYield = 0;
            //decimal totalConsideration = 0;

            if (model.ValueDate != null && model.MaturityDate != null && model.DiscountRate != null && model.Basis != null)
            {
                price = DiscountsCalculator.Price_PN(model.ValueDate, model.MaturityDate, model.DiscountRate, model.Basis);
            }

            if (model.ValueDate != null && model.MaturityDate != null && model.DiscountRate != null && model.Basis != null && model.FaceValue != null)
            {
                discountValue = DiscountsCalculator.Discount_Value_PN(model.FaceValue.Value, model.ValueDate, model.MaturityDate, model.DiscountRate, model.Basis);
            }

            if (model.ValueDate != null && model.MaturityDate != null && model.DiscountRate != null && model.Basis != null)
            {
                trueYield = DiscountsCalculator.True_Yield_PN(model.ValueDate, model.MaturityDate, model.DiscountRate, model.Basis);
            }

            //if (model.ValueDate != null && model.MaturityDate != null && model.DiscountRate != null && model.FaceValue != null)
            //{
            //    totalConsideration = DiscountsCalculator.CalculateCo(model.FaceValue.Value, model.DiscountRate, model.ValueDate, model.MaturityDate);
            //}

            var result = new DiscountCalcPNResponse
            {
                Price = Math.Round(price, 4),
                DiscountValue = Math.Round(discountValue, 4),
                TrueYield = Math.Round(trueYield, 4),
                TrueYieldPercent = Math.Round(trueYield * 100, 4),
                TotalConsideration = Math.Round(discountValue, 4),
            };
            return new AppResponse<DiscountCalcPNResponse>(result, "Success");
        }

        public AppResponse<DiscountCalcNTBResponse> All_NTB_Calculation(DiscountCalcNTBModel model)
        {
            decimal price = 0;
            decimal lcyAmount = 0;
            //decimal totalConsideration = 0;

            if (model.ValueDate != null && model.MaturityDate != null && model.DiscountRate != null && model.Basis != null)
            {
                price = DiscountsCalculator.Price_NTB(model.ValueDate, model.MaturityDate, model.DiscountRate, model.Basis);
            }

            if (model.ValueDate != null && model.MaturityDate != null && model.DiscountRate != null && model.Basis != null && model.FaceValue != null)
            {
                lcyAmount = DiscountsCalculator.Lcy_Amount_NTB(model.FaceValue.Value, model.ValueDate, model.MaturityDate, model.DiscountRate, model.Basis);
            }

            //if (model.ValueDate != null && model.MaturityDate != null && model.DiscountRate != null && model.FaceValue != null)
            //{
            //    totalConsideration = DiscountsCalculator.CalculateCo(model.FaceValue.Value, model.DiscountRate, model.ValueDate, model.MaturityDate);
            //}

            var result = new DiscountCalcNTBResponse
            {
                Price = Math.Round(price, 4),
                LcyAmount = Math.Round(lcyAmount, 4),
                TotalConsideration = Math.Round(lcyAmount, 4),
            };
            return new AppResponse<DiscountCalcNTBResponse>(result, "Success");
        }

        public AppResponse<DiscountCalcResponse> AllTreasuryBillCalculation(DiscountCalcModel model)
        {
            decimal price = 0;
            decimal lcyAmount = 0;
            decimal discountValue = 0;
            decimal trueYield = 0;

            if (model.DiscountInstrumentType == DiscountInstrubmentType.NIGPN)
            {
                if (model.ValueDate != null && model.MaturityDate != null && model.DiscountRate != null && model.Basis != null)
                {
                    price = DiscountsCalculator.Price_PN(model.ValueDate, model.MaturityDate, model.DiscountRate, model.Basis);
                }

                if (model.ValueDate != null && model.MaturityDate != null && model.DiscountRate != null && model.Basis != null && model.FaceValue != null)
                {
                    discountValue = DiscountsCalculator.Discount_Value_PN(model.FaceValue.Value, model.ValueDate, model.MaturityDate, model.DiscountRate, model.Basis);
                }

                if (model.ValueDate != null && model.MaturityDate != null && model.DiscountRate != null && model.Basis != null)
                {
                    trueYield = DiscountsCalculator.True_Yield_PN(model.ValueDate, model.MaturityDate, model.DiscountRate, model.Basis);
                }

                var resultPN = new DiscountCalcResponse
                {
                    Price = Math.Round(price, 4),
                    DiscountValue = Math.Round(discountValue, 4),
                    TrueYield = Math.Round(trueYield, 4),
                    TotalConsideration = Math.Round(discountValue, 4),
                    YieldRate = Math.Round(trueYield * 100, 4),
                };
                return new AppResponse<DiscountCalcResponse>(resultPN, "Success");
            }

            if (model.ValueDate != null && model.MaturityDate != null && model.DiscountRate != null && model.Basis != null)
            {
                price = DiscountsCalculator.Price_NTB(model.ValueDate, model.MaturityDate, model.DiscountRate, model.Basis);
            }

            if (model.ValueDate != null && model.MaturityDate != null && model.DiscountRate != null && model.Basis != null && model.FaceValue != null)
            {
                lcyAmount = DiscountsCalculator.Lcy_Amount_NTB(model.FaceValue.Value, model.ValueDate, model.MaturityDate, model.DiscountRate, model.Basis);
            }

            if (model.ValueDate != null && model.MaturityDate != null && model.DiscountRate != null && model.Basis != null)
            {
                trueYield = DiscountsCalculator.True_Yield_PN(model.ValueDate, model.MaturityDate, model.DiscountRate, model.Basis);
            }

            var result = new DiscountCalcResponse
            {
                Price = Math.Round(price, 4),
                DiscountValue = Math.Round(lcyAmount, 4),
                TrueYield = Math.Round(trueYield, 4),
                YieldRate = Math.Round(trueYield * 100, 4),
                TotalConsideration = Math.Round(lcyAmount, 4),
            };
            return new AppResponse<DiscountCalcResponse>(result, "Success");
        }
    }
}
