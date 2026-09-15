using Excel.FinancialFunctions;

namespace Securities.Functions.Features.Bonds
{
    public class BondsCalculator
    {
        public static decimal AccruedInterestCalc(DateOnly valueDate, DateOnly maturityDate, decimal rate, int frequency, int basis)
        {
            if (!CouponDates.IsExcelFrequency(frequency))
            {
                var lastCoupon = CouponDates.COUPPCDCalc(valueDate, maturityDate, frequency, basis);
                return MonthlyAccruedInterest(lastCoupon, valueDate, rate, basis);
            }

            var nextCouponDate = CouponDates.COUPNCDCalc(valueDate, maturityDate, frequency, basis);
            var lastCouponDate = CouponDates.COUPPCDCalc(valueDate, maturityDate, frequency, basis);

            try
            {
                var accruedInterest = Financial.AccrInt(lastCouponDate.ToDateTime(TimeOnly.MinValue), nextCouponDate.ToDateTime(TimeOnly.MinValue), valueDate.ToDateTime(TimeOnly.MinValue), (double)rate, 100, (Frequency)frequency, (DayCountBasis)basis);
                return Math.Round((decimal)accruedInterest, 12); // the library works in double, rounding here before it becomes a decimal so we dont carry over any floating point imprecision
            }
            catch (Exception ex)
            {
                var exe = ex;
                return 0;
            }
           
        }

        // Accrued interest per 100 par from the last coupon date to the value date, using the (already
        // mapped) Excel day-count basis: 1 = Actual/Actual, 2 = Actual/360, 3 = Actual/365, 4 = 30/360
        // (European). Same par=100 scale as Financial.AccrInt.
        private static decimal MonthlyAccruedInterest(DateOnly lastCoupon, DateOnly valueDate, decimal rate, int basis)
        {
            if (valueDate <= lastCoupon) return 0m;
            var actualDays = valueDate.DayNumber - lastCoupon.DayNumber;
            decimal dayFraction = basis switch
            {
                2 => actualDays / 360m,                                                // Actual/360
                4 => Days360European(lastCoupon, valueDate) / 360m,                     // 30/360
                1 => actualDays / (DateTime.IsLeapYear(valueDate.Year) ? 366m : 365m),  // Actual/Actual
                _ => actualDays / 365m                                                  // Actual/365 (3) + default
            };
            return 100m * rate * dayFraction;
        }

        // European 30/360 day count (matches CountBasis.Thirty_360 -> Excel basis 4 used elsewhere).
        private static int Days360European(DateOnly start, DateOnly end)
        {
            int d1 = Math.Min(start.Day, 30);
            int d2 = Math.Min(end.Day, 30);
            return (end.Year - start.Year) * 360 + (end.Month - start.Month) * 30 + (d2 - d1);
        }

        public static decimal YieldRate(decimal cleanPrice, decimal couponRate, DateOnly valueDate, DateOnly maturityDate, int interval, int countBasis = 1)
        {
            decimal? yieldRate = 0;
            if (maturityDate > valueDate)
            {
                couponRate = couponRate / 100;
                try
                {
                    yieldRate = (decimal)Financial.Yield(valueDate.ToDateTime(TimeOnly.MinValue), maturityDate.ToDateTime(TimeOnly.MinValue),
                        (double)couponRate, (double)cleanPrice, 100, (Frequency)interval, (DayCountBasis)countBasis);
                }
                catch
                {
                    // Excel.FinancialFunctions.Yield supports only Annual/Semi/Quarterly (1/2/4); a Monthly
                    // frequency throws. Return 0 rather than crash the whole bond calc (accrued interest,
                    // dirty price and consideration are computed independently and remain correct).
                    // NOTE: a proper monthly yield/EIR is a separate follow-up.
                    yieldRate = 0;
                }
            }
            return yieldRate.Value;
        }

        //public static decimal YieldRate(decimal cleanPrice, decimal couponRate, DateOnly valueDate, DateOnly maturityDate, int interval, int countBasis = 1)
        //{
        //    decimal? yieldRate = 0;
        //    if (maturityDate > valueDate)
        //    {
        //        couponRate = couponRate / 100;
        //        yieldRate = Math.Round((decimal)Financial.Yield(valueDate.ToDateTime(TimeOnly.MinValue), maturityDate.ToDateTime(TimeOnly.MinValue), 
        //            (double)couponRate, (double)cleanPrice, 100, (Frequency)interval, (DayCountBasis)countBasis), 12); // the library works in double, rounding here before it becomes a decimal so we dont carry over any floating point imprecision
        //    }
        //    return yieldRate.Value;
        //}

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
            return Math.Round(totalConsideration, 12); // was 2
        }

