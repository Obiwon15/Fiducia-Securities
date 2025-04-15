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
    public class DiscountsCalculator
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
            decimal trueYield = (discountRate/100) / (1 - ((discountRate/100) * tenor/days));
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
                default:
                    throw new ArgumentOutOfRangeException(nameof(basis), basis, null);
            }
            return days;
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

        //public static decimal True_Yield_P(DateOnly valueDate, DateOnly maturityDate, decimal discountRate, CountBasis basis)
        //{
        //    var days = CountBasisDays(basis);
        //    var tenor = Tenor_PN(valueDate, maturityDate);
        //    var trueYield = discountRate / (1 - (discountRate * tenor / days));
        //    return trueYield;
        //}

        public static int Tenor_NTB(DateOnly valueDate, DateOnly maturityDate)
        {
            var tenor = (maturityDate.ToDateTime(TimeOnly.MinValue) - valueDate.ToDateTime(TimeOnly.MinValue)).Days;
            return tenor;
        }

        public static bool IsExactlyOneYearApart(DateOnly startDate, DateOnly endDate)
        {
            return startDate.AddYears(1) == endDate;
        }

    }
}
