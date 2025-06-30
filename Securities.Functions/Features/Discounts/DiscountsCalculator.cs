using Excel.FinancialFunctions;
using RetailCore_Securities_Management.Domain.Entities;
using Securities.Functions.Features.Bonds;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static System.Runtime.InteropServices.JavaScript.JSType;

namespace Securities.Functions.Features.Discounts
{
    public partial class DiscountsCalculator
    {
        public static decimal Discount_Value_PN(decimal faceValue, DateOnly valueDate, DateOnly maturityDate, decimal discountRate, CountBasis basis)
        {
            var price = Price_PN(valueDate, maturityDate, discountRate, basis);
            decimal discountValue = price * faceValue / 100;
            return discountValue;
        }

        public static decimal Price_PN(DateOnly valueDate, DateOnly maturityDate, decimal discountRate, CountBasis basis)
        {
            decimal days = CountBasisDays(basis);
            decimal tenor = Tenor_PN(valueDate, maturityDate);
            decimal price = 100 - (discountRate * (tenor / days));
            return price;
        }

        public static decimal True_Yield_PN(DateOnly valueDate, DateOnly maturityDate, decimal discountRate, CountBasis basis)
        {
            decimal days = CountBasisDays(basis);
            decimal tenor = Tenor_PN(valueDate, maturityDate);
            decimal trueYield = (discountRate / 100) / (1 - ((discountRate / 100) * tenor / days));
            return trueYield;
        }

        public static int Tenor_PN(DateOnly valueDate, DateOnly maturityDate)
        {
            //var tenor = (maturityDate - valueDate);
            var tenor = (maturityDate.ToDateTime(TimeOnly.MinValue) - valueDate.ToDateTime(TimeOnly.MinValue)).Days;
            return tenor;
        }

        public static int CountBasisDays(CountBasis basis)
        {
            int days = 0;
            switch (basis)
            {
                case CountBasis.Actual_Actual:
                    var currentDate = DateTime.UtcNow;
                    days = DateTime.IsLeapYear(currentDate.Year) ? 366 : 365;
                    break;
                case CountBasis.Actual_365:
                    days = 365;
                    break;
                case CountBasis.Actual_360:
                    days = 360;
                    break;
                case CountBasis.Thirty_360:
                    days = 360;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(basis), basis, null);
            }
            return days;
        }

        public static decimal Discount_Value_NTB(decimal faceValue, DateOnly valueDate, DateOnly maturityDate, decimal discountRate, CountBasis basis)
        {
            var price = Price_NTB(valueDate, maturityDate, discountRate, basis);
            decimal discountValue = price * faceValue / 100;
            return discountValue;
        }

        public static decimal Lcy_Amount_NTB(decimal faceValue, DateOnly valueDate, DateOnly maturityDate, decimal discountRate, CountBasis basis)
        {
            var price = Price_NTB(valueDate, maturityDate, discountRate, basis);
            decimal discountValue = price * faceValue / 100;
            return discountValue;
        }

        public static decimal Price_NTB(DateOnly valueDate, DateOnly maturityDate, decimal discountRate, CountBasis basis)
        {
            decimal days = CountBasisDays(basis);
            if (!IsExactlyOneYearApart(valueDate, maturityDate))
            {
                throw new ArgumentException("Interval between value and maturity dates must be 1 year");
            }
            decimal tenor = Tenor_NTB(valueDate, maturityDate);
            decimal price = 100 - discountRate * (tenor / days);
            return price;
        }

        public static decimal True_Yield_NTB(DateOnly valueDate, DateOnly maturityDate, decimal discountRate, CountBasis basis)
        {
            var days = CountBasisDays(basis);
            if (!IsExactlyOneYearApart(valueDate, maturityDate))
            {
                throw new ArgumentException("Interval between value and maturity dates must be 1 year");
            }
            var tenor = Tenor_NTB(valueDate, maturityDate);
            var trueYield = discountRate / (1 - (discountRate * tenor / days));
            return trueYield;
        }

        public static int Tenor_NTB(DateOnly valueDate, DateOnly maturityDate)
        {
            var tenor = (maturityDate.ToDateTime(TimeOnly.MinValue) - valueDate.ToDateTime(TimeOnly.MinValue)).Days;
            return tenor;
        }

        public static decimal CalculateCo(decimal faceValue, decimal discountRatePercent, DateOnly startDate, DateOnly endDate)
        {
            decimal totalCo = 0;
            decimal coPrice = 0;
            decimal datesRatio = 0;

            // Convert discount rate from percentage to decimal
            decimal discountRate = discountRatePercent;

            DateTime currentStartDate = startDate.ToDateTime(TimeOnly.MinValue);
            DateTime currentEndDate = new DateTime(startDate.Year, 12, 31);

            while (currentStartDate.Year < endDate.Year) //This calculates the days ration between startdate and endDate
            {
                int daysInYear = DateTime.IsLeapYear(currentStartDate.Year) ? 366 : 365;
                int tenorRate = (currentEndDate.Date - currentStartDate.Date).Days + 1; // TenorRate is days left in the year

                datesRatio += CalDateRatio(tenorRate, daysInYear);

                currentStartDate = new DateTime(currentStartDate.Year + 1, 1, 1);
                currentEndDate = new DateTime(currentStartDate.Year, 12, 31);
            }

            // Handle the final year portion
            int daysInFinalYear = DateTime.IsLeapYear(endDate.Year) ? 366 : 365;
            int tenorRateFinal = (endDate.ToDateTime(TimeOnly.MinValue) - currentStartDate).Days; // TenorRate is days left in the year 

            datesRatio += CalDateRatio(tenorRateFinal, daysInFinalYear);  //calculates Final Year days

            coPrice = 100 - (discountRate * datesRatio);

            totalCo = (faceValue * coPrice) / 100;


            return totalCo;
        }

        public static decimal CalDateRatio(int tenorRate, int DaysInYear)
        {
            return (decimal)tenorRate / DaysInYear;
        }

        public static bool IsExactlyOneYearApart(DateOnly startDate, DateOnly endDate)
        {
            return startDate.AddYears(1) >= endDate;
        }

    }
}
