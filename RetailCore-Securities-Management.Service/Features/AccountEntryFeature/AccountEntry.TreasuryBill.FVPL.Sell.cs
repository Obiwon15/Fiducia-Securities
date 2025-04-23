using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.AccountEntryFeature
{
    public partial class AccountEntry
    {
        //when the sale quantity is less than the facevalue
        //line 8
        public async Task LongplusSell_TB(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token)
        {
            var accountingInfo = await Initialize(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;

            var calc = _calculator.AllBondCalc(new()
            {
                CleanPrice = transaction.Price,
                FaceValue = transaction.FaceValue,
                CouponRate = productInfo.CouponRate.Value,
                Interval = productInfo.CouponFrequency.Value,
                CurrentFaceValuePostition = -(bookingInfo.Position),
                CurrentMtmAdjustmentAmount = 0,
                CurrrentDiscountPremiumAmount = bookingInfo.Discount_Premium,
                ValueDate = bookingInfo.ValueDate,
                MaturityDate = productInfo.MaturityDate,

            }).Data;

            transaction.Discount_Premium = calc.DiscountPremiumAmountShortBuyLongSale;

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Long sale for ${bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}",
                transactionSubSource = TransactionSubSource.SALEOFSECURITIES,
            };

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CBN_NostroAccount,
                debitAmount = AsPositive(transaction.Consideration),
                debitNarration = $"Consideration, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.Discount_PremiumAccount,
                debitAmount = AsPositive(calc.DiscountPremiumAmountShortBuyLongSale),
                debitNarration = $"discount/premium Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()} "
            });


            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Mtm_Adjustment_Account,
                creditAmount = AsPositive(calc.MtmAdjtAmtLongSaleShortBuy),
                creditNarration = $"MTM  {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
            });


            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.TbillsHFTAlc,
                creditAmount = AsPositive(transaction.FaceValue),
                creditNarration = $"Face value of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
            });

            var total = -(transaction.Consideration) + calc.DiscountPremiumAmountShortBuyLongSale + calc.MtmAdjtAmtLongSaleShortBuy + transaction.FaceValue;
            total = total * -1;

            //journal.creditEntries.Sum(c => c.creditAmount) + journal.debitEntries.Sum(c => c.debitAmount);
            //TODO: SET p OR L Amount

            if (total < 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.PorLAccount,
                    debitAmount = AsPositive(total),
                    debitNarration = $"P or Loss of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.PorLAccount,
                    creditAmount = AsPositive(total),
                    creditNarration = $"P or Loss of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
                });
            }
            journal.ValidateJournal(user);

            await _journalPostService.PostJournal(journal, user, token);
        }

        //line 20
        public async Task ShortSale_TB(Guid bookingId, Guid requestId, decimal faceValue, decimal consideration, decimal price, AppUser user, string token)
        {
            var accountingInfo = await Initialize(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;

            var calc = _calculator.AllBondCalc(new()
            {
                CleanPrice = price,
                FaceValue = faceValue,
                CouponRate = productInfo.CouponRate.Value,
                Interval = productInfo.CouponFrequency.Value,

                ValueDate = bookingInfo.ValueDate,
                MaturityDate = productInfo.MaturityDate,

            }).Data;

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Short sale for security {bookingInfo.SecurityCode} {bookingInfo.Portfolio_Type_Category.ToString()}",
                transactionSubSource = TransactionSubSource.SALEOFSECURITIES,
            };


            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CBN_NostroAccount,
                debitAmount = AsPositive(consideration),
                debitNarration = $"Consideration, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.Discount_PremiumAccount,
                debitAmount = AsPositive(calc.DiscountPremiumAmount),
                debitNarration = $"Premium/Discount Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}",

            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.TbillsHFTAlc,
                creditAmount = AsPositive(faceValue),
                creditNarration = $"Facevalue, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
            });

             journal.ValidateJournal(user);

            await _journalPostService.PostJournal(journal, user, token);
        }


        //line 16

        //over selling a long position
        public async Task OverSell_TB(Guid bookingId, Guid requestId, decimal faceValue, decimal consideration, decimal price, decimal mtmAdjustment, AppUser user, string token)
        {
            var accountingInfo = await Initialize(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;

            var calc = _calculator.AllBondCalc(new()
            {
                CleanPrice = price,
                FaceValue = faceValue,
                CouponRate = productInfo.CouponRate.Value,
                Interval = productInfo.CouponFrequency.Value,

                ValueDate = bookingInfo.ValueDate,
                MaturityDate = productInfo.MaturityDate,

            }).Data;

            var clac2 = _calculator.AllBondCalc(new()
            {
                CleanPrice = price,
                FaceValue = faceValue,


            }).Data;

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Short sale for security {bookingInfo.SecurityCode} {bookingInfo.Portfolio_Type_Category.ToString()}",
                transactionSubSource = TransactionSubSource.SALEOFSECURITIES,
            };



            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CBN_NostroAccount,
                debitAmount = AsPositive(calc.BondConsideration),
                debitNarration = $"Consideration, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.Discount_PremiumAccount,
                debitAmount = AsPositive(calc.DiscountPremiumAmount),
                debitNarration = $"Premium/Discount Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}",

            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.Mtm_Adjustment_Account,
                debitAmount = calc.MtmAdjtAmtLongSaleShortBuy,
                debitNarration = $"MTM adjustment, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.TbillsHFTAlc,
                creditAmount = faceValue,
                creditNarration = $"Facevalue, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
            });

            var total = calc.BondConsideration + calc.DiscountPremiumAmount + calc.MtmAdjtAmtLongSaleShortBuy + faceValue;

            //TODO: PL Amount
            if (total < 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.PorLAccount,
                    debitAmount = AsPositive(total),
                    debitNarration = $"Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.PorLAccount,
                    creditAmount = AsPositive(total),
                    creditNarration = $"Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
                });

            }
            journal.ValidateJournal(user);

            await _journalPostService.PostJournal(journal, user, token);
        }
    }
}
