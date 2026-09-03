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
        /// <summary>
        /// HTM (Amortised Cost) Daily EIR-Based Interest Accrual
        /// Per HTM Spec:
        ///
        /// At each accrual date:
        ///   Effective Interest Income = Opening Carrying Amount × Portfolio EIR × DCF
        ///   Coupon Accrual = FV_total × Coupon Rate × DCF
        ///   Amortisation Component = Effective Interest − Coupon Accrual
        ///
        /// If portfolio at premium: Carrying amount decreases gradually
        /// If portfolio at discount: Carrying amount increases gradually
        ///
        /// Journal:
        ///   DR  Accrued Interest Receivable = Daily Effective Interest
        ///   CR  Interest Income (EIR-based)  = Daily Effective Interest
        ///
        /// Note: The amortisation component (premium amortisation or discount accretion)
        /// is implicit in the EIR method - it is the difference between effective interest
        /// and coupon accrual. No separate journal entry is needed for amortisation as it
        /// is embedded in the carrying amount update.
        /// </summary>
        public async Task Amortised_DailyAccrual(Guid bookingId, AppUser user, decimal dailyEffectiveInterest, string token)
        {
            var accountingInfo = await Initialize(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;

            JournalPostModel journal = new()
            {
                currencyCode = productInfo.Currency,
                reconciliationRemarks = $"HTM Daily EIR Accrual for {bookingInfo.SecurityCode}",
                transactionSubSource = TransactionSubSource.DEPOSITINTERESTACCRUAL,
                requestId = $"ACCR_{bookingId}_{DateOnly.FromDateTime(DateTime.UtcNow):yyyyMMdd}"
            };

            // DR: Accrued Interest Receivable = Daily Effective Interest
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CouponRecievableAccount,
                debitAmount = AsPositive(dailyEffectiveInterest),
                debitNarration = $"HTM EIR Accrual, {bookingInfo.SecurityName}"
            });

            // CR: Interest Income (EIR-based) = Daily Effective Interest
            // Use InterestIncomeAccount if available, fall back to PorLAccount
            var incomeAccount = !string.IsNullOrEmpty(glMapping.InterestIncomeAccount)
                ? glMapping.InterestIncomeAccount
                : glMapping.PorLAccount;

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = incomeAccount,
                creditAmount = AsPositive(dailyEffectiveInterest),
                creditNarration = $"HTM EIR Interest Income, {bookingInfo.SecurityName}"
            });

            journal.ValidateJournal(user);
            journal.valueDate = DateOnly.FromDateTime(DateTime.UtcNow);

            var journalResponse = await _journalPostService.PostJournal(journal, user, token);
        }
    }
}
