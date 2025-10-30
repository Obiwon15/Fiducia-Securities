using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;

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

        public async Task<SoloTradeJournalDetails> HandleSoloTradeAccounting(CustomerPortfolio customer, string customerAccountNumber, string bankInternalAccount, string bankCommissionAccount, string bankFmdqAccount, decimal consideration, decimal commission, decimal fmdqCharge, TradeDirection tradeDirection, string securityName, bool isInterestBearing, string transactionReference, AppUser user, List<CustodyChargeObject> custodyCharges, string custodyChargeAccount, string secAndFmdqAccount, decimal secAndFmdqCharge, string currency = "NGN") 
            => isInterestBearing 
            ? await HandleInterestBearingSoloTrade(customer, customerAccountNumber, bankInternalAccount, bankCommissionAccount, bankFmdqAccount, consideration, commission, fmdqCharge, tradeDirection, securityName, transactionReference, user,  currency, custodyCharges, custodyChargeAccount, secAndFmdqAccount, secAndFmdqCharge) 
            : await HandleDiscountSoloTrade(customer, customerAccountNumber, bankInternalAccount, bankCommissionAccount, bankFmdqAccount, consideration, fmdqCharge, commission, tradeDirection, securityName, transactionReference, user, currency, custodyCharges, custodyChargeAccount, secAndFmdqAccount, secAndFmdqCharge);

        private async Task<SoloTradeJournalDetails> HandleInterestBearingSoloTrade(CustomerPortfolio customer, string customerAccountNumber, string bankInternalAccount, string bankCommissionAccount, string bankFmdqAccount, decimal consideration, decimal commission, decimal fmdqCharge, TradeDirection tradeDirection, string securityName, string transactionReference, AppUser user, string currency, List<CustodyChargeObject> custodyCharges, string custodyChargeAccount,string secAndFmdqAccount, decimal secAndFmdqCharge)
        {
            var journalDetails = new SoloTradeJournalDetails
            {
                CustomerAccountNumber = customerAccountNumber,
                BankInternalAccount = bankInternalAccount,
                BankCommissionAccount = bankCommissionAccount,
                BankFmdqAccount = bankFmdqAccount,
                BankCustodyCharge = custodyChargeAccount,
                BankSecAndFmdqAccount = secAndFmdqAccount
            };

            if (tradeDirection == TradeDirection.Buy)
            {
                
                if (commission > 0)
                {
                    JournalPostModel commissionJournal = new()
                    {
                        currencyCode = currency,
                        reconciliationRemarks = $"Commission for {securityName} purchase - {customer.AccountName}",
                        transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                    };
                    commissionJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = commission, debitNarration = $"Commission for {securityName} purchase -  {customer.AccountName}" });
                    commissionJournal.AddCreditEntry(new() { creditAccountNumber = bankCommissionAccount, creditAmount = commission, creditNarration = $"Commission received for {securityName} purchase - {customer.AccountName}" });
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
                        reconciliationRemarks = $"FMDQ Charges for {securityName} purchase - {customer.AccountName}",
                        transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                    };

                    fmdqJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = fmdqCharge, debitNarration = $"FMDQ Charge for {securityName} purchase - {customer.AccountName}" });
                    fmdqJournal.AddCreditEntry(new() { creditAccountNumber = bankFmdqAccount, creditAmount = fmdqCharge, creditNarration = $"FMDQ Charge received for {securityName} purchase - {customer.AccountName}" });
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

                    secAndfmdqJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = secAndFmdqCharge, debitNarration = $"SEC and FMDQ Charge for {securityName} purchase - {customer.AccountName}" });
                    secAndfmdqJournal.AddCreditEntry(new() { creditAccountNumber = secAndFmdqAccount, creditAmount = secAndFmdqCharge, creditNarration = $"SEC and FMDQ Charge received for {securityName} purchase - {customer.AccountName}" });
                    secAndfmdqJournal.ValidateJournal(user);

                    var secfmdqResponse = await _journalPostService.PostJournal(secAndfmdqJournal, null, null);
                   
                    journalDetails.SecAndFmdqJournalPayload = JsonSerializer.Serialize(secAndfmdqJournal);
                    journalDetails.SecAndFmdqJournalResponse = JsonSerializer.Serialize(secfmdqResponse);
                    journalDetails.SecAndFmdqJournalRemarks = secAndfmdqJournal.reconciliationRemarks;
                    journalDetails.SecAndFmdqDebitNarration = secAndfmdqJournal.debitEntries.FirstOrDefault()?.debitNarration;
                    journalDetails.SecAndFmdqCreditNarration = secAndfmdqJournal.creditEntries.FirstOrDefault()?.creditNarration;
                    journalDetails.TransactionId = secfmdqResponse.value.transactionId;
                }

                JournalPostModel considerationJournal = new()
                {
                    currencyCode = currency,
                    reconciliationRemarks = $"Consideration for {securityName} purchase - Ref: {transactionReference}",
                    transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                };
                
                considerationJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = consideration, debitNarration = $"Consideration for {securityName} purchase - {customer.AccountName}" });
                considerationJournal.AddCreditEntry(new() { creditAccountNumber = bankInternalAccount, creditAmount = consideration, creditNarration = $"Consideration received for {securityName} purchase - {customer.AccountName}" });
                considerationJournal.ValidateJournal(user);

                var considerationResponse = await _journalPostService.PostJournal(considerationJournal, null, null);
                
                journalDetails.ConsiderationJournalPayload = JsonSerializer.Serialize(considerationJournal);
                journalDetails.ConsiderationJournalResponse = JsonSerializer.Serialize(considerationResponse);
                journalDetails.ConsiderationJournalRemarks = considerationJournal.reconciliationRemarks;
                journalDetails.ConsiderationDebitNarration = considerationJournal.debitEntries.FirstOrDefault()?.debitNarration;
                journalDetails.ConsiderationCreditNarration = considerationJournal.creditEntries.FirstOrDefault()?.creditNarration;
                journalDetails.TransactionId = considerationResponse.value.transactionId;
            }
            else
            {
                if (custodyCharges.Any())
                {
                    foreach (var custodyCharge in custodyCharges)
                    {
                        JournalPostModel custodyChargeJournal = new()
                        {
                            currencyCode = currency,
                            reconciliationRemarks = $"Custody charge for {securityName} sale - Ref: {transactionReference}",
                            transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                        };
                        custodyChargeJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = custodyCharge.Charge, debitNarration = $"Custody charge for {securityName} sale - {customer.AccountName}" });
                        custodyChargeJournal.AddCreditEntry(new() { creditAccountNumber = custodyChargeAccount, creditAmount = custodyCharge.Charge, creditNarration = $"Custody charge received for {securityName} sale - {customer.AccountName}" });
                        custodyChargeJournal.ValidateJournal(user);

                        var custodyChargeResponse = await _journalPostService.PostJournal(custodyChargeJournal, null, null);

                        journalDetails.CustodyChargeJournalPayload = JsonSerializer.Serialize(custodyChargeJournal);
                        journalDetails.CustodyChargeJournalResponse = JsonSerializer.Serialize(custodyChargeResponse);
                        journalDetails.CustodyChargeJournalRemarks = custodyChargeJournal.reconciliationRemarks;
                        journalDetails.CustodyChargeDebitNarration = custodyChargeJournal.debitEntries.FirstOrDefault()?.debitNarration;
                        journalDetails.CustodyChargeCreditNarration = custodyChargeJournal.creditEntries.FirstOrDefault()?.creditNarration;
                        journalDetails.TransactionId = custodyChargeResponse.value.transactionId;
                    }
                }
                if (commission > 0)
                {
                    JournalPostModel commissionJournal = new()
                    {
                        currencyCode = currency,
                        reconciliationRemarks = $"Commission for {securityName} sale - {customer.AccountName}",
                        transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                    };
                    commissionJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = commission, debitNarration = $"Commission for {securityName} sale - {customer.AccountName}" });
                    commissionJournal.AddCreditEntry(new() { creditAccountNumber = bankCommissionAccount, creditAmount = commission, creditNarration = $"Commission received for {securityName} sale - {customer.AccountName}" });
                    commissionJournal.ValidateJournal(user);

                    journalDetails.CommissionJournalPayload = JsonSerializer.Serialize(commissionJournal);

                    var commissionResponse = await _journalPostService.PostJournal(commissionJournal, null, null);
                    journalDetails.CommissionJournalResponse = JsonSerializer.Serialize(commissionResponse);

                    journalDetails.CommissionJournalRemarks = commissionJournal.reconciliationRemarks;
                    journalDetails.CommissionDebitNarration = commissionJournal.debitEntries.FirstOrDefault()?.debitNarration;
                    journalDetails.CommissionCreditNarration = commissionJournal.creditEntries.FirstOrDefault()?.creditNarration;
                    journalDetails.TransactionId = commissionResponse.value.transactionId;
                }


                if (secAndFmdqCharge > 0)
                {
                    JournalPostModel secAndfmdqJournal = new()
                    {
                        currencyCode = currency,
                        reconciliationRemarks = $"SEC & FMDQ Charges for {securityName} sale - Ref: {transactionReference}",
                        transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                    };

                    secAndfmdqJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = secAndFmdqCharge, debitNarration = $"SEC and FMDQ Charge for {securityName} sale - {customer.AccountName}" });
                    secAndfmdqJournal.AddCreditEntry(new() { creditAccountNumber = secAndFmdqAccount, creditAmount = secAndFmdqCharge, creditNarration = $"SEC and FMDQ Charge received for {securityName} sale - {customer.AccountName}" });
                    secAndfmdqJournal.ValidateJournal(user);

                    var secfmdqResponse = await _journalPostService.PostJournal(secAndfmdqJournal, null, null);

                    journalDetails.SecAndFmdqJournalPayload = JsonSerializer.Serialize(secAndfmdqJournal);
                    journalDetails.SecAndFmdqJournalResponse = JsonSerializer.Serialize(secfmdqResponse);
                    journalDetails.SecAndFmdqJournalRemarks = secAndfmdqJournal.reconciliationRemarks;
                    journalDetails.SecAndFmdqDebitNarration = secAndfmdqJournal.debitEntries.FirstOrDefault()?.debitNarration;
                    journalDetails.SecAndFmdqCreditNarration = secAndfmdqJournal.creditEntries.FirstOrDefault()?.creditNarration;
                    journalDetails.TransactionId = secfmdqResponse.value.transactionId;
                }

                if (fmdqCharge > 0)
                {
                    JournalPostModel fmdqJournal = new()
                    {
                        currencyCode = currency,
                        reconciliationRemarks = $"FMDQ Charge for {securityName} sale - Ref: {transactionReference}",
                        transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                    };

                    fmdqJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = fmdqCharge, debitNarration = $"FMDQ Charge for {securityName} sale - {customer.AccountName}" });
                    fmdqJournal.AddCreditEntry(new() { creditAccountNumber = bankFmdqAccount, creditAmount = fmdqCharge, creditNarration = $"FMDQ Charge received for {securityName} sale - {customer.AccountName}" });
                    fmdqJournal.ValidateJournal(user);

                    journalDetails.FmdqJournalPayload = JsonSerializer.Serialize(fmdqJournal);

                    var fmdqResponse = await _journalPostService.PostJournal(fmdqJournal, null, null);
                    journalDetails.FmdqJournalResponse = JsonSerializer.Serialize(fmdqResponse);

                    journalDetails.FmdqJournalRemarks = fmdqJournal.reconciliationRemarks;
                    journalDetails.FmdqDebitNarration = fmdqJournal.debitEntries.FirstOrDefault()?.debitNarration;
                    journalDetails.FmdqCreditNarration = fmdqJournal.creditEntries.FirstOrDefault()?.creditNarration;
                    journalDetails.TransactionId = fmdqResponse.value.transactionId;
                }


                JournalPostModel considerationJournal = new()
                {
                    currencyCode = currency,
                    reconciliationRemarks = $"Consideration for {securityName} sale - Ref: {transactionReference}",
                    transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                };
                considerationJournal.AddDebitEntry(new() { debitAccountNumber = bankInternalAccount, debitAmount = consideration, debitNarration = $"Consideration for {securityName} sale - {customer.AccountName}" });
                considerationJournal.AddCreditEntry(new() { creditAccountNumber = customerAccountNumber, creditAmount = consideration, creditNarration = $"Consideration received for {securityName} sale - {customer.AccountName}" });
                considerationJournal.ValidateJournal(user);

                journalDetails.ConsiderationJournalPayload = JsonSerializer.Serialize(considerationJournal);

                var considerationResponse = await _journalPostService.PostJournal(considerationJournal, null, null);
                journalDetails.ConsiderationJournalResponse = JsonSerializer.Serialize(considerationResponse);

                journalDetails.ConsiderationJournalRemarks = considerationJournal.reconciliationRemarks;
                journalDetails.ConsiderationDebitNarration = considerationJournal.debitEntries.FirstOrDefault()?.debitNarration;
                journalDetails.ConsiderationCreditNarration = considerationJournal.creditEntries.FirstOrDefault()?.creditNarration;
                journalDetails.TransactionId = considerationResponse.value.transactionId;
            }

            return journalDetails;
        }

        private async Task<SoloTradeJournalDetails> HandleDiscountSoloTrade(CustomerPortfolio customer, string customerAccountNumber, string bankInternalAccount, string bankCommissionAccount, string bankFmdqAccount, decimal consideration, decimal fmdqCharge, decimal commission, TradeDirection tradeDirection, string securityName, string transactionReference, AppUser user, string currency, List<CustodyChargeObject> custodyCharges, string custodyChargeAccount, string secAndFmdqAccount, decimal secAndFmdqCharge)
        {
            var journalDetails = new SoloTradeJournalDetails
            {
                CustomerAccountNumber = customerAccountNumber,
                BankInternalAccount = bankInternalAccount,
                BankCommissionAccount = bankCommissionAccount,
                BankFmdqAccount = null,
                BankCustodyCharge = custodyChargeAccount,
                BankSecAndFmdqAccount = secAndFmdqAccount
            };

            if (tradeDirection == TradeDirection.Buy)
            {
               
                if (commission > 0)
                {
                    JournalPostModel commissionJournal = new()
                    {
                        currencyCode = currency,
                        reconciliationRemarks = $"Commission for {securityName} purchase - Ref: {transactionReference}",
                        transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                    };
                    commissionJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = commission, debitNarration = $"Commission for {securityName} purchase - {customer.AccountName}" });
                    commissionJournal.AddCreditEntry(new() { creditAccountNumber = bankCommissionAccount, creditAmount = commission, creditNarration = $"Commission received for {securityName} purchase - {customer.AccountName}" });
                    commissionJournal.ValidateJournal(user);
                    
                   
                    journalDetails.CommissionJournalPayload = System.Text.Json.JsonSerializer.Serialize(commissionJournal);
                    
                    var commissionResponse = await _journalPostService.PostJournal(commissionJournal, null, null);
                    journalDetails.CommissionJournalResponse = System.Text.Json.JsonSerializer.Serialize(commissionResponse);

                    journalDetails.CommissionJournalRemarks = commissionJournal.reconciliationRemarks;
                    journalDetails.CommissionDebitNarration = commissionJournal.debitEntries.FirstOrDefault()?.debitNarration;
                    journalDetails.CommissionCreditNarration = commissionJournal.creditEntries.FirstOrDefault()?.creditNarration;
                    journalDetails.TransactionId = commissionResponse.value.transactionId;
                }


                if (secAndFmdqCharge > 0)
                {
                    JournalPostModel secAndfmdqJournal = new()
                    {
                        currencyCode = currency,
                        reconciliationRemarks = $"SEC & FMDQ Charges for {securityName} purchase - Ref: {transactionReference}",
                        transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                    };

                    secAndfmdqJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = secAndFmdqCharge, debitNarration = $"SEC and FMDQ Charge for {securityName} purchase - {customer.AccountName}" });
                    secAndfmdqJournal.AddCreditEntry(new() { creditAccountNumber = secAndFmdqAccount, creditAmount = secAndFmdqCharge, creditNarration = $"SEC and FMDQ Charge received for {securityName} purchase - {customer.AccountName}" });
                    secAndfmdqJournal.ValidateJournal(user);

                    var secfmdqResponse = await _journalPostService.PostJournal(secAndfmdqJournal, null, null);

                    journalDetails.SecAndFmdqJournalPayload = JsonSerializer.Serialize(secAndfmdqJournal);
                    journalDetails.SecAndFmdqJournalResponse = JsonSerializer.Serialize(secfmdqResponse);
                    journalDetails.SecAndFmdqJournalRemarks = secAndfmdqJournal.reconciliationRemarks;
                    journalDetails.SecAndFmdqDebitNarration = secAndfmdqJournal.debitEntries.FirstOrDefault()?.debitNarration;
                    journalDetails.SecAndFmdqCreditNarration = secAndfmdqJournal.creditEntries.FirstOrDefault()?.creditNarration;
                    journalDetails.TransactionId = secfmdqResponse.value.transactionId;
                }

                if (fmdqCharge > 0)
                {
                    JournalPostModel fmdqJournal = new()
                    {
                        currencyCode = currency,
                        reconciliationRemarks = $"FMDQ Charges for {securityName} purchase - Ref: {transactionReference}",
                        transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                    };

                    fmdqJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = fmdqCharge, debitNarration = $"FMDQ Charge for {securityName} purchase - {customer.AccountName}" });
                    fmdqJournal.AddCreditEntry(new() { creditAccountNumber = bankFmdqAccount, creditAmount = fmdqCharge, creditNarration = $"FMDQ Charge received for {securityName} purchase - {customer.AccountName}" });
                    fmdqJournal.ValidateJournal(user);

                    var fmdqResponse = await _journalPostService.PostJournal(fmdqJournal, null, null);

                    journalDetails.FmdqJournalPayload = JsonSerializer.Serialize(fmdqJournal);
                    journalDetails.FmdqJournalResponse = JsonSerializer.Serialize(fmdqResponse);
                    journalDetails.FmdqJournalRemarks = fmdqJournal.reconciliationRemarks;
                    journalDetails.FmdqDebitNarration = fmdqJournal.debitEntries.FirstOrDefault()?.debitNarration;
                    journalDetails.FmdqCreditNarration = fmdqJournal.creditEntries.FirstOrDefault()?.creditNarration;
                    journalDetails.TransactionId = fmdqResponse.value.transactionId;
                }

                JournalPostModel considerationJournal = new()
                {
                    currencyCode = currency,
                    reconciliationRemarks = $"Consideration for {securityName} purchase - Ref: {transactionReference}",
                    transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                };
                considerationJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = consideration, debitNarration = $"Consideration for {securityName} purchase - {customer.AccountName}" });
                considerationJournal.AddCreditEntry(new() { creditAccountNumber = bankInternalAccount, creditAmount = consideration, creditNarration = $"Consideration received for {securityName} purchase - {customer.AccountName}" });
                considerationJournal.ValidateJournal(user);
                
                journalDetails.ConsiderationJournalPayload = System.Text.Json.JsonSerializer.Serialize(considerationJournal);
                
                var considerationResponse = await _journalPostService.PostJournal(considerationJournal, null, null);
                journalDetails.ConsiderationJournalResponse = System.Text.Json.JsonSerializer.Serialize(considerationResponse);

                journalDetails.ConsiderationJournalRemarks = considerationJournal.reconciliationRemarks;
                journalDetails.ConsiderationDebitNarration = considerationJournal.debitEntries.FirstOrDefault()?.debitNarration;
                journalDetails.ConsiderationCreditNarration = considerationJournal.creditEntries.FirstOrDefault()?.creditNarration;
                journalDetails.TransactionId = considerationResponse.value.transactionId;
            }
            else 
            {
                JournalPostModel considerationJournal = new()
                {
                    currencyCode = currency,
                    reconciliationRemarks = $"Consideration for {securityName} sale - Ref: {transactionReference}",
                    transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                };
                considerationJournal.AddDebitEntry(new() { debitAccountNumber = bankInternalAccount, debitAmount = consideration, debitNarration = $"Consideration for {securityName} sale - {customer.AccountName}" });
                considerationJournal.AddCreditEntry(new() { creditAccountNumber = customerAccountNumber, creditAmount = consideration, creditNarration = $"Consideration received for {securityName} sale - {customer.AccountName}" });
                considerationJournal.ValidateJournal(user);

                journalDetails.ConsiderationJournalPayload = System.Text.Json.JsonSerializer.Serialize(considerationJournal);

                var considerationResponse = await _journalPostService.PostJournal(considerationJournal, null, null);
                journalDetails.ConsiderationJournalResponse = System.Text.Json.JsonSerializer.Serialize(considerationResponse);

                journalDetails.ConsiderationJournalRemarks = considerationJournal.reconciliationRemarks;
                journalDetails.ConsiderationDebitNarration = considerationJournal.debitEntries.FirstOrDefault()?.debitNarration;
                journalDetails.ConsiderationCreditNarration = considerationJournal.creditEntries.FirstOrDefault()?.creditNarration;
                journalDetails.TransactionId = considerationResponse.value.transactionId;

                if (custodyCharges.Any())
                {
                    foreach (var custodyCharge in custodyCharges)
                    {
                        JournalPostModel custodyChargeJournal = new()
                        {
                            currencyCode = currency,
                            reconciliationRemarks = $"Custody charge for {securityName} sale - Ref: {transactionReference}",
                            transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                        };
                        custodyChargeJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = custodyCharge.Charge, debitNarration = $"Custody charge for {securityName} sale - {customer.AccountName}" });
                        custodyChargeJournal.AddCreditEntry(new() { creditAccountNumber = custodyChargeAccount, creditAmount = custodyCharge.Charge, creditNarration = $"Custody charge received for {securityName} sale - {customer.AccountName}" });
                        custodyChargeJournal.ValidateJournal(user);

                        var custodyChargeResponse = await _journalPostService.PostJournal(custodyChargeJournal, null, null);

                        journalDetails.CustodyChargeJournalPayload = JsonSerializer.Serialize(custodyChargeJournal);
                        journalDetails.CustodyChargeJournalResponse = JsonSerializer.Serialize(custodyChargeResponse);
                        journalDetails.CustodyChargeJournalRemarks = custodyChargeJournal.reconciliationRemarks;
                        journalDetails.CustodyChargeDebitNarration = custodyChargeJournal.debitEntries.FirstOrDefault()?.debitNarration;
                        journalDetails.CustodyChargeCreditNarration = custodyChargeJournal.creditEntries.FirstOrDefault()?.creditNarration;
                        journalDetails.TransactionId = custodyChargeResponse.value.transactionId;
                    }
                }

                if (commission > 0)
                {
                    JournalPostModel commissionJournal = new()
                    {
                        currencyCode = currency,
                        reconciliationRemarks = $"Commission for {securityName} sale - Ref: {transactionReference}",
                        transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                    };
                    commissionJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = commission, debitNarration = $"Commission for {securityName} sale - {customer.AccountName}" });
                    commissionJournal.AddCreditEntry(new() { creditAccountNumber = bankCommissionAccount, creditAmount = commission, creditNarration = $"Commission received for {securityName} sale - {customer.AccountName}" });
                    commissionJournal.ValidateJournal(user);
                    
                    journalDetails.CommissionJournalPayload = System.Text.Json.JsonSerializer.Serialize(commissionJournal);
                    
                    var commissionResponse = await _journalPostService.PostJournal(commissionJournal, null, null);
                    journalDetails.CommissionJournalResponse = System.Text.Json.JsonSerializer.Serialize(commissionResponse);

                    journalDetails.CommissionJournalRemarks = commissionJournal.reconciliationRemarks;
                    journalDetails.CommissionDebitNarration = commissionJournal.debitEntries.FirstOrDefault()?.debitNarration;
                    journalDetails.CommissionCreditNarration = commissionJournal.creditEntries.FirstOrDefault()?.creditNarration;
                    journalDetails.TransactionId = commissionResponse.value.transactionId;
                }

                if (secAndFmdqCharge > 0)
                {
                    JournalPostModel secAndfmdqJournal = new()
                    {
                        currencyCode = currency,
                        reconciliationRemarks = $"SEC & FMDQ Charges for {securityName} sale - Ref: {transactionReference}",
                        transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                    };

                    secAndfmdqJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = secAndFmdqCharge, debitNarration = $"SEC and FMDQ Charge for {securityName} sale - {customer.AccountName}" });
                    secAndfmdqJournal.AddCreditEntry(new() { creditAccountNumber = secAndFmdqAccount, creditAmount = secAndFmdqCharge, creditNarration = $"SEC and FMDQ Charge received for {securityName} sale - {customer.AccountName}" });
                    secAndfmdqJournal.ValidateJournal(user);

                    var secfmdqResponse = await _journalPostService.PostJournal(secAndfmdqJournal, null, null);

                    journalDetails.SecAndFmdqJournalPayload = JsonSerializer.Serialize(secAndfmdqJournal);
                    journalDetails.SecAndFmdqJournalResponse = JsonSerializer.Serialize(secfmdqResponse);
                    journalDetails.SecAndFmdqJournalRemarks = secAndfmdqJournal.reconciliationRemarks;
                    journalDetails.SecAndFmdqDebitNarration = secAndfmdqJournal.debitEntries.FirstOrDefault()?.debitNarration;
                    journalDetails.SecAndFmdqCreditNarration = secAndfmdqJournal.creditEntries.FirstOrDefault()?.creditNarration;
                    journalDetails.TransactionId = secfmdqResponse.value.transactionId;
                }

                if (fmdqCharge > 0)
                {
                    JournalPostModel fmdqJournal = new()
                    {
                        currencyCode = currency,
                        reconciliationRemarks = $"FMDQ Charges for {securityName} sale - Ref: {transactionReference}",
                        transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
                    };

                    fmdqJournal.AddDebitEntry(new() { debitAccountNumber = customerAccountNumber, debitAmount = fmdqCharge, debitNarration = $"FMDQ Charge for {securityName} sale - {customer.AccountName}" });
                    fmdqJournal.AddCreditEntry(new() { creditAccountNumber = bankFmdqAccount, creditAmount = fmdqCharge, creditNarration = $"FMDQ Charge received for {securityName} sale - {customer.AccountName}" });
                    fmdqJournal.ValidateJournal(user);

                    var fmdqResponse = await _journalPostService.PostJournal(fmdqJournal, null, null);

                    journalDetails.FmdqJournalPayload = JsonSerializer.Serialize(fmdqJournal);
                    journalDetails.FmdqJournalResponse = JsonSerializer.Serialize(fmdqResponse);
                    journalDetails.FmdqJournalRemarks = fmdqJournal.reconciliationRemarks;
                    journalDetails.FmdqDebitNarration = fmdqJournal.debitEntries.FirstOrDefault()?.debitNarration;
                    journalDetails.FmdqCreditNarration = fmdqJournal.creditEntries.FirstOrDefault()?.creditNarration;
                    journalDetails.TransactionId = fmdqResponse.value.transactionId;
                }
               
            }

            return journalDetails;
        }
    }

    public class SoloTradeJournalDetails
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

        public string ConsiderationJournalRemarks { get; set; }
        public string ConsiderationDebitNarration { get; set; }
        public string ConsiderationCreditNarration { get; set; }
        public string ConsiderationJournalPayload { get; set; }
        public string ConsiderationJournalResponse { get; set; }

        public string CustomerAccountNumber { get; set; }
        public string BankInternalAccount { get; set; }
        public string BankCommissionAccount { get; set; }
        public string BankFmdqAccount { get; set; }
        public string BankSecAndFmdqAccount { get; set; }
        public string TransactionId { get; set; }
        public string BankCustodyCharge { get; set; }

        public string CustodyChargeJournalRemarks { get; set; }
        public string CustodyChargeDebitNarration { get; set; }
        public string CustodyChargeCreditNarration { get; set; }
        public string CustodyChargeJournalPayload { get; set; }
        public string CustodyChargeJournalResponse { get; set; }

        public string SecAndFmdqJournalRemarks { get; set; }
        public string SecAndFmdqDebitNarration { get; set; }
        public string SecAndFmdqCreditNarration { get; set; }
        public string SecAndFmdqJournalPayload { get; set; }
        public string SecAndFmdqJournalResponse { get; set; }
    }
} 