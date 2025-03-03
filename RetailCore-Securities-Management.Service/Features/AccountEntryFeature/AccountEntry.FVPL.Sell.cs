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
        public async Task LongSell(Guid bookingId, Guid requestId, AppUser user, string token)
        {
            var accountingInfo = await Initialize(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;

            var calc = _calculator.AllBondCalc(new()
            {
                CleanPrice = bookingInfo.Price,
                FaceValue = bookingInfo.FaceValue,
                CouponRate = productInfo.CouponRate.Value,
                Interval = productInfo.CouponFrequency.Value,

                ValueDate = bookingInfo.ValueDate,
                MaturityDate = productInfo.MaturityDate,

            }).Data;
            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"",
                transactionSubSource = TransactionSubSource.SALEOFSECURITIES,
            };


            //debit facevalue
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.NewInvestmentAccount,
                debitAmount = bookingInfo.FaceValue,
                debitNarration = $"Sale of {bookingInfo.SecurityName}"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CouponRecievableAccount,
                debitAmount = calc.CouponReceivable,
                debitNarration = $"Sale of {bookingInfo.SecurityName}",

            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Discount_PremiumAccount,
                creditAmount = 0,
                creditNarration = $"Sale of {bookingInfo.SecurityName}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Mtm_Adjustment_Account,
                creditAmount = 0,
                creditNarration = $"Sale of {bookingInfo.SecurityName}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = calc.BondConsideration,
                creditNarration = $"Sale of {bookingInfo.SecurityName}"
            });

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
