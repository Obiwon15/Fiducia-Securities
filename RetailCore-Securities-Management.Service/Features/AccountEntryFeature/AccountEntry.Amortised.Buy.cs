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
        /// <summary>
        /// HTM (Amortised Cost) Buy Accounting
        /// Per HTM Spec:
        ///
        /// At Premium (Price > 100):
        ///   DR  HTM Investment – Face Value       = FV
        ///   DR  Premium on HTM Securities          = Premium (CleanValue − FV)
        ///   DR  Accrued Interest Receivable         = AI
        ///   CR  Cash / Settlement (Nostro)          = CleanValue + AI
        ///
        /// At Discount (Price &lt; 100):
        ///   DR  HTM Investment – Face Value       = FV
        ///   DR  Accrued Interest Receivable         = AI
        ///   CR  Discount on HTM Securities          = Discount (FV − CleanValue)
        ///   CR  Cash / Settlement (Nostro)          = CleanValue + AI
        ///
        /// At Par (Price = 100):
        ///   DR  HTM Investment – Face Value       = FV
        ///   DR  Accrued Interest Receivable         = AI
        ///   CR  Cash / Settlement (Nostro)          = FV + AI
        ///
        /// Rule: Accrued interest paid on purchase is separated and is never income.
        /// Rule: Transaction costs are capitalised into carrying amount.
        /// </summary>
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

            if (transaction.Price < 100)
                Amortised_DiscountJournalEntry(transaction, glMapping, bookingInfo, calc, journal);
            else if (transaction.Price == 100)
                Amortised_AtPar_JournalEntry(transaction, glMapping, bookingInfo, calc, journal);
            else
                Amortised_PremiumJournalEntry(transaction, glMapping, bookingInfo, calc, journal);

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

        /// <summary>
        /// HTM Buy at Discount (Price &lt; 100)
        /// DR  HTM Investment – Face Value = FV
        /// DR  Accrued Interest Receivable  = AI
        /// CR  Discount on HTM Securities   = FV − CleanValue
        /// CR  Cash / Settlement            = CleanValue + AI
        /// </summary>
        private static void Amortised_DiscountJournalEntry(SecurityTransaction transaction, Domain.Entities.GLMapping.PortfolioCategory glMapping, SecurityBooking bookingInfo, CalcInvestmentBondResponse calc, JournalPostModel journal)
        {
            var faceValue = AsPositive(transaction.FaceValue);
            var cleanValue = faceValue * (transaction.Price / 100);
            var discount = faceValue - cleanValue;
            var accruedInterest = AsPositive(calc.CouponReceivable);

            // DR: HTM Investment – Face Value = FV (full face value)
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.FaceValueAccount,
                debitAmount = faceValue,
                debitNarration = $"HTM Investment Face Value, {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
            });

            // DR: Accrued Interest Receivable = AI
            if (accruedInterest > 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.CouponRecievableAccount,
                    debitAmount = accruedInterest,
                    debitNarration = $"Accrued Interest Receivable, {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
                });
            }

            // CR: Discount on HTM Securities = FV − CleanValue
            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Discount_PremiumAccount,
                creditAmount = discount,
                creditNarration = $"Discount on HTM Securities, {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
            });

            // CR: Cash / Settlement = CleanValue + AI
            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = cleanValue + accruedInterest,
                creditNarration = $"Settlement, {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
            });
        }

        /// <summary>
        /// HTM Buy at Premium (Price > 100)
        /// DR  HTM Investment – Face Value  = FV
        /// DR  Premium on HTM Securities    = CleanValue − FV
        /// DR  Accrued Interest Receivable  = AI
        /// CR  Cash / Settlement            = CleanValue + AI
        /// </summary>
        private static void Amortised_PremiumJournalEntry(SecurityTransaction transaction, Domain.Entities.GLMapping.PortfolioCategory glMapping, SecurityBooking bookingInfo, CalcInvestmentBondResponse calc, JournalPostModel journal)
        {
            var faceValue = AsPositive(transaction.FaceValue);
            var cleanValue = faceValue * (transaction.Price / 100);
            var premium = cleanValue - faceValue;
            var accruedInterest = AsPositive(calc.CouponReceivable);

            // DR: HTM Investment – Face Value = FV (full face value)
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.FaceValueAccount,
                debitAmount = faceValue,
                debitNarration = $"HTM Investment Face Value, {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
            });

            // DR: Premium on HTM Securities = CleanValue − FV
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.Discount_PremiumAccount,
                debitAmount = premium,
                debitNarration = $"Premium on HTM Securities, {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
            });

            // DR: Accrued Interest Receivable = AI
            if (accruedInterest > 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.CouponRecievableAccount,
                    debitAmount = accruedInterest,
                    debitNarration = $"Accrued Interest Receivable, {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
                });
            }

            // CR: Cash / Settlement = CleanValue + AI
            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = cleanValue + accruedInterest,
                creditNarration = $"Settlement, {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
            });
        }

        /// <summary>
        /// HTM (Amortised Cost) Additional Buy Accounting
        /// Per HTM Spec: Same journal structure as initial buy.
        /// After CAMS success:
        ///   FV_total = FV_existing + FV_new
        ///   Carrying_total = Carrying_existing + Clean Value_new
        ///   Then recompute Portfolio EIR from scratch.
        ///
        /// For Customer bookings: settlement goes to customer account instead of Nostro.
        /// </summary>
        public async Task Amortised_AdditionalBuy(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token, CalcInvestmentBondResponse calc)
        {
            var accountingInfo = await Initialize(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Additional purchase for {bookingInfo.SecurityCode} HTM",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                requestId = transaction.JournalPostingReference
            };

            var faceValue = AsPositive(transaction.FaceValue);
            var cleanValue = faceValue * (transaction.Price / 100);
            var accruedInterest = AsPositive(calc.CouponReceivable);

            // DR: HTM Investment – Face Value = FV
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.FaceValueAccount,
                debitAmount = faceValue,
                debitNarration = $"HTM Investment Face Value (Additional), {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
            });

            // Premium/Discount: separated per HTM spec
            if (transaction.Price > 100)
            {
                var premium = cleanValue - faceValue;
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.Discount_PremiumAccount,
                    debitAmount = premium,
                    debitNarration = $"Premium on HTM Securities (Additional), {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
                });
            }
            else if (transaction.Price < 100)
            {
                var discount = faceValue - cleanValue;
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.Discount_PremiumAccount,
                    creditAmount = discount,
                    creditNarration = $"Discount on HTM Securities (Additional), {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
                });
            }

            // DR: Accrued Interest Receivable = AI
            if (accruedInterest > 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.CouponRecievableAccount,
                    debitAmount = accruedInterest,
                    debitNarration = $"Accrued Interest Receivable (Additional), {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
                });
            }

            // CR: Cash / Settlement - route to customer account if customer booking
            var settlementAmount = cleanValue + accruedInterest;
            if (bookingInfo.BookingType == BookingType.CouterParty)
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.CBN_NostroAccount,
                    creditAmount = settlementAmount,
                    creditNarration = $"Settlement (Additional), {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = accountingInfo.portfolio.AccountNumber,
                    creditAmount = settlementAmount,
                    creditNarration = $"Settlement (Additional), {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
                });
            }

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

        /// <summary>
        /// HTM Buy at Par (Price = 100)
        /// DR  HTM Investment – Face Value = FV
        /// DR  Accrued Interest Receivable  = AI
        /// CR  Cash / Settlement            = FV + AI
        /// </summary>
        private static void Amortised_AtPar_JournalEntry(SecurityTransaction transaction, Domain.Entities.GLMapping.PortfolioCategory glMapping, SecurityBooking bookingInfo, CalcInvestmentBondResponse calc, JournalPostModel journal)
        {
            var faceValue = AsPositive(transaction.FaceValue);
            var accruedInterest = AsPositive(calc.CouponReceivable);

            // DR: HTM Investment – Face Value = FV
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.FaceValueAccount,
                debitAmount = faceValue,
                debitNarration = $"HTM Investment Face Value, {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
            });

            // DR: Accrued Interest Receivable = AI
            if (accruedInterest > 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.CouponRecievableAccount,
                    debitAmount = accruedInterest,
                    debitNarration = $"Accrued Interest Receivable, {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
                });
            }

            // CR: Cash / Settlement = FV + AI
            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = faceValue + accruedInterest,
                creditNarration = $"Settlement, {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
            });
        }
    }
}
