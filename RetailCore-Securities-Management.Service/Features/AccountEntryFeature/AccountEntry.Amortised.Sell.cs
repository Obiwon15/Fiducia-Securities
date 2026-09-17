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
        #region Amortised_LongplusSell - HTM

        /// <summary>
        /// HTM (Amortised Cost) Partial/Full Sale Accounting
        /// Per HTM Spec:
        ///
        /// Pre-computation:
        ///   Ratio = FV_sold / FV_total
        ///   Premium_unwind = Premium_total × Ratio
        ///   Discount_unwind = Discount_total × Ratio
        ///   Carrying_sold = FV_sold + Premium_unwind − Discount_unwind
        ///   Clean Sale Value = FV_sold × (Sale Price / 100)
        ///   Realised Gain/Loss = Clean Sale Value − Carrying_sold
        ///
        /// Journal:
        ///   DR  Cash / Settlement              = Clean Sale Value + Accrued Interest
        ///   CR  Accrued Interest Receivable     = Accrued Interest
        ///   CR  HTM Investment – Face Value     = FV_sold
        ///   CR  Premium on HTM Securities       = Premium_unwind (if premium exists)
        ///   DR  Discount on HTM Securities      = Discount_unwind (if discount exists)
        ///   If Gain: CR Gain on Disposal (P&amp;L)
        ///   If Loss: DR Loss on Disposal (P&amp;L)
        ///
        /// Important:
        ///   - No OCI recycling (HTM has no OCI)
        ///   - No short selling allowed in HTM
        ///   - Accrued interest is never part of gain/loss
        ///   - Debits must equal credits
        /// </summary>
        public async Task Amortised_LongplusSell(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token, SecurityBooking existingPosition = null)
        {
            var accountingInfo = await Initialize(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;

            // Use existing position data if provided, otherwise use booking info
            var currentFaceValue = existingPosition?.FaceValue ?? bookingInfo.FaceValue;
            var currentPremium = existingPosition?.Premium ?? bookingInfo.Premium;
            var currentDiscount = existingPosition?.Discount ?? bookingInfo.Discount;

            // Calculate bond values for the sale
            var calc = _calculator.AllBondCalc(new()
            {
                CleanPrice = transaction.Price,
                FaceValue = -(transaction.FaceValue),
                CouponRate = productInfo.CouponRate.Value,
                Interval = productInfo.CouponFrequency.Value,
                CurrentFaceValuePostition = -currentFaceValue,
                CurrrentDiscountPremiumAmount = existingPosition?.Discount_Premium ?? bookingInfo.Discount_Premium,
                ValueDate = bookingInfo.ValueDate,
                MaturityDate = productInfo.MaturityDate,
                DayCountBasis = productInfo.CountBasis,
            }).Data;

            JournalPostModel journal = new()
            {
                currencyCode = productInfo.Currency,
                reconciliationRemarks = $"Sale of {bookingInfo.SecurityName} HTM",
                transactionSubSource = TransactionSubSource.SALEOFSECURITIES,
                requestId = transaction.JournalPostingReference
            };

            // ═══════════════════════════════════════════════════════════════════════
            // Step 1: Compute Sale Ratio
            // ═══════════════════════════════════════════════════════════════════════
            var saleRatio = transaction.FaceValue / currentFaceValue;

            // ═══════════════════════════════════════════════════════════════════════
            // Step 2: Pro-Rata Premium & Discount Unwind
            // ═══════════════════════════════════════════════════════════════════════
            var premiumUnwind = currentPremium * saleRatio;
            var discountUnwind = currentDiscount * saleRatio;

            // ═══════════════════════════════════════════════════════════════════════
            // Step 3: Carrying Amount of Portion Sold
            // Carrying_sold = FV_sold + Premium_unwind − Discount_unwind
            // ═══════════════════════════════════════════════════════════════════════
            var carryingSold = transaction.FaceValue + premiumUnwind - discountUnwind;

            // ═══════════════════════════════════════════════════════════════════════
            // Step 4: Clean Sale Value & Accrued Interest
            // ═══════════════════════════════════════════════════════════════════════
            var cleanSaleValue = AsPositive(transaction.FaceValue) * (transaction.Price / 100);
            var accruedInterest = AsPositive(calc.CouponReceivable);

            // ═══════════════════════════════════════════════════════════════════════
            // Step 5: Realised Gain / Loss
            // Gain/Loss = Clean Sale Value − Carrying_sold
            // ═══════════════════════════════════════════════════════════════════════
            var gainLoss = cleanSaleValue - carryingSold;

            // SEC-277: persist realized P&L on the sell transaction so the dashboard reads AMC/HTM
            // long-sale realized (via RealizedPlByBookingAsync); a long sale creates no closed Sell booking.
            transaction.RealizedPL = gainLoss;

            // ═══════════════════════════════════════════════════════════════════════
            // JOURNAL ENTRIES
            // ═══════════════════════════════════════════════════════════════════════

            // DR: Cash / Settlement = Clean Sale Value + Accrued Interest
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CBN_NostroAccount,
                debitAmount = cleanSaleValue + accruedInterest,
                debitNarration = $"Sale Proceeds + Accrued Interest, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
            });

            // CR: Accrued Interest Receivable = Accrued Interest
            if (accruedInterest > 0)
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.CouponRecievableAccount,
                    creditAmount = accruedInterest,
                    creditNarration = $"Accrued Interest Receivable, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                });
            }

            // CR: HTM Investment – Face Value = FV_sold
            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.FaceValueAccount,
                creditAmount = AsPositive(transaction.FaceValue),
                creditNarration = $"HTM Investment Face Value derecognition, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
            });

            // CR: Premium on HTM Securities = Premium_unwind (if premium exists)
            if (premiumUnwind > 0)
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.Discount_PremiumAccount,
                    creditAmount = AsPositive(premiumUnwind),
                    creditNarration = $"Premium Unwind on Sale, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                });
            }

            // DR: Discount on HTM Securities = Discount_unwind (if discount exists)
            if (discountUnwind > 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.Discount_PremiumAccount,
                    debitAmount = AsPositive(discountUnwind),
                    debitNarration = $"Discount Unwind on Sale, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                });
            }

            // Realised Gain/Loss
            if (gainLoss > 0)
            {
                // CR: Gain on Disposal (P&L)
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.PorLAccount,
                    creditAmount = AsPositive(gainLoss),
                    creditNarration = $"Realised Gain on Disposal, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                });
            }
            else if (gainLoss < 0)
            {
                // DR: Loss on Disposal (P&L)
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.PorLAccount,
                    debitAmount = AsPositive(gainLoss),
                    debitNarration = $"Realised Loss on Disposal, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                });
            }

            // Customer-specific entries (mirror cash movement to customer account)
            if (bookingInfo.BookingType == BookingType.Customer)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = accountingInfo.portfolio.AccountNumber,
                    debitAmount = AsPositive(cleanSaleValue + accruedInterest),
                    debitNarration = $"Customer Sale Debit, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                });

                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.CBN_NostroAccount,
                    creditAmount = AsPositive(cleanSaleValue + accruedInterest),
                    creditNarration = $"Customer Sale Credit, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                });
            }

            journal.ValidateJournal(user);
            journal.valueDate = transaction.ValueDate;
            journal.isFuture = transaction.IsFutureTransaction;

            var journalResponse = await _journalPostService.PostJournal(journal, user, token);

            // Store pro-rata amounts on transaction for portfolio state update
            transaction.Premium = premiumUnwind;
            transaction.Discount = discountUnwind;

            transaction.JournalPayload = System.Text.Json.JsonSerializer.Serialize(journal);
            transaction.JournalResponse = System.Text.Json.JsonSerializer.Serialize(journalResponse);
            transaction.TransactionId = journalResponse?.value?.transactionId;
            transaction.CustomerAccountNumber = accountingInfo.portfolio?.AccountNumber;
            transaction.BankInternalAccount = glMapping.CBN_NostroAccount;
        }

        #endregion
    }
}
