using DocumentFormat.OpenXml.Spreadsheet;
using NPOI.SS.Formula.Functions;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures;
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
        // Line 1
        private async Task<(PortfolioCategory glMapping, SecurityBooking booking, Product product, CustomerPortfolio portfolio)> Initialize_TB(Guid bookingId)
        {
            var booking = await _repoBooking.GetByIdAsync(bookingId);
            if (booking is null)
                throw new ValidationException("Booking record not found");

            var product = await _repoProduct.GetByIdAsync(booking.ProductId);
      
            if (product is null)
                throw new ValidationException("Product not found");
            
            //TODO:UPDATE THIS

            //var portfolioAccountDetails = await _repoPortfolioCategory.GetBy(c => c.Category == booking.Portfolio_Type_Category && c.Sub_Category == product.InterestBearingInstrumentType.Value);
            //&& c.Sub_Category == booking.Portfolio_Type_Sub_Category);

            var sanitizedValue = product.InstrumentName.Replace(" ", "_");
            var subCategoryEnum = Enum.Parse<Security_Category>(sanitizedValue);
            var portfolioAccountDetails = await _repoPortfolioCategory.GetBy(c =>
               c.Category == booking.Portfolio_Type_Category &&
               c.Sub_Category == subCategoryEnum &&
               !c.Deleted);
           
            
            if (portfolioAccountDetails is null)
                throw new ValidationException($"Portfolio mapping not found for {booking.Portfolio_Type_Category} and {booking.Portfolio_Type_Sub_Category}");
          
            CustomerPortfolio portfolio = null;
          
            if (booking.BookingType == BookingType.Customer)
            {
                var customerPortfolio = await _customerPortfolioService.GetDetails(booking.CustomerPortfolioId.Value);
                portfolio = customerPortfolio.Data;
            }

            return (portfolioAccountDetails, booking, product, portfolio);
        }

        public async Task LongBuy_TB(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token)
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
            };


            //debit facevalue
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = debitAccount,
                debitAmount = bookingInfo.FaceValue,
                debitNarration = $"Debit of facevalue for {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()} security"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Discount_PremiumAccount,
                creditAmount = AsPositive(calc.DiscountPremium_LongBuy),
                creditNarration = $"Premium/Discount {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            });

            if (bookingInfo.BookingType == BookingType.CouterParty)
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.CBN_NostroAccount,
                    creditAmount = calc.TotalConsideration,
                    creditNarration = $"Booking Consideration {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = accountingInfo.portfolio.AccountNumber,
                    creditAmount = calc.TotalConsideration,
                    creditNarration = $"Booking Consideration {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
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

        //still a long plus buy
        public async Task AdditionalPurchase_TB(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token)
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

            //Tbills HFT Alc facevalue(150,000,000.00)
            //Discount / Premium     6,393,442.62
            //CBN Nostro   143,606,557.38

            //Tbills HFT Alc facevalue(350, 000, 000.00)
            //Discount / Premium     17,155,737.70
            //CBN Nostro   332,844,262.30

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = debitAccount,
                debitAmount = AsPositive(bookingInfo.FaceValue),
                debitNarration = $"Facevalue for buy {bookingInfo.SecurityName} security / {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Discount_PremiumAccount,
                creditAmount = AsPositive(bookingInfo.DiscountValue.Value),
                creditNarration = $"Discount/Premium for long position  buy {bookingInfo.SecurityName} security / {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = AsPositive(calc.TotalConsideration),
                creditNarration = $"Consideration for long position  buy {bookingInfo.SecurityName} security / {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",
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

        // Line 3
        public async Task TopUp_TB(Guid bookingId, NewBookingModel model, AppUser user, SecurityTransaction transaction, string token)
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
                reconciliationRemarks = $"Additional buy for security {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
            };

            //Tbills HFT Alc facevalue(150,000,000.00)
            //Discount / Premium     6,393,442.62
            //CBN Nostro   143,606,557.38
            //     -
            
            //Tbills HFT Alc facevalue(350, 000, 000.00)
            //Discount / Premium     17,155,737.70
            //CBN Nostro   332,844,262.30

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = debitAccount,
                debitAmount = AsPositive(model.FaceValue.Value),
                debitNarration = $"Facevalue for buy {bookingInfo.SecurityName} security / {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Discount_PremiumAccount,
                creditAmount = AsPositive(model.DiscountValue.Value),
                creditNarration = $"Discount/Premium for long position  buy {bookingInfo.SecurityName} security / {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = AsPositive(model.Consideration.Value),
                creditNarration = $"Consideration for long position  buy {bookingInfo.SecurityName} security / {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",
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

        //line 28
        //when facevalue is negative and you buy it into positive or zerorized
        public async Task OverBuyingTopUp_TB(Guid bookingId, NewBookingModel model, AppUser user, SecurityTransaction transaction, string token)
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
                reconciliationRemarks = $"Over buying into long postion for security {bookingInfo.SecurityName} / {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
            };

            //DR Tbills HFT Alc/ Investment Account(2, 000, 000.00)
            //CR Discount/ Premium     258,579.23
            //CR CBN Nostro   1,741,420.77

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = debitAccount,
                debitAmount = AsPositive(model.FaceValue.Value),
                debitNarration = $"Facevalue for buy {bookingInfo.SecurityName} security / {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Discount_PremiumAccount,
                creditAmount = AsPositive(model.DiscountValue.Value),
                creditNarration = $"Discount/Premium for long position  buy {bookingInfo.SecurityName} security / {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = AsPositive(model.Consideration.Value),
                creditNarration = $"Consideration for long position  buy {bookingInfo.SecurityName} security / {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",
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

        //when the face value will still be in negative after deducting
        public async Task ShortBuy_TB(Guid bookingId, Guid requestId, AppUser user, DateOnly valueDate, decimal cleanPrice, decimal faceValue, decimal mtmAdjustment, SecurityTransaction transaction, string token)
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

            //counter Party
            //DR Tbills HFT Alc/ Facevalue account(500, 000.00)
            //CR Discount/ Premium     64,644.81
            //CR CBN Nostro   435,355.19

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Short buy for security {bookingInfo.SecurityName} / {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
            };

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = debitAccount,
                debitAmount = AsPositive(bookingInfo.FaceValue),
                debitNarration = $"Face value for short buy {bookingInfo.SecurityName}  / {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Discount_PremiumAccount,
                creditAmount = AsPositive(bookingInfo.DiscountValue.Value),
                creditNarration = $"Discount/premium for shot buy {bookingInfo.SecurityName} /  {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = AsPositive(calc.TotalConsideration),
                creditNarration = $"Consideration for short buy {bookingInfo.SecurityName}  /  {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            });

            //if (bookingInfo.BookingType == BookingType.CouterParty)
            //{
            //    journal.AddCreditEntry(new()
            //    {
            //        creditAccountNumber = glMapping.CBN_NostroAccount,
            //        creditAmount = AsPositive(calc.TotalConsideration),
            //        creditNarration = $"Consideration for short buy {bookingInfo.SecurityName}  /  {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            //    });
            //}
            //else
            //{
            //    journal.AddCreditEntry(new()
            //    {
            //        creditAccountNumber = accountingInfo.portfolio.AccountNumber,
            //        creditAmount = AsPositive(calc.TotalConsideration),
            //        creditNarration = $"Consideration for short buy {bookingInfo.SecurityName} / {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            //    });
            //}

            //var total = journal.creditEntries.Sum(c => c.creditAmount) + journal.debitEntries.Sum(c => c.debitAmount);

            ////TODO: PorL Amount
            //journal.AddCreditEntry(new()
            //{
            //    creditAccountNumber = glMapping.PorLAccount,
            //    creditAmount = AsPositive(total),
            //    creditNarration = $"P or L for shot buy {bookingInfo.SecurityName} / {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",

            //});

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


