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
        public async Task LongSell(Guid bookingId, Guid requestId, AppUser user, decimal faceValue, decimal consideration, decimal price, decimal mtmAdjustment, string token)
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
                reconciliationRemarks = $"Long sale for ${bookingInfo.SecurityName}",
                transactionSubSource = TransactionSubSource.SALEOFSECURITIES,
            };
             
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CBN_NostroAccount,
                debitAmount = consideration,
                debitNarration = $"Consideration, Sale of {bookingInfo.SecurityName}"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.Discount_PremiumAccount,
                debitAmount = calc.DiscountPremiumAmount,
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

            var total= journal.creditEntries.Sum(c => c.creditAmount) + journal.debitEntries.Sum(c=>c.debitAmount);
            //TODO: SET p OR L Amount
            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.PorLAccount,
                creditAmount = total,
                creditNarration = $"P or Loss of {bookingInfo.SecurityName}"
            });

            journal.ValidateJournal(user);

            await _journalPostService.PostJournal(journal, user, token);
        }

        //line 20
        public async Task ShortSale(Guid bookingId, Guid requestId, decimal faceValue, decimal consideration, decimal price, AppUser user, string token)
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
                reconciliationRemarks = $"Short sale for security {bookingInfo.SecurityCode}",
                transactionSubSource = TransactionSubSource.SALEOFSECURITIES,
            };


            //debit facevalue
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CBN_NostroAccount,
                debitAmount = consideration,
                debitNarration = $"Consideration, Sale of {bookingInfo.SecurityName}"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.Discount_PremiumAccount,
                debitAmount = calc.DiscountPremiumAmount,
                debitNarration = $"Premium/Discount Sale of {bookingInfo.SecurityName}",

            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.FaceValueAccount,
                creditAmount = faceValue,
                creditNarration = $"Facevalue, Sale of {bookingInfo.SecurityName}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CouponRecievableAccount,
                creditAmount = calc.CouponReceivable,
                creditNarration = $"Sale of {bookingInfo.SecurityName}"
            });

          

            journal.ValidateJournal(user);

            await _journalPostService.PostJournal(journal, user, token);
        }


        //line 16
        //over selling a long position
        public async Task OverSell(Guid bookingId, Guid requestId, decimal faceValue, decimal consideration, decimal price,decimal mtmAdjustment, AppUser user, string token)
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
                reconciliationRemarks = $"Short sale for security {bookingInfo.SecurityCode}",
                transactionSubSource = TransactionSubSource.SALEOFSECURITIES,
            };


            
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CBN_NostroAccount,
                debitAmount = calc.BondConsideration,
                debitNarration = $"Consideration, Sale of {bookingInfo.SecurityName}"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.Discount_PremiumAccount,
                debitAmount = calc.DiscountPremiumAmount,
                debitNarration = $"Premium/Discount Sale of {bookingInfo.SecurityName}",

            });

            //TODO: why mupleple discount/premium value

            //journal.AddCreditEntry(new()
            //{
            //    creditAccountNumber = glMapping.Discount_PremiumAccount,
            //    creditAmount = calc.pre,
            //    creditNarration = $"Premium/Discount Sale of {bookingInfo.SecurityName}",

            //});

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Mtm_Adjustment_Account,
                creditAmount = calc.MtmAdjtAmtLongSaleShortBuy,
                creditNarration = $"MTM adjustment, Sale of {bookingInfo.SecurityName}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.FaceValueAccount,
                creditAmount = faceValue,
                creditNarration = $"Facevalue, Sale of {bookingInfo.SecurityName}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CouponRecievableAccount,
                creditAmount = calc.CouponReceivable,
                creditNarration = $"Sale of {bookingInfo.SecurityName}"
            });

            //TODO: PL Amount
            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.PorLAccount,
                creditAmount = 0,
                creditNarration = $"Sale of {bookingInfo.SecurityName}"
            });


            journal.ValidateJournal(user);

            await _journalPostService.PostJournal(journal, user, token);
        }


    }
}
