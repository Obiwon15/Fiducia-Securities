using Excel.FinancialFunctions;

namespace Securities.Functions.Features.Bonds
{
    public class BondsCalculator
    {
        public static decimal AccruedInterestCalc(DateOnly valueDate, DateOnly maturityDate, decimal rate, int frequency, int basis)
        {
            var nextCouponDate = CouponDates.COUPNCDCalc(valueDate, maturityDate, frequency, basis);
            var lastCouponDate = CouponDates.COUPPCDCalc(valueDate, maturityDate, frequency, basis);

            try
            {
                var accruedInterest = Financial.AccrInt(lastCouponDate.ToDateTime(TimeOnly.MinValue), nextCouponDate.ToDateTime(TimeOnly.MinValue), valueDate.ToDateTime(TimeOnly.MinValue), (double)rate, 100, (Frequency)frequency, (DayCountBasis)basis);
                return (decimal)accruedInterest;
            }
            catch (Exception ex)
            {
                var exe = ex;
                return 0;
            }
           
        }

        public static decimal YieldRate(decimal cleanPrice, decimal couponRate, DateOnly valueDate, DateOnly maturityDate, int interval, int countBasis = 1)
        {
            decimal? yieldRate = 0;
            if (maturityDate > valueDate)
            {
                couponRate = couponRate / 100;
                yieldRate = (decimal)Financial.Yield(valueDate.ToDateTime(TimeOnly.MinValue), maturityDate.ToDateTime(TimeOnly.MinValue), 
                    (double)couponRate, (double)cleanPrice, 100, (Frequency)interval, (DayCountBasis)countBasis);
            }
            return yieldRate.Value;
        }

        public static decimal CalcDirtyPrice(decimal cleanPrice, decimal couponRate, DateOnly valueDate, DateOnly maturityDate, int interval, int countBasis = 1)
        {
            decimal? dirtyPrice = 0;
            if (maturityDate > valueDate)
            {
                var accruedInterest = AccruedInterestCalc(valueDate, maturityDate, couponRate, interval, countBasis);
                dirtyPrice = cleanPrice + accruedInterest;
            }
            return dirtyPrice.Value;
        }

        public static decimal CalcBondsTotalConsideration(decimal faceValue, decimal cleanPrice, decimal couponRate, DateOnly valueDate, DateOnly maturityDate, int interval, int countBasis = 1)
        {
            couponRate = couponRate / 100;
            var dirtyPrice = CalcDirtyPrice(cleanPrice, couponRate, valueDate, maturityDate, interval, countBasis);
            var totalConsideration = faceValue * (dirtyPrice / 100);
            return Math.Round(totalConsideration, 2);
        }

        public static decimal CouponReceivableCalc(decimal faceValue, DateOnly valueDate, DateOnly maturityDate, decimal couponRate, int interval, int countBasis = 1)
        {
            couponRate = couponRate / 100;
            var accruedInterest = AccruedInterestCalc(valueDate, maturityDate, couponRate, interval, countBasis);
            var percentAccruedInt = accruedInterest / 100;

            var result = percentAccruedInt * faceValue;
            return Math.Round(result,2);
        }

        [Obsolete("Use CalculatePremiumAndDiscount instead. This method returns a single value " +
          "which doesn't properly separate premium from discount per accounting standards.")]
        public static decimal DiscountOrPremiumAmount(decimal faceValue, decimal cleanPrice)
        {
            var discountOrPremiumAmount = faceValue * ((100 - cleanPrice) / 100);
            return discountOrPremiumAmount;
        }

        public static (decimal Premium, decimal Discount) CalculatePremiumAndDiscount(decimal faceValue, decimal cleanPrice)
        {
            decimal premium = 0;
            decimal discount = 0;

            decimal cleanValue = faceValue * (cleanPrice / 100m);

            if (cleanPrice > 100m)
            {
                premium = cleanValue - faceValue;
            }
            else if (cleanPrice < 100m)
            {
                discount = faceValue - cleanValue;
            }

            return (Math.Round(premium, 2), Math.Round(discount, 2));
        }

        public static decimal CalculateCleanValue(decimal faceValue, decimal cleanPrice)
        {
            return Math.Round(faceValue * (cleanPrice / 100m), 2);
        }

        public static decimal DiscountOrPremiumAmountEod(decimal currentDiscountAmount, DateOnly maturityDate, DateOnly valueDate)
        {
            var discountOrPremiumAmount = currentDiscountAmount / (maturityDate.ToDateTime(TimeOnly.MinValue) - valueDate.ToDateTime(TimeOnly.MinValue)).Days;
            return discountOrPremiumAmount;
        }

        public static decimal DiscountOrPremiumAmountShortBuyLongSale(decimal currentFaceValuePostition, decimal currentDiscountAmount, decimal faceValueAmount)
        {
            var discountOrPremiumAmount = (faceValueAmount / currentFaceValuePostition) * currentDiscountAmount;
            return discountOrPremiumAmount;
        }

        public static decimal MtmAdjtAmtLongBuy(decimal newConsideration, decimal prevConsideration)
        {
            var mtmAdjustmentAmount = (newConsideration - prevConsideration);
            return mtmAdjustmentAmount;
        }

        public static decimal MtmAdjtAmtLongSaleShortBuy(decimal faceValueAmount, decimal currentFaceValuePostition, decimal currentMtmAdjustmentAmount)
        {
            var mtmAdjustmentAmount = (faceValueAmount / currentFaceValuePostition) * currentMtmAdjustmentAmount;
            return mtmAdjustmentAmount;
        }

        public static decimal MtmAdjtAmtPortfolioBalancingEod(decimal faceValueAmount, decimal newPrice, 
            decimal currentFaceValuePostition, decimal currentDiscountAmount, decimal currentMtmAdjustmentAmount)
        {
            var x = (currentFaceValuePostition + currentDiscountAmount + currentMtmAdjustmentAmount);
            var y = ((newPrice * faceValueAmount) / 100);
            var mtmAdjustmentAmount = - (x + y);
            return mtmAdjustmentAmount;
        }
    }
}