//journal.AddDebitEntry(new()
//{
//    debitAccountNumber = glMapping.Mtm_Adjustment_Account,
//    debitAmount = AsPositive(calc.MtmAdjtAmtLongBuy),
//    debitNarration = $"MTM Adjustment for long position  buy {bookingInfo.SecurityName} security",

//});

//journal.AddCreditEntry(new()
//{
//    creditAccountNumber = glMapping.CBN_NostroAccount,
//    creditAmount = calc.TotalConsideration,
//    creditNarration = $"Consideration for additional buy / {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
//});

//var total = faceValue + calc.DiscountPremium_LongBuy + calc.TotalConsideration;
////TODO: P or L
//if (total < 0)
//{
//    journal.AddDebitEntry(new()
//    {
//        debitAccountNumber = glMapping.PorLAccount,
//        debitAmount = AsPositive(total),
//        debitNarration = $"P or L for additional buy  {bookingInfo.SecurityName} / {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
//    });
//}
//journal.AddCreditEntry(new()
//{
//    creditAccountNumber = glMapping.PorLAccount,
//    creditAmount = AsPositive(total),
//    creditNarration = $"P or L for additional buy /{bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
//});

////TopUp_TB
//journal.AddDebitEntry(new()
//{
//    debitAccountNumber = debitAccount,
//    debitAmount = faceValue,
//    debitNarration = $"Facevalue for additional buy {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
//});

