using Excel.FinancialFunctions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Securities.Functions.Features.Bonds
{
    public class CouponDates
    {
        public static DateTime COUPPCDCalc(DateTime valueDate, DateTime maturityDate, int interval)
        {
            var preCouponDate = Financial.CoupPCD(valueDate, maturityDate, (Frequency)interval, (DayCountBasis)1);
            return preCouponDate;
        }

        public static DateTime COUPNCDCalc(DateTime valueDate, DateTime maturityDate, int interval)
        {
            var nextCouponDate = Financial.CoupNCD(valueDate, maturityDate, (Frequency)interval, (DayCountBasis)1);
            return nextCouponDate;

        }
    }
}
