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
        public static DateOnly COUPPCDCalc(DateOnly valueDate, DateOnly maturityDate, int interval)
        {
            var preCouponDate = Financial.CoupPCD(valueDate.ToDateTime(TimeOnly.MinValue), maturityDate.ToDateTime(TimeOnly.MinValue), (Frequency)interval, (DayCountBasis)1);
            return DateOnly.FromDateTime(preCouponDate);
        }

        public static DateOnly COUPNCDCalc(DateOnly valueDate, DateOnly maturityDate, int interval)
        {
            var nextCouponDate = Financial.CoupNCD(valueDate.ToDateTime(TimeOnly.MinValue), maturityDate.ToDateTime(TimeOnly.MinValue), (Frequency)interval, (DayCountBasis)1);
            return DateOnly.FromDateTime(nextCouponDate);

        }
    }
}
