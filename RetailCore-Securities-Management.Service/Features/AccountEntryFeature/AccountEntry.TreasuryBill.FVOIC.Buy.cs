using RetailCore_Securities_Management.Domain.Common;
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
        //line1
        //long plus buy, Initial purchase

        public async Task Fvoci_LongBuy_TB(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token)
        {
            var accountingInfo = await Initialize_TB(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;
            var debitAccount = bookingInfo.Portfolio_Type_Category == Portfolio_Type_Category.FVPL ? glMapping.NewInvestmentAccount : glMapping.FaceValueAccount;
            var calc = _discountCalculator.AllTreasuryBillCalculation(new()
            {
                FaceValue = bookingInfo.FaceValue,
                ValueDate = bookingInfo.ValueDate,
                MaturityDate = productInfo.MaturityDate,
                DiscountRate = bookingInfo.DiscountRate.Value,
                Basis = productInfo.CountBasis,

            }).Data;

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Buy for {bookingInfo.SecurityCode}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                requestId = transaction.JournalPostingReference
            };

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = debitAccount,
                debitAmount = transaction.FaceValue,
                debitNarration = $"Debit of facevalue for {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Discount_PremiumAccount,
                creditAmount = AsPositive(calc.DiscountPremium_LongBuy),
                creditNarration = $"Premium/Discount {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = calc.TotalConsideration,
                creditNarration = $"Consideration {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            });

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

        //line 2 additional purchase
        public async Task Fvoci_AdditionalPurchase_TB(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token)
        {
            var accountingInfo = await Initialize_TB(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;
            var debitAccount = bookingInfo.Portfolio_Type_Category == Portfolio_Type_Category.FVPL ? glMapping.NewInvestmentAccount : glMapping.FaceValueAccount;
            var calc = _discountCalculator.AllTreasuryBillCalculation(new()
            {
                FaceValue = bookingInfo.FaceValue,
                ValueDate = bookingInfo.ValueDate,
                MaturityDate = productInfo.MaturityDate,
                DiscountRate = bookingInfo.DiscountRate.Value,
                Basis = productInfo.CountBasis,
            }).Data;

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Buy for {bookingInfo.SecurityCode} {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                requestId = transaction.JournalPostingReference
            };

            //debit facevalue
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = debitAccount,
                debitAmount = transaction.FaceValue,
                debitNarration = $"Debit of facevalue for {bookingInfo.SecurityName}  {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Discount_PremiumAccount,
                creditAmount = AsPositive(calc.DiscountPremium_LongBuy),
                creditNarration = $"Premium/Discount {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            });

            if (bookingInfo.BookingType == BookingType.CouterParty)
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.CBN_NostroAccount,
                    creditAmount = AsPositive(calc.TotalConsideration),
                    creditNarration = $"Booking Consideration {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = accountingInfo.portfolio.AccountNumber,
                    creditAmount = AsPositive(calc.TotalConsideration),
                    creditNarration = $"Booking Consideration {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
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


        //line 24
        //when the face value will still be in negative after deducting
        public async Task Fvoci_ShortplusBuy_TB(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token)
        {
            var accountingInfo = await Initialize_TB(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;
            var debitAccount = bookingInfo.Portfolio_Type_Category == Portfolio_Type_Category.FVPL ? glMapping.NewInvestmentAccount : glMapping.FaceValueAccount;

            var calc = _discountCalculator.AllTreasuryBillCalculation(new()
            {
                FaceValue = bookingInfo.FaceValue,
                ValueDate = bookingInfo.ValueDate,
                MaturityDate = productInfo.MaturityDate,
                DiscountRate = bookingInfo.DiscountRate.Value,
                Basis = productInfo.CountBasis,

            }).Data;

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Short buy for security {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                requestId = transaction.JournalPostingReference
            };


            journal.AddDebitEntry(new()
            {
                debitAccountNumber = debitAccount,
                debitAmount = transaction.FaceValue,
                debitNarration = $"Face value for short buy {bookingInfo.SecurityName}  {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Discount_PremiumAccount,
                creditAmount = AsPositive(calc.DiscountPremium_ShortSale),
                creditNarration = $"Discount/premium for shot buy {bookingInfo.SecurityName}  {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",

            });

            if (bookingInfo.BookingType == BookingType.CouterParty)
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.CBN_NostroAccount,
                    creditAmount = calc.TotalConsideration,
                    creditNarration = $"Consideration for short buy {bookingInfo.SecurityName}   {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = accountingInfo.portfolio.AccountNumber,
                    creditAmount = calc.TotalConsideration,
                    creditNarration = $"Consideration for short buy {bookingInfo.SecurityName}   {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
                });
            }



            //var total = journal.creditEntries.Sum(c => c.creditAmount) + journal.debitEntries.Sum(c => c.debitAmount);
            var total = (-transaction.FaceValue) + calc.DiscountPremium_ShortSale + calc.TotalConsideration;

            if (total < 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.PorLAccount,
                    debitAmount = AsPositive(total),
                    debitNarration = $"P or L for shot buy {bookingInfo.SecurityName}   {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.PorLAccount,
                    creditAmount = AsPositive(total),
                    creditNarration = $"P or L for shot buy {bookingInfo.SecurityName}   {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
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

        //line 28
        //when facevalue is negative and you buy it into positive
        public async Task Fvoci_OverBuyingTopUp_TB(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token)
        {
            var accountingInfo = await Initialize_TB(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;
            var debitAccount = bookingInfo.Portfolio_Type_Category == Portfolio_Type_Category.FVPL ? glMapping.NewInvestmentAccount : glMapping.FaceValueAccount;
            var calc = _discountCalculator.AllTreasuryBillCalculation(new()
            {
                FaceValue = bookingInfo.FaceValue,
                ValueDate = bookingInfo.ValueDate,
                MaturityDate = productInfo.MaturityDate,
                DiscountRate = bookingInfo.DiscountRate.Value,
                Basis = productInfo.CountBasis,

            }).Data;

            transaction.Discount_Premium = calc.DiscountPremium_LongBuy;
            //transaction.Mtm_Adjustment_Amount -= bookingInfo.Mtm_Adjustment_Amount;

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Over buying into long postion for security {bookingInfo.SecurityName}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                requestId = transaction.JournalPostingReference
            };



            journal.AddDebitEntry(new()
            {
                debitAccountNumber = debitAccount,
                debitAmount = transaction.FaceValue,
                debitNarration = $"Facevalue for buy {bookingInfo.SecurityName}   {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Discount_PremiumAccount,
                creditAmount = AsPositive(calc.DiscountPremium_LongBuy),
                creditNarration = $"Discount/Premium for long position  buy {bookingInfo.SecurityName}    {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",

            });
 

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = AsPositive(calc.TotalConsideration),
                creditNarration = $"Consideration for long position  buy {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = calc.TotalConsideration,
                creditNarration = $"Consideration for additional buy "
            });

            var total = (-transaction.FaceValue) + + calc.DiscountPremium_LongBuy + calc.TotalConsideration;
            //TODO: P or L
            if (total < 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.PorLAccount,
                    debitAmount = AsPositive(total),
                    debitNarration = $"P or L for additional buy {bookingInfo.SecurityName}  {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.PorLAccount,
                    creditAmount = AsPositive(total),
                    creditNarration = $"P or L for additional buy {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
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
    }
}
