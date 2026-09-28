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
        public static bool IsExcelFrequency(int interval) => interval == 1 || interval == 2 || interval == 4;

        // Months between coupons for the app's SecurityPurchaseIntervals values.
        private static int MonthsPerPeriod(int interval) => interval switch
        {
            1 => 12, // Annually
            2 => 6,  // SemiAnnually
            3 => 1,  // Monthly
            4 => 3,  // Quaterly
            _ => 1
        };

        // Coupons PER YEAR for the app's SecurityPurchaseIntervals enum values. The enum's raw value equals
        // coupons-per-year for Annually(1)/SemiAnnually(2)/Quarterly(4), but Monthly is enum value 3 while
        // paying 12 coupons/year — so any per-period coupon (Face × Rate ÷ CouponsPerYear) MUST divide by
        // this, never by the raw interval, or a monthly coupon is overstated 4× (and the EIR blows up).
        public static int CouponsPerYear(int interval) => 12 / MonthsPerPeriod(interval);

        public static DateOnly COUPPCDCalc(DateOnly valueDate, DateOnly maturityDate, int interval, int dayCountBasis = 1)
        {
            if (!IsExcelFrequency(interval))
                return PrevCouponDirect(valueDate, maturityDate, interval);

            var preCouponDate = Financial.CoupPCD(valueDate.ToDateTime(TimeOnly.MinValue), maturityDate.ToDateTime(TimeOnly.MinValue), (Frequency)interval, (DayCountBasis)dayCountBasis);
            return DateOnly.FromDateTime(preCouponDate);
        }

        public static DateOnly COUPNCDCalc(DateOnly valueDate, DateOnly maturityDate, int interval, int dayCountBasis = 1)
        {
            if (!IsExcelFrequency(interval))
                return NextCouponDirect(valueDate, maturityDate, interval);

            var nextCouponDate = Financial.CoupNCD(valueDate.ToDateTime(TimeOnly.MinValue), maturityDate.ToDateTime(TimeOnly.MinValue), (Frequency)interval, (DayCountBasis)dayCountBasis);
            return DateOnly.FromDateTime(nextCouponDate);
        }

        // Coupons fall on the maturity day-of-month, stepping by the coupon period. The anchor is the
        // maturity day (matching Financial.CoupPCD), clamped for short months (e.g. a 31st anchor -> 28/30).
        private static DateOnly PrevCouponDirect(DateOnly valueDate, DateOnly maturityDate, int interval)
        {
            var step = MonthsPerPeriod(interval);
            var couponDay = maturityDate.Day;
            var candidate = ClampToMonth(valueDate.Year, valueDate.Month, couponDay);
            while (candidate > valueDate)
                candidate = StepMonths(candidate, -step, couponDay);
            return candidate;
        }

        private static DateOnly NextCouponDirect(DateOnly valueDate, DateOnly maturityDate, int interval)
        {
            var step = MonthsPerPeriod(interval);
            var couponDay = maturityDate.Day;
            var candidate = ClampToMonth(valueDate.Year, valueDate.Month, couponDay);
            while (candidate <= valueDate)
                candidate = StepMonths(candidate, step, couponDay);
            return candidate;
        }

        private static DateOnly StepMonths(DateOnly from, int months, int couponDay)
        {
            var m = new DateOnly(from.Year, from.Month, 1).AddMonths(months);
            return ClampToMonth(m.Year, m.Month, couponDay);
        }

        private static DateOnly ClampToMonth(int year, int month, int day)
            => new DateOnly(year, month, Math.Min(day, DateTime.DaysInMonth(year, month)));
    }
}