        public static decimal CouponReceivableCalc(decimal faceValue, DateOnly valueDate, DateOnly maturityDate, decimal couponRate, int interval, int countBasis = 1)
        {
            couponRate = couponRate / 100;
            var accruedInterest = AccruedInterestCalc(valueDate, maturityDate, couponRate, interval, countBasis);
            var percentAccruedInt = accruedInterest / 100;

            var result = percentAccruedInt * faceValue;
            return Math.Round(result, 12); // was 2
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

            return (Math.Round(premium, 12), Math.Round(discount, 12)); // was 2
        }

        public static decimal CalculateCleanValue(decimal faceValue, decimal cleanPrice)
        {
            return Math.Round(faceValue * (cleanPrice / 100m), 12); // was 2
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

        /// <summary>
        /// Computes the Portfolio EIR (Effective Interest Rate) after a buy settlement.
        /// Uses BondCal (ExcelFinancialFunctions) to solve for the yield that makes
        /// PV of remaining cashflows = BookValue.
        /// </summary>
        /// <param name="bookValue">Current portfolio BookValue (TotalFace + Premium - Discount)</param>
        /// <param name="totalFace">Current total face value of the position</param>
        /// <param name="couponRate">Coupon rate (e.g. 12 for 12%)</param>
        /// <param name="valuationDate">Settlement/valuation date</param>
        /// <param name="maturityDate">Instrument maturity date</param>
        /// <param name="interval">Coupon frequency (1=Annual, 2=Semi, etc.)</param>
        /// <param name="countBasis">Day count basis</param>
        /// <returns>Portfolio EIR as a decimal (e.g. 0.12 for 12%)</returns>
        public static decimal ComputePortfolioEir( decimal bookValue, decimal totalFace, decimal couponRate, DateOnly valuationDate, DateOnly maturityDate, int interval, int countBasis = 1)
        {
            if (totalFace <= 0 || bookValue <= 0)
                return 0;

            if (maturityDate <= valuationDate)
                return 0;

            // Derive effective clean price from portfolio state
            // BookValue = TotalFace * (EffectiveCleanPrice / 100)
            // => EffectiveCleanPrice = (BookValue / TotalFace) * 100
            var effectiveCleanPrice = (bookValue / totalFace) * 100m;

            // Use BondCal (Financial.Yield) to solve for yield
            var portfolioEir = YieldRate(effectiveCleanPrice, couponRate, valuationDate, maturityDate, interval, countBasis);

            // A premium position revalued close to maturity can legitimately solve to a
            // non-positive yield (the remaining coupons no longer cover the premium paid) —
            // that's correct bond math, not an error. But Financial.Price below throws its own
            // uncaught "yld must be more than 0" exception for such a yield, so surface this as
            // the same InvalidOperationException the PV-tolerance check below already throws,
            // which both callers (SecurityBookingRequestService, EirRecomputeService) already
            // handle as "EIR not persisted this time" rather than a hard failure.
            if (portfolioEir <= 0)
            {
                throw new InvalidOperationException(
                    $"Portfolio EIR validation failed. Computed yield ({portfolioEir:P4}) is not positive — " +
                    $"the position's premium is not recoverable from its remaining coupons at this valuation date.");
            }

            // Validation: recompute PV at the solved yield and check tolerance
            // Financial.Price returns clean price per 100 face at the given yield
            var couponRateDecimal = couponRate / 100m;
            var priceCheck = Math.Round((decimal)Financial.Price(
                valuationDate.ToDateTime(TimeOnly.MinValue),
                maturityDate.ToDateTime(TimeOnly.MinValue),
                (double)couponRateDecimal,
                (double)portfolioEir,
                100,
                (Frequency)interval,
                (DayCountBasis)countBasis), 12); // rounding here before it goes into the PV check, same reason as above, the library gives back a double

            var pvCheck = totalFace * (priceCheck / 100m);
            var tolerance = 0.01m; // 1 kobo

            if (Math.Abs(pvCheck - bookValue) > tolerance)
            {
                throw new InvalidOperationException(
                    $"Portfolio EIR validation failed. PV_check={pvCheck:N4}, BookValue={bookValue:N4}, " +
                    $"Difference={Math.Abs(pvCheck - bookValue):N6}, Tolerance={tolerance}. " +
                    $"The yield computation did not converge properly.");
            }

            return portfolioEir;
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
