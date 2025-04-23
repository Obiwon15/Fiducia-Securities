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
        public async Task Fvoci_LongplusSell_TB(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token)
        {
            var accountingInfo = await Initialize(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;

            var calc = _calculator.AllBondCalc(new()
            {
                CleanPrice = transaction.Price,
                FaceValue = -(transaction.FaceValue),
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
                reconciliationRemarks = $"Long sale for ${bookingInfo.SecurityName}",
                transactionSubSource = TransactionSubSource.SALEOFSECURITIES,
            };

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CBN_NostroAccount,
                debitAmount = AsPositive(transaction.Consideration),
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
                creditAmount = AsPositive(calc.MtmAdjtAmtLongSaleShortBuy),
                creditNarration = $"MTM  {bookingInfo.SecurityName}"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.ReserveAccount,
                debitAmount = AsPositive(calc.MtmAdjtAmtLongSaleShortBuy),
                debitNarration = $"Reserve -Sale of {bookingInfo.SecurityName}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.PorLAccount,
                creditAmount = AsPositive(calc.MtmAdjtAmtLongSaleShortBuy),
                creditNarration = $"P or Loss of {bookingInfo.SecurityName}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.TbillsHFTAlc,
                creditAmount = AsPositive(transaction.FaceValue),
                creditNarration = $"Face value of {bookingInfo.SecurityName}"
            });

            var total = transaction.Consideration + calc.DiscountPremiumAmountShortBuyLongSale + calc.MtmAdjtAmtLongSaleShortBuy + -(transaction.FaceValue);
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

            await _journalPostService.PostJournal(journal, user, token);
        }

        //line 20
        public async Task Fvoci_ShortSale_TB(Guid bookingId, Guid requestId, SecurityTransaction transaction, AppUser user, string token)
        {
            var accountingInfo = await Initialize(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;

            var calc = _calculator.AllBondCalc(new()
            {
                CleanPrice = transaction.Price,
                FaceValue = -(transaction.FaceValue),
                CouponRate = productInfo.CouponRate.Value,
                Interval = productInfo.CouponFrequency.Value,

                ValueDate = bookingInfo.ValueDate,
                MaturityDate = productInfo.MaturityDate,

            }).Data;

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Short sale for security {bookingInfo.SecurityCode}",
                transactionSubSource = TransactionSubSource.SALEOFSECURITIES,
            };


            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CBN_NostroAccount,
                debitAmount = AsPositive(calc.BondConsideration),
                debitNarration = $"Consideration, Sale of {bookingInfo.SecurityName}"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.Discount_PremiumAccount,
                debitAmount = AsPositive(calc.DiscountPremiumAmount),
                debitNarration = $"Premium/Discount Sale of {bookingInfo.SecurityName}",

            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.TbillsHFTAlc,
                creditAmount = AsPositive(transaction.FaceValue),
                creditNarration = $"Facevalue, Sale of {bookingInfo.SecurityName}"
            });

            journal.ValidateJournal(user);

            await _journalPostService.PostJournal(journal, user, token);
        }


        //line 16
        //over selling a long position
        public async Task Fvoci_OverSell_TB(Guid bookingId, Guid requestId, SecurityTransaction transaction, AppUser user, string token)
        {
            var accountingInfo = await Initialize(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;

            var calc = _calculator.AllBondCalc(new()
            {
                CleanPrice = transaction.Price,
                FaceValue = -(transaction.FaceValue),
                CouponRate = productInfo.CouponRate.Value,
                Interval = productInfo.CouponFrequency.Value,

                ValueDate = bookingInfo.ValueDate,
                MaturityDate = productInfo.MaturityDate,

            }).Data;

            var calc2 = _calculator.AllBondCalc(new()
            {
                CleanPrice = transaction.Price,
                FaceValue = transaction.FaceValue,


            }).Data;

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Short sale for security {bookingInfo.SecurityCode}",
                transactionSubSource = TransactionSubSource.SALEOFSECURITIES,
            };

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CBN_NostroAccount,
                debitAmount = AsPositive(calc.BondConsideration),
                debitNarration = $"Consideration, Sale of {bookingInfo.SecurityName}"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.Discount_PremiumAccount,
                debitAmount = AsPositive(bookingInfo.Discount_Premium),
                debitNarration = $"Premium/Discount Sale of {bookingInfo.SecurityName}",

            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.Mtm_Adjustment_Account,
                debitAmount = bookingInfo.Mtm_Adjustment_Amount,
                debitNarration = $"MTM adjustment, Sale of {bookingInfo.SecurityName}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.ReserveAccount,
                creditAmount = AsPositive(bookingInfo.Mtm_Adjustment_Amount),
                creditNarration = $"Reserve Sale of {bookingInfo.SecurityName}",

            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.TbillsHFTAlc,
                creditAmount = AsPositive(transaction.FaceValue),
                creditNarration = $"AFS Bond, Sale of {bookingInfo.SecurityName}"
            });

            var total = calc.BondConsideration + calc.DiscountPremiumAmount + (-bookingInfo.Mtm_Adjustment_Amount) + (-transaction.FaceValue);
            if (total < 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.PorLAccount,
                    debitAmount = AsPositive(total),
                    debitNarration = $"Sale of {bookingInfo.SecurityName}"
                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.PorLAccount,
                    creditAmount = AsPositive(total),
                    creditNarration = $"Sale of {bookingInfo.SecurityName}"
                });

            }
            journal.ValidateJournal(user);

            await _journalPostService.PostJournal(journal, user, token);
        }
    }
}
