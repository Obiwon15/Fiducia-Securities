using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using Securities.Functions.Features.Bonds;

namespace RetailCore_Securities_Management.Service.Features.BondCalculationFeature
{
    public class BondCalculationService : IBondCalculationService
    {
        private readonly IGenericRepository<Product> _repoProduct;

        public BondCalculationService(IGenericRepository<Product> repoProduct)
        {
            _repoProduct = repoProduct;
        }

        public AppResponse<CalcInvestmentBondResponse> AllBondCalc(CalcInvestmentBondModel model, bool isSystem = false)
        {
            var result = new CalcInvestmentBondResponse();
            DateOnly? lastCouponDate = null;
            DateOnly? nextCouponDate = null;
            decimal accruedInterest = 0;
            decimal yieldRate = 0;
            decimal dirtyPrice = 0;
            decimal bondConsideration = 0;
            decimal couponReceivable = 0;
            decimal discountPremiumAmount = 0;
            decimal discountPremiumAmountEod = 0;
            decimal discountPremiumAmountShortBuyLongSale = 0;
            decimal mtmAdjtAmtLongBuy = 0;
            decimal mtmAdjtAmtLongSaleShortBuy = 0;
            decimal mtmAdjtAmtPortfolioBalancingEod = 0;

            var mapBasis = CalcInvestmentBondModel.MapDayCountBasis(model.DayCountBasis != null ? model.DayCountBasis.Value : CountBasis.Actual_Actual);

            if (model.ValueDate != null && model.MaturityDate != null && model.Interval != null)
            {
                lastCouponDate = CouponDates.COUPPCDCalc(model.ValueDate.Value, model.MaturityDate.Value, 
                    (int)model.Interval.Value);
                nextCouponDate = CouponDates.COUPNCDCalc(model.ValueDate.Value, model.MaturityDate.Value,
                    (int)model.Interval.Value);
            }
            if (model.ValueDate != null && model.MaturityDate != null && model.CleanPrice != null && model.CouponRate != null && model.Interval != null)
            {
                yieldRate = BondsCalculator.YieldRate(model.CleanPrice.Value, model.CouponRate.Value,
                    model.ValueDate.Value, model.MaturityDate.Value,
                    (int)model.Interval.Value, mapBasis);
            }
            if (model.ValueDate != null && model.MaturityDate != null && model.CouponRate != null && model.Interval != null)
            {
                var perCouponRate  = model.CouponRate.Value / 100;
                accruedInterest = BondsCalculator.AccruedInterestCalc(model.ValueDate.Value, model.MaturityDate.Value,
                    perCouponRate, (int)model.Interval.Value, mapBasis);
            }
            if (model.ValueDate != null && model.MaturityDate != null && model.CleanPrice != null && model.CouponRate != null && model.Interval != null)
            {
                var perCouponRate = model.CouponRate.Value / 100;
                dirtyPrice = BondsCalculator.CalcDirtyPrice(model.CleanPrice.Value, perCouponRate, 
                    model.ValueDate.Value, model.MaturityDate.Value, 
                    (int)model.Interval.Value, mapBasis);
            }
            if (model.ValueDate != null && model.MaturityDate != null && model.CouponRate != null && model.Interval != null)
            {
                bondConsideration = BondsCalculator.CalcBondsTotalConsideration(model.FaceValue, model.CleanPrice.Value, 
                    model.CouponRate.Value, model.ValueDate.Value, 
                    model.MaturityDate.Value, (int)model.Interval.Value, mapBasis);
            }
            if (model.CouponRate != null && model.FaceValue != 0 && model.ValueDate != null && model.MaturityDate != null)
            {
                couponReceivable = BondsCalculator.CouponReceivableCalc(model.FaceValue, model.ValueDate.Value, 
                    model.MaturityDate.Value, model.CouponRate.Value, 
                    (int)model.Interval.Value, mapBasis);
            }
            //if (model.CleanPrice != null && model.FaceValue != null)
            //{
            //    discountPremiumAmount = BondsCalculator.DiscountOrPremiumAmount(model.FaceValue, model.CleanPrice.Value);
            //}
            decimal cleanValue = 0;
            decimal premiumAmount = 0;
            decimal discountAmount = 0;

            if (model.CleanPrice != null && model.FaceValue != null)
            {
                // Calculate clean value
                cleanValue = BondsCalculator.CalculateCleanValue(model.FaceValue, model.CleanPrice.Value);

                // Calculate premium and discount separately (not netted)
                var (premium, discount) = BondsCalculator.CalculatePremiumAndDiscount(
                    model.FaceValue, model.CleanPrice.Value);

                premiumAmount = premium;
                discountAmount = discount;

                // Keep old calculation for backward compatibility if needed
                discountPremiumAmount = BondsCalculator.DiscountOrPremiumAmount(model.FaceValue, model.CleanPrice.Value);
            }

            if (model.CurrrentDiscountPremiumAmount != null && model.ValueDate != null && model.MaturityDate != null)
            {
                discountPremiumAmountEod = BondsCalculator.DiscountOrPremiumAmountEod(model.CurrrentDiscountPremiumAmount.Value,
                    model.MaturityDate.Value, model.ValueDate.Value);
            }
            if (model.CurrrentDiscountPremiumAmount != null && model.CurrentFaceValuePostition != null && model.FaceValue != null)
            {
                discountPremiumAmountShortBuyLongSale = BondsCalculator.DiscountOrPremiumAmountShortBuyLongSale(model.CurrentFaceValuePostition.Value, 
                    model.CurrrentDiscountPremiumAmount.Value, model.FaceValue);
            }
            if (model.CurrrentDiscountPremiumAmount != null && model.CurrentFaceValuePostition != null && 
                model.FaceValue != null && model.CleanPrice != null && model.CurrentMtmAdjustmentAmount != null )
            {
                mtmAdjtAmtPortfolioBalancingEod = BondsCalculator.MtmAdjtAmtPortfolioBalancingEod(model.FaceValue, model.CleanPrice.Value, model.CurrentFaceValuePostition.Value, 
                    model.CurrrentDiscountPremiumAmount.Value, model.CurrentMtmAdjustmentAmount.Value);
            }
            if (model.FaceValue != null && model.CurrentFaceValuePostition != null && model.CurrentMtmAdjustmentAmount != null)
            {
                mtmAdjtAmtLongSaleShortBuy = BondsCalculator.MtmAdjtAmtLongSaleShortBuy(model.FaceValue, model.CurrentFaceValuePostition.Value,
                    model.CurrentMtmAdjustmentAmount.Value);
            }
            if (model.NewConsideration != null && model.PrevConsideration != null)
            {
                mtmAdjtAmtLongBuy = BondsCalculator.MtmAdjtAmtLongBuy(model.NewConsideration.Value, model.PrevConsideration.Value);
            }

            if (isSystem == false)
            {
                result = new CalcInvestmentBondResponse
                {
                    CleanValue = Math.Round(cleanValue, 2),
                    Premium = Math.Round(premiumAmount, 2),
                    Discount = Math.Round(discountAmount, 2),
                    AccruedInterest = Math.Round(accruedInterest, 2),
                    YieldRate = Math.Round((yieldRate * 100), 2),
                    LastCouponDate = lastCouponDate,
                    NextCouponDate = nextCouponDate,
                    DirtyPrice = Math.Round(dirtyPrice, 2),
                    BondConsideration = Math.Round(bondConsideration, 2),
                    CouponReceivable = Math.Round(couponReceivable, 2),
                    DiscountPremiumAmount = Math.Round(discountPremiumAmount, 2),
                    DiscountPremiumAmountEod = Math.Round(discountPremiumAmountEod, 2),
                    DiscountPremiumAmountShortBuyLongSale = Math.Round(discountPremiumAmountShortBuyLongSale, 2),
                    MtmAdjtAmtLongBuy = Math.Round(mtmAdjtAmtLongBuy, 2),
                    MtmAdjtAmtLongSaleShortBuy = Math.Round(mtmAdjtAmtLongSaleShortBuy, 2),
                    MtmAdjtAmtPortfolioBalancingEod = Math.Round(mtmAdjtAmtPortfolioBalancingEod, 2)
                };
            }
            else
            {
                result = new CalcInvestmentBondResponse
                {
                    CleanValue = cleanValue,
                    Premium = premiumAmount, 
                    Discount = discountAmount,
                    AccruedInterest = accruedInterest,
                    YieldRate = yieldRate * 100,
                    LastCouponDate = lastCouponDate,
                    NextCouponDate = nextCouponDate,
                    DirtyPrice = dirtyPrice,
                    BondConsideration = bondConsideration,
                    CouponReceivable = couponReceivable,
                    DiscountPremiumAmount = discountPremiumAmount,
                    DiscountPremiumAmountEod = discountPremiumAmountEod,
                    DiscountPremiumAmountShortBuyLongSale = discountPremiumAmountShortBuyLongSale,
                    MtmAdjtAmtLongBuy = mtmAdjtAmtLongBuy,
                    MtmAdjtAmtLongSaleShortBuy = mtmAdjtAmtLongSaleShortBuy,
                    MtmAdjtAmtPortfolioBalancingEod = mtmAdjtAmtPortfolioBalancingEod,
                };
            }
                
            return new AppResponse<CalcInvestmentBondResponse>(result, "Success");
        }