//journal.AddCreditEntry(new()
//{
//    creditAccountNumber = glMapping.CBN_NostroAccount,
//    creditAmount = calc.TotalConsideration,
//    creditNarration = $"Consideration for additional buy {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()} "
//});

//if (calc.DiscountPremium_LongBuy != 0)
//{
//    journal.AddCreditEntry(new()
//    {
//        creditAccountNumber = glMapping.Discount_PremiumAccount,
//        creditAmount = AsPositive(calc.DiscountPremium_LongBuy),
//        creditNarration = $"Discount/Premium for {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
//    });
//}

/*
   public async Task ShortBuy_TB(Guid bookingId, Guid requestId, AppUser user, DateOnly valueDate, decimal cleanPrice, decimal faceValue, decimal mtmAdjustment, SecurityTransaction transaction, string token)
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


            //DR Tbills HFT Alc/ Facevalue account(500, 000.00)
            //CR Discount/ Premium     64,644.81
            //CR CBN Nostro   435,355.19


            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Short buy for security {bookingInfo.SecurityName} / {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
            };


            journal.AddDebitEntry(new()
            {
                debitAccountNumber = debitAccount,
                debitAmount = bookingInfo.FaceValue,
                debitNarration = $"Face value for short buy {bookingInfo.SecurityName}  / {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Discount_PremiumAccount,
                creditAmount = AsPositive(calc.DiscountPremium_ShortSale),
                creditNarration = $"Discount/premium for shot buy {bookingInfo.SecurityName} /  {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",

            });

            if (bookingInfo.BookingType == BookingType.CouterParty)
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.CBN_NostroAccount,
                    creditAmount = AsPositive(calc.TotalConsideration),
                    creditNarration = $"Consideration for short buy {bookingInfo.SecurityName}  /  {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = accountingInfo.portfolio.AccountNumber,
                    creditAmount = AsPositive(calc.TotalConsideration),
                    creditNarration = $"Consideration for short buy {bookingInfo.SecurityName} / {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
                });
            }

            var total = journal.creditEntries.Sum(c => c.creditAmount) + journal.debitEntries.Sum(c => c.debitAmount);

            //TODO: PorL Amount
            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.PorLAccount,
                creditAmount = AsPositive(total),
                creditNarration = $"P or L for shot buy {bookingInfo.SecurityName} / {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",

            });

            journal.ValidateJournal(user);

            var journalResponse = await _journalPostService.PostJournal(journal, user, token);
            
            transaction.JournalPayload = System.Text.Json.JsonSerializer.Serialize(journal);
            transaction.JournalResponse = System.Text.Json.JsonSerializer.Serialize(journalResponse);
            transaction.TransactionId = journalResponse?.value?.transactionId;
            transaction.CustomerAccountNumber = accountingInfo.portfolio?.AccountNumber;
            transaction.BankInternalAccount = glMapping.CBN_NostroAccount;
        }
 */


//AdditionalPurchase_TB
//journal.AddDebitEntry(new()
//{
//    debitAccountNumber = debitAccount,
//    debitAmount = transaction.FaceValue,
//    debitNarration = $"Debit of facevalue for {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
//});

//journal.AddCreditEntry(new()
//{
//    creditAccountNumber = glMapping.Discount_PremiumAccount,
//    creditAmount = AsPositive(calc.DiscountPremium_LongBuy),
//    creditNarration = $"Premium/Discount {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
//});

//if (bookingInfo.BookingType == BookingType.CouterParty)
//{
//    journal.AddCreditEntry(new()
//    {
//        creditAccountNumber = glMapping.CBN_NostroAccount,
//        creditAmount = calc.TotalConsideration,
//        creditNarration = $"Booking Consideration {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
//    });
//}
//else
//{
//    journal.AddCreditEntry(new()
//    {
//        creditAccountNumber = accountingInfo.portfolio.AccountNumber,
//        creditAmount = calc.TotalConsideration,
//        creditNarration = $"Booking Consideration {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
//    });
//}