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
            decimal? price = null;
            decimal? discountValue = null;
            decimal? trueYield = null;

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

            var result = new DiscountCalcPNResponse
            {
                Price = price,
                DiscountValue = discountValue,
                TrueYield = trueYield
            };
            return new AppResponse<DiscountCalcPNResponse>(result, "Success");
        }

        public AppResponse<DiscountCalcNTBResponse> All_NTB_Calculation(DiscountCalcNTBModel model)
        {
            decimal? price = null;
            decimal? lcyAmount = null;

            if (model.ValueDate != null && model.MaturityDate != null && model.DiscountRate != null && model.Basis != null)
            {
                price = DiscountsCalculator.Price_NTB(model.ValueDate, model.MaturityDate, model.DiscountRate, model.Basis);
            }

            if (model.ValueDate != null && model.MaturityDate != null && model.DiscountRate != null && model.Basis != null && model.FaceValue != null)
            {
                lcyAmount = DiscountsCalculator.Lcy_Amount_NTB(model.FaceValue.Value, model.ValueDate, model.MaturityDate, model.DiscountRate, model.Basis);
            }

            var result = new DiscountCalcNTBResponse
            {
                Price = price,
                LcyAmount = lcyAmount,
            };
            return new AppResponse<DiscountCalcNTBResponse>(result, "Success");
        }
    }
}
