using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure.Migrations;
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

        public async Task Amortised_Buy(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token)
        {
            var accountingInfo = await Initialize(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;

            //var calc = _calculator.AllBondCalc(new()
            //{
            //    CleanPrice = bookingInfo.Price,
            //    FaceValue = bookingInfo.FaceValue,
            //    CouponRate = productInfo.CouponRate.Value,
            //    Interval = productInfo.CouponFrequency.Value,

            //    ValueDate = bookingInfo.ValueDate,
            //    MaturityDate = productInfo.MaturityDate,

            //}).Data;

            var calc = _calculator.AllBondCalc(new()
            {
                CleanPrice = transaction.Price,
                FaceValue = transaction.FaceValue,
                CouponRate = productInfo.CouponRate.Value,
                Interval = productInfo.CouponFrequency.Value,

                ValueDate = transaction.ValueDate,
                MaturityDate = productInfo.MaturityDate,

            }).Data;

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Purchase for {bookingInfo.SecurityCode}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                requestId = transaction.JournalPostingReference
            };

            if(transaction.Price < 100)
               Amrotised_DiscountJournalEntry(transaction, glMapping, bookingInfo, calc, journal);

            if(transaction.Price == 100)
                Armotised_AtPar_JournalEntry(transaction, glMapping, bookingInfo, calc, journal);

            if (transaction.Price > 100)
                Armotised_PremiumJournalEntry(transaction, glMapping, bookingInfo, calc, journal);

            journal.ValidateJournal(user);

            var journalResponse = await _journalPostService.PostJournal(journal, user, token);

            
            if (transaction != null)
            {
                transaction.JournalPayload = System.Text.Json.JsonSerializer.Serialize(journal);
                transaction.JournalResponse = System.Text.Json.JsonSerializer.Serialize(journalResponse);
                transaction.TransactionId = journalResponse?.value?.transactionId;
                transaction.CustomerAccountNumber = accountingInfo.portfolio?.AccountNumber;
                transaction.BankInternalAccount = glMapping.CBN_NostroAccount;
            }


        }

        private static void Amrotised_DiscountJournalEntry(SecurityTransaction transaction, Domain.Entities.GLMapping.PortfolioCategory glMapping, SecurityBooking bookingInfo, BondCalculationFeature.Model.CalcInvestmentBondResponse calc, JournalPostModel journal)
        {
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.FaceValueAccount,
                debitAmount = transaction.FaceValue,
                debitNarration = $"Debit of facevalue for {bookingInfo.SecurityName} security"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CouponRecievableAccount,
                debitAmount = AsPositive( calc.CouponReceivable),
                debitNarration = $"Coupon receivable for {bookingInfo.SecurityName} security"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Discount_PremiumAccount,
                creditAmount = AsPositive(calc.DiscountPremiumAmount),
                creditNarration = $"Premium/Discount"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = transaction.Consideration,
                creditNarration = $"Consideration"
            });
        }

        private static void Armotised_PremiumJournalEntry(SecurityTransaction transaction, Domain.Entities.GLMapping.PortfolioCategory glMapping, SecurityBooking bookingInfo, BondCalculationFeature.Model.CalcInvestmentBondResponse calc, JournalPostModel journal)
        {
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.FaceValueAccount,
                debitAmount = AsPositive(transaction.FaceValue),
                debitNarration = $"Debit of facevalue for {bookingInfo.SecurityName} security"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CouponRecievableAccount,
                debitAmount = AsPositive(calc.CouponReceivable),
                debitNarration = $"Coupon receivable for {bookingInfo.SecurityName} security"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.Discount_PremiumAccount,
                debitAmount = AsPositive(calc.DiscountPremiumAmount),
                debitNarration = $"Premium/Discount"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = transaction.Consideration,
                creditNarration = $"Consideration"
            });
        }

      
        private static void Armotised_AtPar_JournalEntry(SecurityTransaction transaction, Domain.Entities.GLMapping.PortfolioCategory glMapping, SecurityBooking bookingInfo, BondCalculationFeature.Model.CalcInvestmentBondResponse calc, JournalPostModel journal)
        {           

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.FaceValueAccount,
                debitAmount = AsPositive(transaction.FaceValue),
                debitNarration = $"Debit of facevalue for {bookingInfo.SecurityName} security"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CouponRecievableAccount,
                debitAmount = AsPositive(calc.CouponReceivable),
                debitNarration = $"Coupon receivable for {bookingInfo.SecurityName} security"
            });



            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = AsPositive(transaction.Consideration),
                creditNarration = $"Consideration"
            });
        }
    }
}
