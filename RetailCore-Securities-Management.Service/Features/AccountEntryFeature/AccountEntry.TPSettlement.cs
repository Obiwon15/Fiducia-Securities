using Azure.Core;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Identity.Client;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.AccountEntryFeature
{
    public partial class AccountEntry
    {
        public async Task DebitAccount(string accountNumber, decimal amount, string narration, string currency = "NGN")
        {
            if (amount <= 0)
                throw new ValidationException("Debit amount must be greater than 0");

            JournalPostModel journal = new()
            {
                currencyCode = currency,
                reconciliationRemarks = narration,
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
            };

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = accountNumber,
                debitAmount = amount,
                debitNarration = narration
            });

            journal.ValidateJournal(null);
            await _journalPostService.PostJournal(journal, null, null);
        }

        public async Task CreditAccount(string accountNumber, decimal amount, string narration, string currency = "NGN")
        {
            if (amount <= 0)
                throw new ValidationException("Credit amount must be greater than 0");

            JournalPostModel journal = new()
            {
                currencyCode = currency,
                reconciliationRemarks = narration,
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
            };

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = accountNumber,
                creditAmount = amount,
                creditNarration = narration
            });

            journal.ValidateJournal(null);
            await _journalPostService.PostJournal(journal, null, null);
        }

        public async Task HandleTPSettlementTradeAccounting(
            string customerAccountNumber,
            string bankInternalAccount,
            string bankCommissionAccount,
            string bankFmdqAccount,
            decimal consideration,
            //decimal commission,
            decimal fmdqCharge,
             decimal buyConsideration,
            decimal sellConsideration,
            // TradeDirection tradeDirection,
            string securityName,
            bool isInterestBearing,
            string transactionReference,
            AppUser user,
            string currency = "NGN")
        {
            if (isInterestBearing)
            {
                await HandleInterestBearingTPSettlementTrade(
                    customerAccountNumber,
                    bankInternalAccount,
                    bankCommissionAccount,
                    bankFmdqAccount,
                    //consideration,
                    //commission,
                    fmdqCharge,
                    buyConsideration,
                    sellConsideration,
                    //tradeDirection,
                    securityName,
                    transactionReference,
                    user,
                    currency);
            }
            else
            {
                await HandleDiscountTPSettlementTrade(
                    customerAccountNumber,
                    bankInternalAccount,
                    bankCommissionAccount,
                   // consideration,
                    //commission,
                     buyConsideration,
                    sellConsideration,
                    //tradeDirection,
                    securityName,
                    transactionReference,
                    user,
                    currency);
            }
        }

        private async Task HandleInterestBearingTPSettlementTrade(
            string customerAccountNumber,
            string bankInternalAccount,
            string bankCommissionAccount,
            string bankFmdqAccount,
            //decimal consideration,
            //decimal commission,
            decimal fmdqCharge,
            decimal buyConsideration,
            decimal sellConsideration,
            string securityName,
            string transactionReference,
            AppUser user,
            string currency)
        {
            decimal profitOrLoss = sellConsideration - buyConsideration;

            bool isProfit = profitOrLoss > 0;
            bool isLoss = profitOrLoss < 0;

            if (isProfit)
            {
                JournalPostModel commissionJournal = new()
                {
                    currencyCode = currency,
                    reconciliationRemarks = $"Commission for {securityName} purchase - Ref: {transactionReference}",
                    transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                };
                commissionJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, /*debitAmount = commission,*/ debitNarration = $"Commission for {securityName} purchase" });
                commissionJournal.AddCreditEntry(new() { creditAccountNumber = bankCommissionAccount, /*creditAmount = commission,*/ creditNarration = $"Commission received for {securityName} purchase" });
                commissionJournal.ValidateJournal(user);
                await _journalPostService.PostJournal(commissionJournal, null, null);

                JournalPostModel fmdqJournal = new()
                {
                    currencyCode = currency,
                    reconciliationRemarks = $"SEC & FMDQ Charges for {securityName} purchase - Ref: {transactionReference}",
                    transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                };
                fmdqJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = fmdqCharge, debitNarration = $"SEC & FMDQ Charges for {securityName} purchase" });
                fmdqJournal.AddCreditEntry(new() { creditAccountNumber = bankFmdqAccount, creditAmount = fmdqCharge, creditNarration = $"SEC & FMDQ Charges received for {securityName}" });
                fmdqJournal.ValidateJournal(user);
                await _journalPostService.PostJournal(fmdqJournal, null, null);

                JournalPostModel considerationJournal = new()
                {
                    currencyCode = currency,
                    reconciliationRemarks = $"Consideration for {securityName} purchase - Ref: {transactionReference}",
                    transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                };
                considerationJournal.AddDebitEntry(new() { debitAccountNumber = bankInternalAccount, debitAmount = profitOrLoss, debitNarration = $"Profit on sale of {securityName} purchase" });
                considerationJournal.AddCreditEntry(new() { creditAccountNumber = customerAccountNumber, creditAmount = profitOrLoss, creditNarration = $"Customer credited for profit on { securityName} purchase" });
                considerationJournal.ValidateJournal(user);
                await _journalPostService.PostJournal(considerationJournal, null, null);
            }
            else
            {
                JournalPostModel commissionJournal = new()
                {
                    currencyCode = currency,
                    reconciliationRemarks = $"Commission for {securityName} sale - Ref: {transactionReference}",
                    transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                };
                commissionJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, /*debitAmount = commission,*/ debitNarration = $"Commission for {securityName} sale" });
                commissionJournal.AddCreditEntry(new() { creditAccountNumber = bankCommissionAccount, /*creditAmount = commission,*/ creditNarration = $"Commission received for {securityName} sale" });
                commissionJournal.ValidateJournal(user);
                await _journalPostService.PostJournal(commissionJournal, null, null);

                JournalPostModel fmdqJournal = new()
                {
                    currencyCode = currency,
                    reconciliationRemarks = $"SEC & FMDQ Charges for {securityName} sale - Ref: {transactionReference}",
                    transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                };
                fmdqJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = fmdqCharge, debitNarration = $"SEC & FMDQ Charges for {securityName} sale" });
                fmdqJournal.AddCreditEntry(new() { creditAccountNumber = bankFmdqAccount, creditAmount = fmdqCharge, creditNarration = $"SEC & FMDQ Charges received for {securityName}" });
                fmdqJournal.ValidateJournal(user);
                await _journalPostService.PostJournal(fmdqJournal, null, null);

                JournalPostModel considerationJournal = new()
                {
                    currencyCode = currency,
                    reconciliationRemarks = $"Consideration for {securityName} sale - Ref: {transactionReference}",
                    transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                };
                considerationJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = profitOrLoss, debitNarration = $"Customer debited for loss on {securityName}" });
                considerationJournal.AddCreditEntry(new() { creditAccountNumber = bankInternalAccount, creditAmount = profitOrLoss, creditNarration = $"Loss credited to pool Account for  {securityName} sale" });
                considerationJournal.ValidateJournal(user);
                await _journalPostService.PostJournal(considerationJournal, null, null);
            }
        }

        private async Task HandleDiscountTPSettlementTrade(
            string customerAccountNumber,
            string bankInternalAccount,
            string bankCommissionAccount,
            //decimal consideration,
            //decimal commission,
            //TradeDirection tradeDirection,
            decimal buyConsideration,
            decimal sellConsideration,
            string securityName,
            string transactionReference,
            AppUser user,
            string currency)
        {
            decimal profitOrLoss = sellConsideration - buyConsideration;

            bool isProfit = profitOrLoss > 0;
            bool isLoss = profitOrLoss < 0;

            if (isProfit)
            {
                JournalPostModel commissionJournal = new()
                {
                    currencyCode = currency,
                    reconciliationRemarks = $"Commission for {securityName} purchase - Ref: {transactionReference}",
                    transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                };
                commissionJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, /*debitAmount = commission,*/ debitNarration = $"Commission for {securityName} purchase" });
                commissionJournal.AddCreditEntry(new() { creditAccountNumber = bankCommissionAccount, /*creditAmount = commission,*/ creditNarration = $"Commission received for {securityName} purchase" });
                commissionJournal.ValidateJournal(user);
                await _journalPostService.PostJournal(commissionJournal, null, null);

                JournalPostModel considerationJournal = new()
                {
                    currencyCode = currency,
                    reconciliationRemarks = $"Consideration for {securityName} purchase - Ref: {transactionReference}",
                    transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                };
                considerationJournal.AddDebitEntry(new() { debitAccountNumber = bankInternalAccount, debitAmount = profitOrLoss, debitNarration = $"Profit on sale of {securityName}" });
                considerationJournal.AddCreditEntry(new() { creditAccountNumber = customerAccountNumber, creditAmount = profitOrLoss, creditNarration = $"Customer credited for profit on {securityName}" });
                considerationJournal.ValidateJournal(user);
                await _journalPostService.PostJournal(considerationJournal, null, null);
            }
            else
            {
                JournalPostModel commissionJournal = new()
                {
                    currencyCode = currency,
                    reconciliationRemarks = $"Commission for {securityName} sale - Ref: {transactionReference}",
                    transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                };
                commissionJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, /*debitAmount = commission,*/ debitNarration = $"Commission for {securityName}" });
                commissionJournal.AddCreditEntry(new() { creditAccountNumber = bankCommissionAccount, /*creditAmount = commission,*/ creditNarration = $"Commission received for {securityName}" });
                commissionJournal.ValidateJournal(user);
                await _journalPostService.PostJournal(commissionJournal, null, null);

                JournalPostModel considerationJournal = new()
                {
                    currencyCode = currency,
                    reconciliationRemarks = $"Consideration for {securityName} sale - Ref: {transactionReference}",
                    transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                };
                considerationJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = profitOrLoss, debitNarration = $"Customer debited for loss on {securityName}" });
                considerationJournal.AddCreditEntry(new() { creditAccountNumber = bankInternalAccount, creditAmount = profitOrLoss, creditNarration = $"Loss credited to pool Account for {securityName}" });
                considerationJournal.ValidateJournal(user);
                await _journalPostService.PostJournal(considerationJournal, null, null);
            }
        }
    }
}
