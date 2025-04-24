using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Securities.Functions.Features.Discounts
{
    public partial class DiscountsCalculator
    {
        public static decimal CalculateDiscountPremium_LongBuy(decimal dirtyPrice, decimal faceValue)
        {
            return (100 - dirtyPrice) / 100 * faceValue;
        }

        public static decimal CalculateDiscountPremium_SOD(decimal sodConsideration, decimal eodConsideration)
        {
            return sodConsideration - eodConsideration;
        }

        public static decimal CalculateDiscountPremium_LongSale(decimal faceValue, decimal totalPosition, decimal discountPremiumPrev)
        {
            return faceValue / totalPosition * discountPremiumPrev;
        }

        public static decimal CalculateDiscountPremium_OverSell(decimal discountPremiumPrev, decimal dirtyPrice, decimal faceValue)
        {
            return discountPremiumPrev - ((100 - dirtyPrice) / 100 * faceValue);
        }

        public static decimal CalculateDiscountPremium_ShortSale(decimal dirtyPrice, decimal faceValue)
        {
            return (dirtyPrice - 100) / 100 * faceValue;
        }

        public static decimal CalculateMtmAdjustmentAmt_EOD(decimal dirtyPrice, decimal prevDirtyPrice, decimal faceValue)
        {
            return (dirtyPrice - prevDirtyPrice) / 100 * faceValue;
        }

        public static decimal CalculateMtmAdjustmentAmt_LongSale(decimal faceValue, decimal totalPosition, decimal prevMtmAmt)
        {
            return faceValue / totalPosition * prevMtmAmt;
        }

        public static decimal CalculateMtmAdjustmentAmt_LongSaleEOD(decimal dirtyPrice, decimal faceValue, decimal dirtyPricePrev, decimal faceValuePrev)
        {
            return ((dirtyPrice / 100) * faceValue) - ((dirtyPricePrev / 100) * faceValuePrev);
        }
    }
}
}
