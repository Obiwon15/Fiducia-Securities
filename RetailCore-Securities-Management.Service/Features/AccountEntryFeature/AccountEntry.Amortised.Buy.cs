using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model;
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

        public async Task Amortised_Buy(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token, CalcInvestmentBondResponse calc)
        {
            var accountingInfo = await Initialize(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Purchase for {bookingInfo.SecurityCode}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                requestId = transaction.JournalPostingReference
            };

            //if(transaction.Price < 100)
                if (transaction.Consideration < transaction.FaceValue)
                    Amrotised_DiscountJournalEntry(transaction, glMapping, bookingInfo, calc, journal);

            //if(transaction.Price == 100)
                if (transaction.Consideration == transaction.FaceValue)
                    Armotised_AtPar_JournalEntry(transaction, glMapping, bookingInfo, calc, journal);

            //if (transaction.Price > 100)
            if (transaction.Consideration > transaction.FaceValue)
                Armotised_PremiumJournalEntry(transaction, glMapping, bookingInfo, calc, journal);

            journal.ValidateJournal(user);

            journal.valueDate = transaction.ValueDate;
            journal.isFuture = transaction.IsFutureTransaction;

            var journalResponse = await _journalPostService.PostJournal(journal, user, token);

            transaction.JournalPayload = System.Text.Json.JsonSerializer.Serialize(journal);
            transaction.JournalResponse = System.Text.Json.JsonSerializer.Serialize(journalResponse);
            transaction.TransactionId = journalResponse?.value?.transactionId;
            transaction.CustomerAccountNumber = accountingInfo.portfolio?.AccountNumber;
            transaction.BankInternalAccount = glMapping.CBN_NostroAccount;
        }

        private static void Amrotised_DiscountJournalEntry(SecurityTransaction transaction, Domain.Entities.GLMapping.PortfolioCategory glMapping, SecurityBooking bookingInfo, BondCalculationFeature.Model.CalcInvestmentBondResponse calc, JournalPostModel journal)
        {
            /*
                Armotized Discount
                DR: FaceValueAccount
                DR: CouponRecievableAccount
                CR: Discount_PremiumAccount
                CR: CBN_NostroAccount
            */

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.FaceValueAccount,
                debitAmount = transaction.FaceValue,
                debitNarration = $"debit of facevalue amount for {bookingInfo.SecurityName} security"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CouponRecievableAccount,
                debitAmount = AsPositive( calc.CouponReceivable),
                debitNarration = $"debit Coupon receivable amount for {bookingInfo.SecurityName} security"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Discount_PremiumAccount,
                creditAmount = AsPositive(calc.DiscountPremiumAmount),
                creditNarration = $"credit Premium/Discount amount of {bookingInfo.SecurityName} security"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = transaction.Consideration,
                creditNarration = $"credit Consideration amount of {bookingInfo.SecurityName} security"
            });
        }

        private static void Armotised_PremiumJournalEntry(SecurityTransaction transaction, Domain.Entities.GLMapping.PortfolioCategory glMapping, SecurityBooking bookingInfo, BondCalculationFeature.Model.CalcInvestmentBondResponse calc, JournalPostModel journal)
        {
            /*
               Armotized At Premium
               DR: FaceValueAccount
               DR: CouponRecievableAccount
               DR: Discount_PremiumAccount
               CR: CBN_NostroAccount
             */

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.FaceValueAccount,
                debitAmount = AsPositive(transaction.FaceValue),
                debitNarration = $"debit facevalue amount for {bookingInfo.SecurityName} security"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CouponRecievableAccount,
                debitAmount = AsPositive(calc.CouponReceivable),
                debitNarration = $"debit Coupon receivable amount for {bookingInfo.SecurityName} security"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.Discount_PremiumAccount,
                debitAmount = AsPositive(calc.DiscountPremiumAmount),
                debitNarration = $"debit Premium/Discount amount for {bookingInfo.SecurityName} security"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = transaction.Consideration,
                creditNarration = $"credit Consideration amount of {bookingInfo.SecurityName} security "
            });
        }

        private static void Armotised_AtPar_JournalEntry(SecurityTransaction transaction, Domain.Entities.GLMapping.PortfolioCategory glMapping, SecurityBooking bookingInfo, BondCalculationFeature.Model.CalcInvestmentBondResponse calc, JournalPostModel journal)
        {
            /*
                Armotized At PAR
                DR: FaceValueAccount
                DR: CouponRecievableAccount
                CR: CBN_NostroAccount
            */

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.FaceValueAccount,
                debitAmount = AsPositive(transaction.FaceValue),
                debitNarration = $"debit facevalue amount for {bookingInfo.SecurityName} security"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CouponRecievableAccount,
                debitAmount = AsPositive(calc.CouponReceivable),
                debitNarration = $"debit Coupon receivable amount for {bookingInfo.SecurityName} security"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = AsPositive(transaction.Consideration),
                creditNarration = $"credit Consideration amount of {bookingInfo.SecurityName} security"
            });
        }
    }
}
