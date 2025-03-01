using Excel.FinancialFunctions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Securities.Functions.Features.Bonds
{
    public class BondsCalculator
    {
        public static decimal AccruedInterestCalc(DateTime valueDate, DateTime maturityDate, decimal rate, int frequency, int basis)
        {
            var nextCouponDate = CouponDates.COUPNCDCalc(valueDate, maturityDate, frequency);
            var lastCouponDate = CouponDates.COUPPCDCalc(valueDate, maturityDate, frequency);

            var accruedInterest = Financial.AccrInt(lastCouponDate, nextCouponDate, valueDate, (double)rate, 100, (Frequency)frequency, (DayCountBasis)basis);
            return (decimal)accruedInterest;
        }

        public static decimal YieldRate(decimal cleanPrice, decimal couponRate, DateTime valueDate, DateTime maturityDate, int interval)
        {
            decimal? yieldRate = 0;
            if (maturityDate > valueDate)
            {
                couponRate = couponRate / 100;
                var accruedInterest = Financial.Yield(valueDate, maturityDate, (double)couponRate, (double)cleanPrice, 100, (Frequency)interval, 1);
            }
            return yieldRate.Value;
        }

        public static decimal CalcDirtyPrice(decimal cleanPrice, decimal couponRate, DateTime valueDate, DateTime maturityDate, int interval)
        {
            decimal? dirtyPrice = 0;
            if (maturityDate > valueDate)
            {
                couponRate = couponRate / 100;
                var accruedInterest = AccruedInterestCalc(valueDate, maturityDate, couponRate, interval, 1);
                dirtyPrice = cleanPrice + accruedInterest;
            }
            return dirtyPrice.Value;
        }

        public static decimal CalcBondsTotalConsideration(decimal faceValue, decimal cleanPrice, decimal couponRate, DateTime valueDate, DateTime maturityDate, int interval)
        {
            valueDate = valueDate.Date;
            maturityDate = maturityDate.Date;

            couponRate = couponRate / 100;
            var dirtyPrice = CalcDirtyPrice(cleanPrice, couponRate, valueDate, maturityDate, interval);
            var totalConsideration = faceValue * (dirtyPrice / 100);
            return Math.Round(totalConsideration, 2);
        }

        public static decimal CouponReceivableCalc(decimal faceValue, DateTime valueDate, DateTime maturityDate, decimal couponRate, int interval)
        {
            valueDate = valueDate.Date;
            maturityDate = maturityDate.Date;

            couponRate = couponRate / 100;
            var accruedInterest = AccruedInterestCalc(valueDate, maturityDate, couponRate, interval, 1);
            var percentAccruedInt = accruedInterest / 100;

            var result = percentAccruedInt * faceValue;
            return Math.Round(result,2);
        }
    }
}