        public async Task<AppResponse<bool>> TestJournalEntries(AppUser user, decimal faceValue, decimal consideration, decimal price, decimal mtmAdjustment, 
            decimal couponRate, decimal position, decimal currentDsPrAmt,
            DateOnly valueDate, DateOnly maturityDate, string token)
        {
            await LongplusSell(user, faceValue, consideration, price, 0, couponRate, position, currentDsPrAmt,
            valueDate, maturityDate, token);
            return new AppResponse<bool>(true);
        }

        public async Task LongplusSell(AppUser user, decimal faceValue, decimal consideration, decimal price, decimal mtmAdjustment, 
            decimal couponRate, decimal position, decimal currentDsPrAmt,
            DateOnly valueDate, DateOnly maturityDate, string token)
        {
            var bookingInfo = new SecurityBooking
            {
                SecurityName = "Test Security",
                SecurityCode = "Test Code",
                ValueDate = valueDate,
                Position = position,
            };

            var productInfo = new Product
            {
                CouponRate = couponRate,
                CouponFrequency = Domain.Common.SecurityPurchaseIntervals.SemiAnnually,
                MaturityDate = maturityDate,
                Currency = "NGN",
            };

            var glMapping = new PortfolioCategory
            {
                CBN_NostroAccount = "1234567890",
                Discount_PremiumAccount = "1234567890",
                Mtm_Adjustment_Account = "1234567890",
                NewInvestmentAccount = "1234567890",
                CouponRecievableAccount = "1234567890",
                PorLAccount = "1234567890",
            };

            var accountingInfo = new
            {
                glMapping = glMapping,
                booking = bookingInfo,
                product = productInfo,
            };

            var calc = AllBondCalc(new()
            {
                CleanPrice = price,
                FaceValue = faceValue,
                CouponRate = productInfo.CouponRate.Value,
                Interval = productInfo.CouponFrequency.Value,
                CurrentFaceValuePostition = - (bookingInfo.Position),
                CurrentMtmAdjustmentAmount = 0,
                CurrrentDiscountPremiumAmount = currentDsPrAmt,
                ValueDate = bookingInfo.ValueDate,
                MaturityDate = productInfo.MaturityDate,

            }).Data;

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Long sale for ${bookingInfo.SecurityName}",
                transactionSubSource = TransactionSubSource.SALEOFSECURITIES,
            };

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CBN_NostroAccount,
                debitAmount = AsPositive(consideration),
                debitNarration = $"Consideration, Sale of {bookingInfo.SecurityName}"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.Discount_PremiumAccount,
                debitAmount = AsPositive(calc.DiscountPremiumAmountShortBuyLongSale),
                debitNarration = $"discount/premium Sale of {bookingInfo.SecurityName}"
            });


            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Mtm_Adjustment_Account,
                creditAmount = calc.MtmAdjtAmtLongSaleShortBuy,
                creditNarration = $"MTM  {bookingInfo.SecurityName}"
            });


            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.NewInvestmentAccount,
                creditAmount = faceValue,
                creditNarration = $"Face value of {bookingInfo.SecurityName}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CouponRecievableAccount,
                creditAmount = calc.CouponReceivable,
                creditNarration = $"Coupon {bookingInfo.SecurityName}"
            });

            var total = - (consideration) + calc.DiscountPremiumAmountShortBuyLongSale + calc.MtmAdjtAmtLongSaleShortBuy + faceValue + calc.CouponReceivable;
            total = total * -1;

            //journal.creditEntries.Sum(c => c.creditAmount) + journal.debitEntries.Sum(c => c.debitAmount);
            //TODO: SET p OR L Amount

            if (total < 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.PorLAccount,
                    debitAmount = AsPositive(total),
                    debitNarration = $"P or Loss of {bookingInfo.SecurityName}"
                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.PorLAccount,
                    creditAmount = AsPositive(total),
                    creditNarration = $"P or Loss of {bookingInfo.SecurityName}"
                });
            }
            journal.ValidateJournal(user);

            //await _journalPostService.PostJournal(journal, user, token);
        }


        public async Task<AppResponse<int>> CalculateTenor(CalTenorRequest model)
        {
            if (model.PurchaseValueDate == DateTime.MinValue)
                throw new Exception("Purchase Date must have a value");

            var productQuery = await _repoProduct.GetAllQueryable(x => x.SecurityCode.Trim().ToLower() == model.SecurityCode.Trim().ToLower());
            var product = productQuery.FirstOrDefault();

            if (product == null)
                throw new Exception($"{model.SecurityCode} is not a valid product code");

            DateTime maturityDateTime = product.MaturityDate.ToDateTime(TimeOnly.MinValue);

            var tenorDays = (maturityDateTime - model.PurchaseValueDate).Days;

            return new AppResponse<int>(tenorDays);
        }

        public static decimal AsPositive(decimal amount)
        {
            if (amount < 0)
                return (amount * (-1));
            else
                return amount;
        }
    }
}
