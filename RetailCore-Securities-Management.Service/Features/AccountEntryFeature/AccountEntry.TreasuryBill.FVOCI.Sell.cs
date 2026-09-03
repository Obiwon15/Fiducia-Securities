using NPOI.SS.Formula.Functions;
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
        //when the sale quantity is less than the facevalue
        //line 8
        public async Task Fvoci_LongplusSell_TB(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token)
        {
            var accountingInfo = await Initialize_TB(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;
            var creditAccount = bookingInfo.Portfolio_Type_Category == Portfolio_Type_Category.FVPL ? glMapping.NewInvestmentAccount : glMapping.FaceValueAccount;

            var calc = _discountCalculator.AllTreasuryBillCalculation(new()
            {
                FaceValue = - (bookingInfo.FaceValue),
                ValueDate = bookingInfo.ValueDate,
                MaturityDate = productInfo.MaturityDate,
                DiscountRate = bookingInfo.DiscountRate.Value,
                Basis = productInfo.CountBasis,
                PrevMtmAmount = bookingInfo.Mtm_Adjustment_Amount,
            }).Data;

            transaction.Discount_Premium = calc.DiscountPremium_LongSale;

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Long sale for ${bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",
                transactionSubSource = TransactionSubSource.SALEOFSECURITIES,
                requestId = transaction.JournalPostingReference
            };

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CBN_NostroAccount,
                debitAmount = AsPositive(calc.TotalConsideration),
                debitNarration = $"Consideration, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.Discount_PremiumAccount,
                debitAmount = AsPositive(calc.DiscountPremium_LongSale),
                debitNarration = $"discount/premium Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            });


            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Mtm_Adjustment_Account,
                creditAmount = AsPositive(calc.MtmAdjtAmt_LongSale),
                creditNarration = $"MTM  {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.ReserveAccount,
                debitAmount = AsPositive(calc.MtmAdjtAmt_LongSale),
                debitNarration = $"Reserve -Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = creditAccount,
                creditAmount = AsPositive(transaction.FaceValue),
                creditNarration = $"Face value of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            });

            var total = transaction.Consideration + calc.DiscountPremium_LongSale + -(transaction.FaceValue);
            //total = total * -1;

            //journal.creditEntries.Sum(c => c.creditAmount) + journal.debitEntries.Sum(c => c.debitAmount);
            //TODO: SET p OR L Amount

            if (total < 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.PorLAccount,
                    debitAmount = AsPositive(total),
                    debitNarration = $"P or Loss of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Sub_Category.ToString()} "
                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.PorLAccount,
                    creditAmount = AsPositive(total),
                    creditNarration = $"P or Loss of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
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

        //line 20
        public async Task Fvoci_ShortSale_TB(Guid bookingId, Guid requestId, SecurityTransaction transaction, AppUser user, string token)
        {
            var accountingInfo = await Initialize_TB(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;
            var creditAccount = bookingInfo.Portfolio_Type_Category == Portfolio_Type_Category.FVPL ? glMapping.NewInvestmentAccount : glMapping.FaceValueAccount;

            var calc = _discountCalculator.AllTreasuryBillCalculation(new()
            {
                FaceValue = - (bookingInfo.FaceValue),
                ValueDate = bookingInfo.ValueDate,
                MaturityDate = productInfo.MaturityDate,
                DiscountRate = bookingInfo.DiscountRate.Value,
                Basis = productInfo.CountBasis,
            }).Data;

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Short sale for security {bookingInfo.SecurityCode} {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",
                transactionSubSource = TransactionSubSource.SALEOFSECURITIES,
                requestId = transaction.JournalPostingReference
            };


            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CBN_NostroAccount,
                debitAmount = AsPositive(calc.TotalConsideration),
                debitNarration = $"Consideration, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.Discount_PremiumAccount,
                debitAmount = AsPositive(calc.DiscountPremium_ShortSale),
                debitNarration = $"Premium/Discount Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",

            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = creditAccount,
                creditAmount = AsPositive(transaction.FaceValue),
                creditNarration = $"Facevalue, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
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


        //line 16
        //over selling a long position
        public async Task Fvoci_OverSell_TB(Guid bookingId, Guid requestId, SecurityTransaction transaction, AppUser user, string token)
        {
            var accountingInfo = await Initialize_TB(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;
            var debitAccount = bookingInfo.Portfolio_Type_Category == Portfolio_Type_Category.FVPL ? glMapping.NewInvestmentAccount : glMapping.FaceValueAccount;
           
            var calc = _discountCalculator.AllTreasuryBillCalculation(new()
            {
                FaceValue = - (bookingInfo.FaceValue),
                ValueDate = bookingInfo.ValueDate,
                MaturityDate = productInfo.MaturityDate,
                DiscountRate = bookingInfo.DiscountRate.Value,
                Basis = productInfo.CountBasis,
                DiscountPremiumPrev = bookingInfo.Discount_Premium,
            }).Data;

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Short sale for security {bookingInfo.SecurityCode} {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",
                transactionSubSource = TransactionSubSource.SALEOFSECURITIES,
                requestId = transaction.JournalPostingReference
            };

            //DR Tbills HFT Alc/ Facevalue account     2,000,000.00
            //CR Discount/ Premium(258, 579.23)
            //CR CBN Nostro(1, 741, 420.77)

            //when you have 1million and you over sell 2million

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = debitAccount,
                debitAmount = AsPositive(bookingInfo.FaceValue),
                debitNarration = $"facevalue, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Discount_PremiumAccount,
                creditAmount = AsPositive(bookingInfo.DiscountValue.Value),
                creditNarration = $"Premium/Discount Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}",

            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = AsPositive(bookingInfo.Consideration),
                creditNarration = $"cn nostro, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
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
    }
}


//over-sell
//journal.AddDebitEntry(new()
//{
//    debitAccountNumber = glMapping.CBN_NostroAccount,
//    debitAmount = AsPositive(calc.TotalConsideration),
//    debitNarration = $"Consideration, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
//});

//journal.AddDebitEntry(new()
//{
//    debitAccountNumber = glMapping.Discount_PremiumAccount,
//    debitAmount = AsPositive(calc.DiscountPremium_OverSell),
//    debitNarration = $"Premium/Discount Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",

//});

//journal.AddDebitEntry(new()
//{
//    debitAccountNumber = glMapping.Mtm_Adjustment_Account,
//    debitAmount = -(bookingInfo.Mtm_Adjustment_Amount),
//    debitNarration = $"MTM adjustment, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
//});

//journal.AddCreditEntry(new()
//{
//    creditAccountNumber = glMapping.ReserveAccount,
//    creditAmount = AsPositive(bookingInfo.Mtm_Adjustment_Amount),
//    creditNarration = $"Reserve Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",

//});

//journal.AddCreditEntry(new()
//{
//    creditAccountNumber = creditAccount,
//    creditAmount = AsPositive(transaction.FaceValue),
//    creditNarration = $"AFS Bond, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
//});

//var total = calc.TotalConsideration + calc.DiscountPremium_OverSell + (-transaction.FaceValue);
//if (total < 0)
//{
//    journal.AddDebitEntry(new()
//    {
//        debitAccountNumber = glMapping.PorLAccount,
//        debitAmount = AsPositive(total),
//        debitNarration = $"Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
//    });
//}
//else
//{
//    journal.AddCreditEntry(new()
//    {
//        creditAccountNumber = glMapping.PorLAccount,
//        creditAmount = AsPositive(total),
//        creditNarration = $"Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
//    });

//}