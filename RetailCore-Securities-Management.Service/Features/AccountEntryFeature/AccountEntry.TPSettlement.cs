using Azure.Core;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Identity.Client;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.AccountEntryFeature
{
    public partial class AccountEntry
    {
        public async Task DebitAccount2(string accountNumber, decimal amount, string narration, string currency = "NGN")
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

        public async Task CreditAccount2(string accountNumber, decimal amount, string narration, string currency = "NGN")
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

        public async Task<TPSTradeJournalDetails> HandleTPSettlementTradeAccounting(CustomerPortfolio customer, string customerAccountNumber, string bankInternalAccount, string bankCommissionAccount, string bankFmdqAccount, decimal consideration, decimal commission, decimal fmdqCharge, decimal secAndFmdqCharge, string secAndFmdqAccount, decimal buyConsideration, decimal sellConsideration, string securityName, bool isInterestBearing, string transactionReference, AppUser user, string groupIdentifier, string currency = "NGN") 
            => isInterestBearing ? await HandleInterestBearingTPSettlementTrade(customer, customerAccountNumber, bankInternalAccount, bankCommissionAccount, bankFmdqAccount, consideration, commission, fmdqCharge, secAndFmdqCharge, secAndFmdqAccount, buyConsideration, sellConsideration, securityName, transactionReference, user, groupIdentifier, currency) 
            : await HandleDiscountTPSettlementTrade(customer, customerAccountNumber, bankInternalAccount, bankCommissionAccount, bankFmdqAccount, fmdqCharge, commission, secAndFmdqCharge, secAndFmdqAccount, buyConsideration, sellConsideration, securityName, transactionReference, user, groupIdentifier, currency);

        private async Task<TPSTradeJournalDetails> HandleInterestBearingTPSettlementTrade(CustomerPortfolio customer, string customerAccountNumber,string bankInternalAccount,string bankCommissionAccount,string bankFmdqAccount,decimal consideration,decimal commission,decimal fmdqCharge, decimal secAndFmdqCharge, string secAndFmdqAccount, decimal buyConsideration,decimal sellConsideration,string securityName, string transactionReference,AppUser user, string groupIdentifier, string currency)
        {
            var journalDetails = new TPSTradeJournalDetails
            {
                CustomerAccountNumber = customerAccountNumber,
                BankInternalAccount = bankInternalAccount,
                BankCommissionAccount = bankCommissionAccount,
                BankFmdqAccount = bankFmdqAccount
            };

            decimal profitOrLoss = sellConsideration - buyConsideration;

            bool isProfit = profitOrLoss > 0;
            bool isLoss = profitOrLoss < 0;

            if (isProfit)
            {
                JournalPostModel considerationJournal = new()
                {
                    currencyCode = currency,
                    reconciliationRemarks = $"Consideration for {securityName} purchase - {customer.AccountName}",
                    transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                };

                considerationJournal.AddDebitEntry(new() { debitAccountNumber = bankInternalAccount, debitAmount = Math.Abs(profitOrLoss), debitNarration = $"Profit on sale of {securityName} purchase - {customer.AccountName} Group {groupIdentifier}" });
                considerationJournal.AddCreditEntry(new() { creditAccountNumber = customerAccountNumber, creditAmount = Math.Abs(profitOrLoss), creditNarration = $"Customer credited for profit on {securityName} purchase - {customer.AccountName} Group {groupIdentifier}" });
                considerationJournal.ValidateJournal(user);

                var considerationResponse = await _journalPostService.PostJournal(considerationJournal, null, null);

                journalDetails.ConsiderationJournalPayload = JsonSerializer.Serialize(considerationJournal);
                journalDetails.ConsiderationJournalResponse = JsonSerializer.Serialize(considerationResponse);
                journalDetails.ConsiderationJournalRemarks = considerationJournal.reconciliationRemarks;
                journalDetails.ConsiderationDebitNarration = considerationJournal.debitEntries.FirstOrDefault()?.debitNarration;
                journalDetails.ConsiderationCreditNarration = considerationJournal.creditEntries.FirstOrDefault()?.creditNarration;
                journalDetails.TransactionId = considerationResponse.value.transactionId;

                if (commission > 0)
                {
                    JournalPostModel commissionJournal = new()
                    {
                        currencyCode = currency,
                        reconciliationRemarks = $"Commission for {securityName} purchase - Ref: {transactionReference}",
                        transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                    };
                    
                    commissionJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = commission, debitNarration = $"TPS Group {groupIdentifier} Commission for {securityName} purchase - {customer.AccountName}" });
                    commissionJournal.AddCreditEntry(new() { creditAccountNumber = bankCommissionAccount, creditAmount = commission, creditNarration = $"TPS Group {groupIdentifier} Commission received for {securityName} purchase - {customer.AccountName}" });
                    commissionJournal.ValidateJournal(user);

                    var commissionResponse = await _journalPostService.PostJournal(commissionJournal, null, null);

                    journalDetails.CommissionJournalPayload = JsonSerializer.Serialize(commissionJournal);
                    journalDetails.CommissionJournalResponse = JsonSerializer.Serialize(commissionResponse);
                    journalDetails.CommissionJournalRemarks = commissionJournal.reconciliationRemarks;
                    journalDetails.CommissionDebitNarration = commissionJournal.debitEntries.FirstOrDefault()?.debitNarration;
                    journalDetails.CommissionCreditNarration = commissionJournal.creditEntries.FirstOrDefault()?.creditNarration;
                    journalDetails.TransactionId = commissionResponse.value.transactionId;
                }

                if (fmdqCharge > 0)
                {
                    JournalPostModel fmdqJournal = new()
                    {
                        currencyCode = currency,
                        reconciliationRemarks = $"FMDQ Charges for {securityName} purchase - Ref: {transactionReference}",
                        transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                    };
                    
                    fmdqJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = fmdqCharge, debitNarration = $"TPS Group {groupIdentifier} FMDQ Charge for {securityName} purchase - {customer.AccountName}" });
                    fmdqJournal.AddCreditEntry(new() { creditAccountNumber = bankFmdqAccount, creditAmount = fmdqCharge, creditNarration = $"TPS Group {groupIdentifier} FMDQ Charge received for {securityName} purchase - {customer.AccountName}" });
                    fmdqJournal.ValidateJournal(user);

                    var fmdqResponse = await _journalPostService.PostJournal(fmdqJournal, null, null);

                    journalDetails.FmdqJournalPayload = JsonSerializer.Serialize(fmdqJournal);
                    journalDetails.FmdqJournalResponse = JsonSerializer.Serialize(fmdqResponse);
                    journalDetails.FmdqJournalRemarks = fmdqJournal.reconciliationRemarks;
                    journalDetails.FmdqDebitNarration = fmdqJournal.debitEntries.FirstOrDefault()?.debitNarration;
                    journalDetails.FmdqCreditNarration = fmdqJournal.creditEntries.FirstOrDefault()?.creditNarration;
                    journalDetails.TransactionId = fmdqResponse.value.transactionId;
                }

                if (secAndFmdqCharge > 0)
                {
                    JournalPostModel secAndfmdqJournal = new()
                    {
                        currencyCode = currency,
                        reconciliationRemarks = $"SEC & FMDQ Charges for {securityName} purchase - Ref: {transactionReference}",
                        transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                    };

                    secAndfmdqJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = secAndFmdqCharge, debitNarration = $"TPS Group {groupIdentifier} SEC and FMDQ Charge for {securityName} purchase - {customer.AccountName}" });
                    secAndfmdqJournal.AddCreditEntry(new() { creditAccountNumber = secAndFmdqAccount, creditAmount = secAndFmdqCharge, creditNarration = $"TPS Group {groupIdentifier} SEC and FMDQ Charge received for {securityName} purchase - {customer.AccountName}" });
                    secAndfmdqJournal.ValidateJournal(user);

                    var secfmdqResponse = await _journalPostService.PostJournal(secAndfmdqJournal, null, null);

                    journalDetails.SecAndFmdqJournalPayload = JsonSerializer.Serialize(secAndfmdqJournal);
                    journalDetails.SecAndFmdqJournalResponse = JsonSerializer.Serialize(secfmdqResponse);
                    journalDetails.SecAndFmdqJournalRemarks = secAndfmdqJournal.reconciliationRemarks;
                    journalDetails.SecAndFmdqDebitNarration = secAndfmdqJournal.debitEntries.FirstOrDefault()?.debitNarration;
                    journalDetails.SecAndFmdqCreditNarration = secAndfmdqJournal.creditEntries.FirstOrDefault()?.creditNarration;
                    journalDetails.TransactionId = secfmdqResponse.value.transactionId;
                }
            }
            else
            {
                if (profitOrLoss != 0)
                {
                    JournalPostModel considerationJournal = new()
                    {
                        currencyCode = currency,
                        reconciliationRemarks = $"Consideration for {securityName} sale - Ref: {transactionReference}",
                        transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                    };
                    considerationJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = Math.Abs(profitOrLoss), debitNarration = $"Customer debited for loss on {securityName} sale - {customer.AccountName} - Group {groupIdentifier}" });
                    considerationJournal.AddCreditEntry(new() { creditAccountNumber = bankInternalAccount, creditAmount = Math.Abs(profitOrLoss), creditNarration = $"Loss credited to pool Account for  {securityName} sale - {customer.AccountName} - Group {groupIdentifier}" });
                    considerationJournal.ValidateJournal(user);
                    await _journalPostService.PostJournal(considerationJournal, null, null);

                    journalDetails.ConsiderationJournalRemarks = considerationJournal.reconciliationRemarks;
                    journalDetails.ConsiderationDebitNarration = considerationJournal.debitEntries.FirstOrDefault()?.debitNarration;
                    journalDetails.ConsiderationCreditNarration = considerationJournal.creditEntries.FirstOrDefault()?.creditNarration;
                }

                if (commission > 0) 
                {
                    JournalPostModel commissionJournal = new()
                    {
                        currencyCode = currency,
                        reconciliationRemarks = $"Commission for {securityName} sale - Ref: {transactionReference}",
                        transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                    };
                    commissionJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = commission, debitNarration = $"TPS Group {groupIdentifier} Commission for {securityName} sale - {customer.AccountName}" });
                    commissionJournal.AddCreditEntry(new() { creditAccountNumber = bankCommissionAccount, creditAmount = commission, creditNarration = $"TPS Group {groupIdentifier} Commission received for {securityName} sale - {customer.AccountName}" });
                    commissionJournal.ValidateJournal(user);
                    await _journalPostService.PostJournal(commissionJournal, null, null);

                    journalDetails.CommissionJournalRemarks = commissionJournal.reconciliationRemarks;
                    journalDetails.CommissionDebitNarration = commissionJournal.debitEntries.FirstOrDefault()?.debitNarration;
                    journalDetails.CommissionCreditNarration = commissionJournal.creditEntries.FirstOrDefault()?.creditNarration;
                }
                
                if(fmdqCharge > 0) 
                {
                    JournalPostModel fmdqJournal = new()
                    {
                        currencyCode = currency,
                        reconciliationRemarks = $"SEC & FMDQ Charges for {securityName} sale - Ref: {transactionReference}",
                        transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                    };
                    fmdqJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = fmdqCharge, debitNarration = $"TPS Group {groupIdentifier} FMDQ Charge for {securityName} sale - {customer.AccountName}" });
                    fmdqJournal.AddCreditEntry(new() { creditAccountNumber = bankFmdqAccount, creditAmount = fmdqCharge, creditNarration = $"TPS Group {groupIdentifier} FMDQ Charge received for {securityName} sale - {customer.AccountName}" });
                    fmdqJournal.ValidateJournal(user);
                    await _journalPostService.PostJournal(fmdqJournal, null, null);

                    journalDetails.FmdqJournalRemarks = fmdqJournal.reconciliationRemarks;
                    journalDetails.FmdqDebitNarration = fmdqJournal.debitEntries.FirstOrDefault()?.debitNarration;
                    journalDetails.FmdqCreditNarration = fmdqJournal.creditEntries.FirstOrDefault()?.creditNarration;
                }

                if (secAndFmdqCharge > 0)
                {
                    JournalPostModel secAndfmdqJournal = new()
                    {
                        currencyCode = currency,
                        reconciliationRemarks = $"SEC & FMDQ Charges for {securityName} purchase - Ref: {transactionReference}",
                        transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                    };

                    secAndfmdqJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = secAndFmdqCharge, debitNarration = $"TPS Group {groupIdentifier} SEC and FMDQ Charge for {securityName} sale - {customer.AccountName}" });
                    secAndfmdqJournal.AddCreditEntry(new() { creditAccountNumber = secAndFmdqAccount, creditAmount = secAndFmdqCharge, creditNarration = $"TPS Group {groupIdentifier} SEC and FMDQ Charge received for {securityName} sale - {customer.AccountName}" });
                    secAndfmdqJournal.ValidateJournal(user);

                    var secfmdqResponse = await _journalPostService.PostJournal(secAndfmdqJournal, null, null);

                    journalDetails.SecAndFmdqJournalPayload = JsonSerializer.Serialize(secAndfmdqJournal);
                    journalDetails.SecAndFmdqJournalResponse = JsonSerializer.Serialize(secfmdqResponse);
                    journalDetails.SecAndFmdqJournalRemarks = secAndfmdqJournal.reconciliationRemarks;
                    journalDetails.SecAndFmdqDebitNarration = secAndfmdqJournal.debitEntries.FirstOrDefault()?.debitNarration;
                    journalDetails.SecAndFmdqCreditNarration = secAndfmdqJournal.creditEntries.FirstOrDefault()?.creditNarration;
                    journalDetails.TransactionId = secfmdqResponse.value.transactionId;
                }
            }

            return journalDetails;
        }

        private async Task<TPSTradeJournalDetails> HandleDiscountTPSettlementTrade(CustomerPortfolio customer, string customerAccountNumber, string bankInternalAccount, string bankCommissionAccount, string bankFmdqAccount, decimal fmdqCharge, decimal commission, decimal secAndFmdqCharge, string secAndFmdqAccount, decimal buyConsideration, decimal sellConsideration, string securityName, string transactionReference, AppUser user, string groupIdentifier, string currency)
        {
            var journalDetails = new TPSTradeJournalDetails
            {
                CustomerAccountNumber = customerAccountNumber,
                BankInternalAccount = bankInternalAccount,
                BankCommissionAccount = bankCommissionAccount,
                BankFmdqAccount = null
            };

            decimal profitOrLoss = sellConsideration - buyConsideration;

            bool isProfit = profitOrLoss > 0;
            bool isLoss = profitOrLoss < 0;

            if (isProfit)
            {
                JournalPostModel considerationJournal = new()
                {
                    currencyCode = currency,
                    reconciliationRemarks = $"Consideration for {securityName} purchase - {customer.AccountName}",
                    transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                };
               
                considerationJournal.AddDebitEntry(new() { debitAccountNumber = bankInternalAccount, debitAmount = Math.Abs(profitOrLoss), debitNarration = $"Profit on sale of {securityName} - {customer.AccountName} - Group {groupIdentifier}" });
                considerationJournal.AddCreditEntry(new() { creditAccountNumber = customerAccountNumber, creditAmount = Math.Abs(profitOrLoss), creditNarration = $"Customer credited for profit on {securityName} - {customer.AccountName} - Group {groupIdentifier}" });
                considerationJournal.ValidateJournal(user);

                var considerationResponse = await _journalPostService.PostJournal(considerationJournal, null, null);

                journalDetails.ConsiderationJournalPayload = JsonSerializer.Serialize(considerationJournal);
                journalDetails.ConsiderationJournalResponse = JsonSerializer.Serialize(considerationResponse);
                journalDetails.ConsiderationJournalRemarks = considerationJournal.reconciliationRemarks;
                journalDetails.ConsiderationDebitNarration = considerationJournal.debitEntries.FirstOrDefault()?.debitNarration;
                journalDetails.ConsiderationCreditNarration = considerationJournal.creditEntries.FirstOrDefault()?.creditNarration;
                journalDetails.TransactionId = considerationResponse.value.transactionId;

                if (commission > 0)
                {
                    JournalPostModel commissionJournal = new()
                    {
                        currencyCode = currency,
                        reconciliationRemarks = $"Commission for {securityName} purchase - Ref: {transactionReference}",
                        transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                    };
                    commissionJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = commission, debitNarration = $"TPS Group {groupIdentifier} - Commission for {securityName} purchase - {customer.AccountName}" });
                    commissionJournal.AddCreditEntry(new() { creditAccountNumber = bankCommissionAccount, creditAmount = commission, creditNarration = $"TPS Group {groupIdentifier} - Commission received for {securityName} purchase - {customer.AccountName}" });
                    commissionJournal.ValidateJournal(user);

                    var commissionResponse = await _journalPostService.PostJournal(commissionJournal, null, null);

                    journalDetails.CommissionJournalPayload = JsonSerializer.Serialize(commissionJournal);
                    journalDetails.CommissionJournalResponse = JsonSerializer.Serialize(commissionResponse);
                    journalDetails.CommissionJournalRemarks = commissionJournal.reconciliationRemarks;
                    journalDetails.CommissionDebitNarration = commissionJournal.debitEntries.FirstOrDefault()?.debitNarration;
                    journalDetails.CommissionCreditNarration = commissionJournal.creditEntries.FirstOrDefault()?.creditNarration;
                    journalDetails.TransactionId = commissionResponse.value.transactionId;
                }

                if (fmdqCharge > 0)
                {
                    JournalPostModel fmdqJournal = new()
                    {
                        currencyCode = currency,
                        reconciliationRemarks = $"FMDQ Charges for {securityName} purchase - Ref: {transactionReference}",
                        transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                    };

                    fmdqJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = fmdqCharge, debitNarration = $"TPS Group {groupIdentifier} - FMDQ Charge for {securityName} purchase - {customer.AccountName}" });
                    fmdqJournal.AddCreditEntry(new() { creditAccountNumber = bankFmdqAccount, creditAmount = fmdqCharge, creditNarration = $"TPS Group {groupIdentifier} - FMDQ Charge received for {securityName} purchase - {customer.AccountName}" });
                    fmdqJournal.ValidateJournal(user);

                    var fmdqResponse = await _journalPostService.PostJournal(fmdqJournal, null, null);

                    journalDetails.FmdqJournalPayload = JsonSerializer.Serialize(fmdqJournal);
                    journalDetails.FmdqJournalResponse = JsonSerializer.Serialize(fmdqResponse);
                    journalDetails.FmdqJournalRemarks = fmdqJournal.reconciliationRemarks;
                    journalDetails.FmdqDebitNarration = fmdqJournal.debitEntries.FirstOrDefault()?.debitNarration;
                    journalDetails.FmdqCreditNarration = fmdqJournal.creditEntries.FirstOrDefault()?.creditNarration;
                    journalDetails.TransactionId = fmdqResponse.value.transactionId;
                }

                if (secAndFmdqCharge > 0)
                {
                    JournalPostModel secAndfmdqJournal = new()
                    {
                        currencyCode = currency,
                        reconciliationRemarks = $"SEC & FMDQ Charges for {securityName} purchase - Ref: {transactionReference}",
                        transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                    };

                    secAndfmdqJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = secAndFmdqCharge, debitNarration = $"TPS Group {groupIdentifier} - SEC and FMDQ Charge for {securityName} purchase - {customer.AccountName}" });
                    secAndfmdqJournal.AddCreditEntry(new() { creditAccountNumber = secAndFmdqAccount, creditAmount = secAndFmdqCharge, creditNarration = $"TPS Group {groupIdentifier} - SEC and FMDQ Charge received for {securityName} purchase - {customer.AccountName}" });
                    secAndfmdqJournal.ValidateJournal(user);

                    var secfmdqResponse = await _journalPostService.PostJournal(secAndfmdqJournal, null, null);

                    journalDetails.SecAndFmdqJournalPayload = JsonSerializer.Serialize(secAndfmdqJournal);
                    journalDetails.SecAndFmdqJournalResponse = JsonSerializer.Serialize(secfmdqResponse);
                    journalDetails.SecAndFmdqJournalRemarks = secAndfmdqJournal.reconciliationRemarks;
                    journalDetails.SecAndFmdqDebitNarration = secAndfmdqJournal.debitEntries.FirstOrDefault()?.debitNarration;
                    journalDetails.SecAndFmdqCreditNarration = secAndfmdqJournal.creditEntries.FirstOrDefault()?.creditNarration;
                    journalDetails.TransactionId = secfmdqResponse.value.transactionId;
                }
            }

            else
            {
                if (profitOrLoss != 0)
                {
                    JournalPostModel considerationJournal = new()
                    {
                        currencyCode = currency,
                        reconciliationRemarks = $"Consideration for {securityName} sale - Ref: {transactionReference}",
                        transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                    };

                    considerationJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = Math.Abs(profitOrLoss), debitNarration = $"Customer debited for loss on {securityName} - {customer.AccountName} - Group {groupIdentifier}" });
                    considerationJournal.AddCreditEntry(new() { creditAccountNumber = bankInternalAccount, creditAmount = Math.Abs(profitOrLoss), creditNarration = $"Loss credited to pool Account for {securityName} - {customer.AccountName} - Group {groupIdentifier}" });
                    considerationJournal.ValidateJournal(user);

                    var considerationResponse = await _journalPostService.PostJournal(considerationJournal, null, null);

                    journalDetails.ConsiderationJournalPayload = JsonSerializer.Serialize(considerationJournal);
                    journalDetails.ConsiderationJournalResponse = JsonSerializer.Serialize(considerationResponse);
                    journalDetails.ConsiderationJournalRemarks = considerationJournal.reconciliationRemarks;
                    journalDetails.ConsiderationDebitNarration = considerationJournal.debitEntries.FirstOrDefault()?.debitNarration;
                    journalDetails.ConsiderationCreditNarration = considerationJournal.creditEntries.FirstOrDefault()?.creditNarration;
                    journalDetails.TransactionId = considerationResponse.value.transactionId;
                }

                if (commission > 0)
                {
                    JournalPostModel commissionJournal = new()
                    {
                        currencyCode = currency,
                        reconciliationRemarks = $"Commission for {securityName} sale - Ref: {transactionReference}",
                        transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                    };
                    commissionJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = commission, debitNarration = $"TPS Group {groupIdentifier} - Commission for {securityName} - {customer.AccountName}" });
                    commissionJournal.AddCreditEntry(new() { creditAccountNumber = bankCommissionAccount, creditAmount = commission, creditNarration = $"TPS Group {groupIdentifier} - Commission received for {securityName} - {customer.AccountName}" });
                    commissionJournal.ValidateJournal(user);
                   
                    var commissionResponse = await _journalPostService.PostJournal(commissionJournal, null, null);

                    journalDetails.CommissionJournalPayload = JsonSerializer.Serialize(commissionJournal);
                    journalDetails.CommissionJournalResponse = JsonSerializer.Serialize(commissionResponse);
                    journalDetails.CommissionJournalRemarks = commissionJournal.reconciliationRemarks;
                    journalDetails.CommissionDebitNarration = commissionJournal.debitEntries.FirstOrDefault()?.debitNarration;
                    journalDetails.CommissionCreditNarration = commissionJournal.creditEntries.FirstOrDefault()?.creditNarration;
                    journalDetails.TransactionId = commissionResponse.value.transactionId;
                }

                if (fmdqCharge > 0)
                {
                    JournalPostModel fmdqJournal = new()
                    {
                        currencyCode = currency,
                        reconciliationRemarks = $"SEC & FMDQ Charges for {securityName} purchase - Ref: {transactionReference}",
                        transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                    };

                    fmdqJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = fmdqCharge, debitNarration = $"TPS Group {groupIdentifier} - FMDQ Charge for {securityName} - {customer.AccountName}" });
                    fmdqJournal.AddCreditEntry(new() { creditAccountNumber = bankFmdqAccount, creditAmount = fmdqCharge, creditNarration = $"TPS Group {groupIdentifier} - FMDQ Charge received for {securityName} - {customer.AccountName}" });
                    fmdqJournal.ValidateJournal(user);

                    var fmdqResponse = await _journalPostService.PostJournal(fmdqJournal, null, null);

                    journalDetails.FmdqJournalPayload = JsonSerializer.Serialize(fmdqJournal);
                    journalDetails.FmdqJournalResponse = JsonSerializer.Serialize(fmdqResponse);
                    journalDetails.FmdqJournalRemarks = fmdqJournal.reconciliationRemarks;
                    journalDetails.FmdqDebitNarration = fmdqJournal.debitEntries.FirstOrDefault()?.debitNarration;
                    journalDetails.FmdqCreditNarration = fmdqJournal.creditEntries.FirstOrDefault()?.creditNarration;
                    journalDetails.TransactionId = fmdqResponse.value.transactionId;
                }

                if (secAndFmdqCharge > 0)
                {
                    JournalPostModel secAndfmdqJournal = new()
                    {
                        currencyCode = currency,
                        reconciliationRemarks = $"SEC & FMDQ Charges for {securityName} purchase - Ref: {transactionReference}",
                        transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                    };

                    secAndfmdqJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = secAndFmdqCharge, debitNarration = $"TPS Group {groupIdentifier} - SEC and FMDQ Charge for {securityName} purchase - {customer.AccountName}" });
                    secAndfmdqJournal.AddCreditEntry(new() { creditAccountNumber = secAndFmdqAccount, creditAmount = secAndFmdqCharge, creditNarration = $"TPS Group {groupIdentifier} - SEC and FMDQ Charge received for {securityName} purchase - {customer.AccountName}" });
                    secAndfmdqJournal.ValidateJournal(user);

                    var secfmdqResponse = await _journalPostService.PostJournal(secAndfmdqJournal, null, null);

                    journalDetails.SecAndFmdqJournalPayload = JsonSerializer.Serialize(secAndfmdqJournal);
                    journalDetails.SecAndFmdqJournalResponse = JsonSerializer.Serialize(secfmdqResponse);
                    journalDetails.SecAndFmdqJournalRemarks = secAndfmdqJournal.reconciliationRemarks;
                    journalDetails.SecAndFmdqDebitNarration = secAndfmdqJournal.debitEntries.FirstOrDefault()?.debitNarration;
                    journalDetails.SecAndFmdqCreditNarration = secAndfmdqJournal.creditEntries.FirstOrDefault()?.creditNarration;
                    journalDetails.TransactionId = secfmdqResponse.value.transactionId;
                }
            }

            return journalDetails;
        }
    }

    public class TPSTradeJournalDetails
    {
        public string CommissionJournalRemarks { get; set; }
        public string CommissionDebitNarration { get; set; }
        public string CommissionCreditNarration { get; set; }
        public string CommissionJournalPayload { get; set; }
        public string CommissionJournalResponse { get; set; }

        public string FmdqJournalRemarks { get; set; }
        public string FmdqDebitNarration { get; set; }
        public string FmdqCreditNarration { get; set; }
        public string FmdqJournalPayload { get; set; }
        public string FmdqJournalResponse { get; set; }

        public string SecAndFmdqJournalRemarks { get; set; }
        public string SecAndFmdqDebitNarration { get; set; }
        public string SecAndFmdqCreditNarration { get; set; }
        public string SecAndFmdqJournalPayload { get; set; }
        public string SecAndFmdqJournalResponse { get; set; }

        public string ConsiderationJournalRemarks { get; set; }
        public string ConsiderationDebitNarration { get; set; }
        public string ConsiderationCreditNarration { get; set; }
        public string ConsiderationJournalPayload { get; set; }
        public string ConsiderationJournalResponse { get; set; }

        public string CustomerAccountNumber { get; set; }
        public string BankInternalAccount { get; set; }
        public string BankCommissionAccount { get; set; }
        public string BankFmdqAccount { get; set; }
        public string TransactionId { get; set; }

    }
}
