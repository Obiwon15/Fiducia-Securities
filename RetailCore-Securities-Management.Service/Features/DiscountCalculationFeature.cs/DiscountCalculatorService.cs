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
        public AppResponse<DiscountCalcPNResponse> All_PN_Calculation(DiscountCalcPNModel model, bool isSysytem = false)
        {
            var result = new DiscountCalcPNResponse();
            decimal price = 0;
            decimal discountValue = 0;
            decimal trueYield = 0;
            decimal totalConsideration = 0;

            if (model.ValueDate != null && model.MaturityDate != null && model.DiscountRate != null && model.Basis != null)
            {
                price = DiscountsCalculator.Price_PN(model.ValueDate, model.MaturityDate, model.DiscountRate, model.Basis);
            }

            if (model.ValueDate != null && model.MaturityDate != null && model.DiscountRate != null && model.Basis != null && model.FaceValue != null)
            {
                totalConsideration = DiscountsCalculator.Discount_Value_PN(model.FaceValue.Value, model.ValueDate, model.MaturityDate, model.DiscountRate, model.Basis);
            }

            if (model.ValueDate != null && model.MaturityDate != null && model.DiscountRate != null && model.Basis != null)
            {
                trueYield = DiscountsCalculator.True_Yield_PN(model.ValueDate, model.MaturityDate, model.DiscountRate, model.Basis);
            }

            discountValue = model.FaceValue.Value - totalConsideration;

            //if (model.ValueDate != null && model.MaturityDate != null && model.DiscountRate != null && model.FaceValue != null)
            //{
            //    totalConsideration = DiscountsCalculator.CalculateCo(model.FaceValue.Value, model.DiscountRate, model.ValueDate, model.MaturityDate);
            //}

            if (isSysytem)
            {
                result = new DiscountCalcPNResponse
                {
                    Price = Math.Round(price, 4),
                    DiscountValue = Math.Round(discountValue, 4),
                    TrueYield = Math.Round(trueYield, 4),
                    TrueYieldPercent = Math.Round(trueYield * 100, 4),
                    TotalConsideration = Math.Round(totalConsideration, 4),
                };
            }
            else
            {
                result = new DiscountCalcPNResponse
                {
                    Price = price,
                    DiscountValue = discountValue,
                    TrueYield = trueYield,
                    TrueYieldPercent = trueYield * 100,
                    TotalConsideration = totalConsideration,
                };
            }
               
            return new AppResponse<DiscountCalcPNResponse>(result, "Success");
        }

        public AppResponse<DiscountCalcNTBResponse> All_NTB_Calculation(DiscountCalcNTBModel model, bool isSystem = false)
        {
            var result = new DiscountCalcNTBResponse();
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

            if (isSystem == false)
            {
                result = new DiscountCalcNTBResponse
                {
                    Price = Math.Round(price, 4),
                    LcyAmount = Math.Round(lcyAmount, 4),
                    TotalConsideration = Math.Round(lcyAmount, 4),
                };
            }
            else
            {
                result = new DiscountCalcNTBResponse
                {
                    Price = price,
                    LcyAmount = lcyAmount,
                    TotalConsideration = lcyAmount,
                };
            }

                return new AppResponse<DiscountCalcNTBResponse>(result, "Success");
        }

        public AppResponse<DiscountCalcResponse> AllTreasuryBillCalculation(DiscountCalcModel model, bool isSystem = false)
        {
            var resultPN = new DiscountCalcResponse();
            var result = new DiscountCalcResponse();

            decimal price = 0;
            decimal lcyAmount = 0;
            decimal discountValue = 0;
            decimal trueYield = 0;
            decimal discountPremium_LongBuy = 0;
            decimal discountPremium_SOD = 0;
            decimal discountPremium_LongSale = 0;
            decimal discountPremium_OverSell = 0;
            decimal discountPremium_ShortSale = 0;
            decimal MtmAdjustmentAmt_EOD = 0;
            decimal MtmAdjustmentAmt_LongSale = 0;
            decimal MtmAdjustmentAmt_LongSaleEOD = 0;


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

                #region Discount Premium Calculation
                if (model.FaceValue != null && price != 0)
                {
                    discountPremium_LongBuy = DiscountsCalculator.CalculateDiscountPremium_LongBuy(price, model.FaceValue.Value);
                }

                if (model.SodConsideration != null && model.EodConsideration != 0)
                {
                    discountPremium_SOD = DiscountsCalculator.CalculateDiscountPremium_SOD(model.SodConsideration.Value, model.EodConsideration.Value);
                }

                if (model.FaceValue != null && model.TotalPosition != null && model.DiscountPremiumPrev != null)
                {
                    discountPremium_LongSale = DiscountsCalculator.CalculateDiscountPremium_LongSale(model.FaceValue.Value, model.TotalPosition.Value, model.DiscountPremiumPrev.Value);
                }

                if (model.DiscountPremiumPrev != null && price != 0 && model.FaceValue != null)
                {
                    discountPremium_OverSell = DiscountsCalculator.CalculateDiscountPremium_OverSell(model.DiscountPremiumPrev.Value, price, model.FaceValue.Value);
                }

                if (price != 0 && model.FaceValue != null)
                {
                    discountPremium_ShortSale = DiscountsCalculator.CalculateDiscountPremium_ShortSale(price, model.FaceValue.Value);
                }
                #endregion

                #region Mtm Adjustment Calculation
                if (price != 0 && model.PrevPrice != null && model.FaceValue != null)
                {
                    MtmAdjustmentAmt_EOD = DiscountsCalculator.CalculateMtmAdjustmentAmt_EOD(price, model.PrevPrice.Value, model.FaceValue.Value);
                }

                if (model.TotalPosition != null && model.FaceValue != null && model.PrevMtmAmount != null)
                {
                    MtmAdjustmentAmt_LongSale = DiscountsCalculator.CalculateMtmAdjustmentAmt_LongSale(model.FaceValue.Value, model.TotalPosition.Value, model.PrevMtmAmount.Value);
                }

                if (price != 0 && model.FaceValue != null && model.PrevPrice != null && model.PrevFaceValue != null)
                {
                    MtmAdjustmentAmt_LongSaleEOD = DiscountsCalculator.CalculateMtmAdjustmentAmt_LongSaleEOD(price, model.FaceValue.Value, model.PrevPrice.Value, model.PrevFaceValue.Value);
                }
                #endregion

                if (isSystem == false)
                {
                    resultPN = new DiscountCalcResponse
                    {
                        Price = Math.Round(price, 4),
                        DiscountValue = Math.Round(discountValue, 4),
                        TrueYield = Math.Round(trueYield, 4),
                        TotalConsideration = Math.Round(discountValue, 4),
                        YieldRate = Math.Round(trueYield * 100, 4),
                        DiscountPremium_LongBuy = Math.Round(discountPremium_LongBuy, 4),
                        DiscountPremium_SOD = Math.Round(discountPremium_SOD, 4),
                        DiscountPremium_LongSale = Math.Round(discountPremium_LongSale, 4),
                        DiscountPremium_OverSell = Math.Round(discountPremium_OverSell, 4),
                        DiscountPremium_ShortSale = Math.Round(discountPremium_ShortSale, 4),
                        MtmAdjtAmt_PortfolioBalancingEod = Math.Round(MtmAdjustmentAmt_EOD, 4),
                        MtmAdjtAmt_LongSale = Math.Round(MtmAdjustmentAmt_LongSale, 4),
                        MtmAdjtAmt_LongSaleEOD = Math.Round(MtmAdjustmentAmt_LongSaleEOD, 4),
                    };
                }

                else
                {
                    resultPN = new DiscountCalcResponse
                    {
                        Price = price,
                        DiscountValue = discountValue,
                        TrueYield = trueYield,
                        TotalConsideration = discountValue,
                        YieldRate = trueYield * 100,
                        DiscountPremium_LongBuy = discountPremium_LongBuy,
                        DiscountPremium_SOD = discountPremium_SOD,
                        DiscountPremium_LongSale = discountPremium_LongSale,
                        DiscountPremium_OverSell = discountPremium_OverSell,
                        DiscountPremium_ShortSale = discountPremium_ShortSale,
                        MtmAdjtAmt_PortfolioBalancingEod = MtmAdjustmentAmt_EOD,
                        MtmAdjtAmt_LongSale = MtmAdjustmentAmt_LongSale,
                        MtmAdjtAmt_LongSaleEOD = MtmAdjustmentAmt_LongSaleEOD,
                    };
                }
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

            #region Discount Premium Calculation
            if (model.FaceValue != null && price != 0)
            {
                discountPremium_LongBuy = DiscountsCalculator.CalculateDiscountPremium_LongBuy(price, model.FaceValue.Value);
            }

            if (model.SodConsideration != null && model.EodConsideration != 0)
            {
                discountPremium_SOD = DiscountsCalculator.CalculateDiscountPremium_SOD(model.SodConsideration.Value, model.EodConsideration.Value);
            }

            if (model.FaceValue != null && model.TotalPosition != null && model.DiscountPremiumPrev != null)
            {
                discountPremium_LongSale = DiscountsCalculator.CalculateDiscountPremium_LongSale(model.FaceValue.Value, model.TotalPosition.Value, model.DiscountPremiumPrev.Value);
            }

            if (model.DiscountPremiumPrev != null && price != 0 && model.FaceValue != null)
            {
                discountPremium_OverSell = DiscountsCalculator.CalculateDiscountPremium_OverSell(model.DiscountPremiumPrev.Value, price, model.FaceValue.Value);
            }

            if (price != 0 && model.FaceValue != null)
            {
                discountPremium_OverSell = DiscountsCalculator.CalculateDiscountPremium_ShortSale(price, model.FaceValue.Value);
            }
            #endregion

            #region Mtm Adjustment Calculation
            if (price != 0 && model.PrevPrice != null && model.FaceValue != null)
            {
                MtmAdjustmentAmt_EOD = DiscountsCalculator.CalculateMtmAdjustmentAmt_EOD(price, model.PrevPrice.Value, model.FaceValue.Value);
            }

            if (model.TotalPosition != null && model.FaceValue != null && model.PrevMtmAmount != null)
            {
                MtmAdjustmentAmt_LongSale = DiscountsCalculator.CalculateMtmAdjustmentAmt_LongSale(model.FaceValue.Value, model.TotalPosition.Value, model.PrevMtmAmount.Value);
            }

            if (price != 0 && model.FaceValue != null && model.PrevPrice != null && model.PrevFaceValue != null)
            {
                MtmAdjustmentAmt_LongSaleEOD = DiscountsCalculator.CalculateMtmAdjustmentAmt_LongSaleEOD(price, model.FaceValue.Value, model.PrevPrice.Value, model.PrevFaceValue.Value);
            }
            #endregion

            if (isSystem == false)
            {
                result = new DiscountCalcResponse
                {
                    Price = Math.Round(price, 4),
                    DiscountValue = Math.Round(lcyAmount, 4),
                    TrueYield = Math.Round(trueYield, 4),
                    YieldRate = Math.Round(trueYield * 100, 4),
                    TotalConsideration = Math.Round(lcyAmount, 4),
                    DiscountPremium_LongBuy = Math.Round(discountPremium_LongBuy, 4),
                    DiscountPremium_SOD = Math.Round(discountPremium_SOD, 4),
                    DiscountPremium_LongSale = Math.Round(discountPremium_LongSale, 4),
                    DiscountPremium_OverSell = Math.Round(discountPremium_OverSell, 4),
                    DiscountPremium_ShortSale = Math.Round(discountPremium_ShortSale, 4),
                    MtmAdjtAmt_PortfolioBalancingEod = Math.Round(MtmAdjustmentAmt_EOD, 4),
                    MtmAdjtAmt_LongSale = Math.Round(MtmAdjustmentAmt_LongSale, 4),
                    MtmAdjtAmt_LongSaleEOD = Math.Round(MtmAdjustmentAmt_LongSaleEOD, 4),
                };
            }
            else
            {
                result = new DiscountCalcResponse
                {
                    Price = price,
                    DiscountValue = lcyAmount,
                    TrueYield = trueYield,
                    YieldRate = trueYield * 100,
                    TotalConsideration = lcyAmount,
                    DiscountPremium_LongBuy = discountPremium_LongBuy,
                    DiscountPremium_SOD = discountPremium_SOD,
                    DiscountPremium_LongSale = discountPremium_LongSale,
                    DiscountPremium_OverSell = discountPremium_OverSell,
                    DiscountPremium_ShortSale = discountPremium_ShortSale,
                    MtmAdjtAmt_PortfolioBalancingEod = MtmAdjustmentAmt_EOD,
                    MtmAdjtAmt_LongSale = MtmAdjustmentAmt_LongSale,
                    MtmAdjtAmt_LongSaleEOD = MtmAdjustmentAmt_LongSaleEOD,
                };
            }

                return new AppResponse<DiscountCalcResponse>(result, "Success");
        }
    }
}
