using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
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
        /// Corporate Coupon Payment Accounting (applies to all portfolio types including HTM)
        /// Per HTM Spec / Generic Coupon Flow:
        ///   DR  Cash / Settlement (Nostro)      = Coupon Amount
        ///   CR  Accrued Interest Receivable      = Coupon Amount
        ///
        /// The coupon receipt reverses the accrued interest that was built up via daily accruals.
        /// For HTM: Coupon Amount = FV_total × Coupon Rate × DCF (for the coupon period)
        /// </summary>
        public async Task Corporate_CouponPay(Guid bookingId, AppUser user, decimal amount, string token)
        {
            var accountingInfo = await Initialize(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Coupon payment corporate action for {bookingInfo.SecurityCode}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
            };

            // DR: Cash / Settlement = Coupon Amount (cash received from issuer)
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CBN_NostroAccount,
                debitAmount = amount,
                debitNarration = $"Coupon received for {bookingInfo.SecurityName}"
            });

            // CR: Accrued Interest Receivable = Coupon Amount (reverse accrued balance)
            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CouponRecievableAccount,
                creditAmount = amount,
                creditNarration = $"Coupon receivable reversal for {bookingInfo.SecurityName}"
            });

            journal.ValidateJournal(user);

            var journalResponse = await _journalPostService.PostJournal(journal, user, token);
        }

        /// <summary>
        /// Customer Coupon Payment Accounting (distributes coupon to customer accounts)
        /// Per HTM / Generic Coupon Flow:
        ///   DR  Cash / Settlement (Nostro)    = Total Coupon Amount
        ///   CR  Customer Account 1            = Customer 1 share
        ///   CR  Customer Account 2            = Customer 2 share
        ///   ... (pro-rata across customer holdings)
        /// </summary>
        public async Task Customer_CouponPay(Guid bookingId, List<CustomerCouponPaymentList> paymentlist, AppUser user, string token)
        {
            var accountingInfo = await Initialize(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;

            decimal amount = paymentlist.Sum(c => c.RedemptionAmount);
            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Coupon payment corporate action for {bookingInfo.SecurityCode}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
            };

            // DR: Cash / Settlement (Nostro) = Total coupon amount
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CBN_NostroAccount,
                debitAmount = amount,
                debitNarration = $"Coupon received for {bookingInfo.SecurityName}"
            });

            // CR: Accrued Interest Receivable = Total coupon (reverse the bank's accrued balance)
            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CouponRecievableAccount,
                creditAmount = amount,
                creditNarration = $"Coupon receivable reversal for {bookingInfo.SecurityName}"
            });

            // Customer distribution: DR Nostro, CR each customer account
            foreach (var payment in paymentlist)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.CBN_NostroAccount,
                    debitAmount = payment.RedemptionAmount,
                    debitNarration = $"Coupon distribution to {payment.CustomerName}"
                });

                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = payment.AccountNumber,
                    creditAmount = payment.RedemptionAmount,
                    creditNarration = $"Coupon payment {payment.CustomerName}"
                });
            }

            journal.ValidateJournal(user);

            var journalResponse = await _journalPostService.PostJournal(journal, user, token);
        }
    }
}
