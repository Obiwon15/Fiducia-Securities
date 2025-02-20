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
        public static decimal AccruedInterestCalc(DateTime valueDate, DateTime maturityDate, double rate, int frequency, int basis)
        {
            var accruedInterest = Financial.AccrInt(valueDate, maturityDate, valueDate, rate, 100, (Frequency)frequency, (DayCountBasis)basis);
            return (decimal)accruedInterest;
        }

        private static decimal CalcDirtyPrice(decimal cleanPrice, decimal couponRate, DateTime valueDate, DateTime maturityDate, int interval)
        {
            decimal? dirtyPrice = 0;
            if (maturityDate > valueDate)
            {
                var nextCouponDate = CouponDates.COUPNCDCalc(valueDate, maturityDate, interval);
                var lastCouponDate = CouponDates.COUPPCDCalc(valueDate, maturityDate, interval);

                var accruedInterest = AccruedInterestCalc(valueDate, maturityDate, (double)couponRate, interval, 1);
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
    }
}
