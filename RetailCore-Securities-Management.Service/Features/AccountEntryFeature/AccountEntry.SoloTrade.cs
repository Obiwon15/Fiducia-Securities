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
            string currency)
        {
            if (tradeDirection == TradeDirection.Buy)
            {
        
                await DebitAccount(customerAccountNumber, commission, 
                    $"Commission for {securityName} purchase - Ref: {transactionReference}", currency);
                await DebitAccount(customerAccountNumber, fmdqCharge, 
                    $"SEC & FMDQ Charges for {securityName} purchase - Ref: {transactionReference}", currency);
                await DebitAccount(customerAccountNumber, consideration, 
                    $"Consideration for {securityName} purchase - Ref: {transactionReference}", currency);

                await CreditAccount(bankCommissionAccount, commission, 
                    $"Commission received for {securityName} purchase - Ref: {transactionReference}", currency);
                await CreditAccount(bankFmdqAccount, fmdqCharge, 
                    $"SEC & FMDQ Charges received for {securityName} - Ref: {transactionReference}", currency);
                await CreditAccount(bankInternalAccount, consideration, 
                    $"Consideration received for {securityName} purchase - Ref: {transactionReference}", currency);
            }
            else 
            {
    
                await DebitAccount(customerAccountNumber, commission, 
                    $"Commission for {securityName} sale - Ref: {transactionReference}", currency);
                await DebitAccount(customerAccountNumber, fmdqCharge, 
                    $"SEC & FMDQ Charges for {securityName} sale - Ref: {transactionReference}", currency);
                await CreditAccount(customerAccountNumber, consideration, 
                    $"Consideration received for {securityName} sale - Ref: {transactionReference}", currency);

          
                await DebitAccount(bankInternalAccount, consideration, 
                    $"Consideration for {securityName} sale - Ref: {transactionReference}", currency);
                await CreditAccount(bankCommissionAccount, commission, 
                    $"Commission received for {securityName} sale - Ref: {transactionReference}", currency);
                await CreditAccount(bankFmdqAccount, fmdqCharge, 
                    $"SEC & FMDQ Charges received for {securityName} - Ref: {transactionReference}", currency);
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
            string currency)
        {
            if (tradeDirection == TradeDirection.Buy)
            {
               
                await DebitAccount(customerAccountNumber, commission, 
                    $"Commission for {securityName} purchase - Ref: {transactionReference}", currency);
                await DebitAccount(customerAccountNumber, consideration, 
                    $"Consideration for {securityName} purchase - Ref: {transactionReference}", currency);

                await CreditAccount(bankCommissionAccount, commission, 
                    $"Commission received for {securityName} purchase - Ref: {transactionReference}", currency);
                await CreditAccount(bankInternalAccount, consideration, 
                    $"Consideration received for {securityName} purchase - Ref: {transactionReference}", currency);
            }
            else 
            {
       
                await DebitAccount(customerAccountNumber, commission, 
                    $"Commission for {securityName} sale - Ref: {transactionReference}", currency);
                await CreditAccount(customerAccountNumber, consideration, 
                    $"Consideration received for {securityName} sale - Ref: {transactionReference}", currency);

                await DebitAccount(bankInternalAccount, consideration, 
                    $"Consideration for {securityName} sale - Ref: {transactionReference}", currency);
                await CreditAccount(bankCommissionAccount, commission, 
                    $"Commission received for {securityName} sale - Ref: {transactionReference}", currency);
            }
        }
    }
} 