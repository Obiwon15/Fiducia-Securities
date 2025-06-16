using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using System.ComponentModel.DataAnnotations;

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

        public async Task HandleSoloTradeAccounting(
            string customerAccountNumber,
            string bankInternalAccount,      
            string bankCommissionAccount,    
            string bankFmdqAccount,          
            decimal consideration,
            decimal commission,
            decimal fmdqCharge,
            TradeDirection tradeDirection,
            string securityName,
            bool isInterestBearing,
            string transactionReference,
            AppUser user,
            string currency = "NGN")
        {
            if (isInterestBearing)
            {
                await HandleInterestBearingSoloTrade(
                    customerAccountNumber,
                    bankInternalAccount,
                    bankCommissionAccount,
                    bankFmdqAccount,
                    consideration,
                    commission,
                    fmdqCharge,
                    tradeDirection,
                    securityName,
                    transactionReference,
                    user,
                    currency);
            }
            else
            {
                await HandleDiscountSoloTrade(
                    customerAccountNumber,
                    bankInternalAccount,
                    bankCommissionAccount,
                    consideration,
                    commission,
                    tradeDirection,
                    securityName,
                    transactionReference,
                    user,
                    currency);
            }
        }

        private async Task HandleInterestBearingSoloTrade(
            string customerAccountNumber,
            string bankInternalAccount,
            string bankCommissionAccount,
            string bankFmdqAccount,
            decimal consideration,
            decimal commission,
            decimal fmdqCharge,
            TradeDirection tradeDirection,
            string securityName,
            string transactionReference,
            AppUser user,
            string currency)
        {
            if (tradeDirection == TradeDirection.Buy)
            {
                JournalPostModel commissionJournal = new()
                {
                    currencyCode = currency,
                    reconciliationRemarks = $"Commission for {securityName} purchase - Ref: {transactionReference}",
                    transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                };
                commissionJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = commission, debitNarration = $"Commission for {securityName} purchase" });
                commissionJournal.AddCreditEntry(new() { creditAccountNumber = bankCommissionAccount, creditAmount = commission, creditNarration = $"Commission received for {securityName} purchase" });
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
                considerationJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = consideration, debitNarration = $"Consideration for {securityName} purchase" });
                considerationJournal.AddCreditEntry(new() { creditAccountNumber = bankInternalAccount, creditAmount = consideration, creditNarration = $"Consideration received for {securityName} purchase" });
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
                commissionJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = commission, debitNarration = $"Commission for {securityName} sale" });
                commissionJournal.AddCreditEntry(new() { creditAccountNumber = bankCommissionAccount, creditAmount = commission, creditNarration = $"Commission received for {securityName} sale" });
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
                considerationJournal.AddDebitEntry(new() { debitAccountNumber = bankInternalAccount, debitAmount = consideration, debitNarration = $"Consideration for {securityName} sale" });
                considerationJournal.AddCreditEntry(new() { creditAccountNumber = customerAccountNumber, creditAmount = consideration, creditNarration = $"Consideration received for {securityName} sale" });
                considerationJournal.ValidateJournal(user);
                await _journalPostService.PostJournal(considerationJournal, null, null);
            }
        }

        private async Task HandleDiscountSoloTrade(
            string customerAccountNumber,
            string bankInternalAccount,
            string bankCommissionAccount,
            decimal consideration,
            decimal commission,
            TradeDirection tradeDirection,
            string securityName,
            string transactionReference,
            AppUser user,
            string currency)
        {
            if (tradeDirection == TradeDirection.Buy)
            {
                JournalPostModel commissionJournal = new()
                {
                    currencyCode = currency,
                    reconciliationRemarks = $"Commission for {securityName} purchase - Ref: {transactionReference}",
                    transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                };
                commissionJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = commission, debitNarration = $"Commission for {securityName} purchase" });
                commissionJournal.AddCreditEntry(new() { creditAccountNumber = bankCommissionAccount, creditAmount = commission, creditNarration = $"Commission received for {securityName} purchase" });
                commissionJournal.ValidateJournal(user);
                await _journalPostService.PostJournal(commissionJournal, null, null);

                JournalPostModel considerationJournal = new()
                {
                    currencyCode = currency,
                    reconciliationRemarks = $"Consideration for {securityName} purchase - Ref: {transactionReference}",
                    transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                };
                considerationJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = consideration, debitNarration = $"Consideration for {securityName} purchase" });
                considerationJournal.AddCreditEntry(new() { creditAccountNumber = bankInternalAccount, creditAmount = consideration, creditNarration = $"Consideration received for {securityName} purchase" });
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
                commissionJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = commission, debitNarration = $"Commission for {securityName} sale" });
                commissionJournal.AddCreditEntry(new() { creditAccountNumber = bankCommissionAccount, creditAmount = commission, creditNarration = $"Commission received for {securityName} sale" });
                commissionJournal.ValidateJournal(user);
                await _journalPostService.PostJournal(commissionJournal, null, null);

                JournalPostModel considerationJournal = new()
                {
                    currencyCode = currency,
                    reconciliationRemarks = $"Consideration for {securityName} sale - Ref: {transactionReference}",
                    transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                };
                considerationJournal.AddDebitEntry(new() { debitAccountNumber = bankInternalAccount, debitAmount = consideration, debitNarration = $"Consideration for {securityName} sale" });
                considerationJournal.AddCreditEntry(new() { creditAccountNumber = customerAccountNumber, creditAmount = consideration, creditNarration = $"Consideration received for {securityName} sale" });
                considerationJournal.ValidateJournal(user);
                await _journalPostService.PostJournal(considerationJournal, null, null);
            }
        }
    }
} 