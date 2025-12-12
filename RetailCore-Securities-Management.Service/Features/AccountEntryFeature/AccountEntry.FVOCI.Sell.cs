using NPOI.SS.Formula.Functions;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static Azure.Core.HttpHeader;

namespace RetailCore_Securities_Management.Service.Features.AccountEntryFeature
{
   public partial class AccountEntry
    {

        //when the sale quantity is less than the facevalue
        //line 8
        public async Task Fvoci_LongplusSell(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token)
        {
            /*
                DR      CBN Nostro              60, 097.46
                DR      Discount/ Premium       333.77
                CR      MTM Adjustment          461.42
                CR      Face value account      60,000.00
                CR      Coupon Receivable       97.46
                DR      P or L                  127.66
            */

            var accountingInfo = await Initialize(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;

            var calc = _calculator.AllBondCalc(new()
            {
                CleanPrice = transaction.Price,
                FaceValue = -(transaction.FaceValue),
                CouponRate = productInfo.CouponRate.Value,
                Interval = productInfo.CouponFrequency.Value,
                CurrentFaceValuePostition = -(bookingInfo.Position),
                CurrentMtmAdjustmentAmount = 0,
                CurrrentDiscountPremiumAmount = bookingInfo.Discount_Premium,
                ValueDate = bookingInfo.ValueDate,
                MaturityDate = productInfo.MaturityDate,
            }).Data;

            transaction.Discount_Premium = calc.DiscountPremiumAmountShortBuyLongSale;

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Long sale for ${bookingInfo.SecurityName}",
                transactionSubSource = TransactionSubSource.SALEOFSECURITIES,
                requestId = transaction.JournalPostingReference
            };

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CBN_NostroAccount,
                debitAmount = AsPositive(transaction.Consideration),
                debitNarration = $"Consideration, Sale of {bookingInfo.SecurityName}"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.Discount_PremiumAccount,
                debitAmount = AsPositive(calc.DiscountPremiumAmountShortBuyLongSale),
                debitNarration = $"discount/premium Sale of {bookingInfo.SecurityName}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Mtm_Adjustment_Account,
                creditAmount = AsPositive(calc.MtmAdjtAmtLongSaleShortBuy),
                creditNarration = $"MTM adjustment {bookingInfo.SecurityName}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.FaceValueAccount,
                creditAmount = AsPositive(transaction.FaceValue),
                creditNarration = $"Face value of {bookingInfo.SecurityName}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CouponRecievableAccount,
                creditAmount = AsPositive(calc.CouponReceivable),
                creditNarration = $"Coupon receivable of {bookingInfo.SecurityName}"
            });


            //journal.AddCreditEntry(new()
            //{
            //    creditAccountNumber = glMapping.PorLAccount,
            //    creditAmount = AsPositive(calc.MtmAdjtAmtLongSaleShortBuy),
            //    creditNarration = $"P or Loss of {bookingInfo.SecurityName}"
            //});

            //var total = transaction.Consideration + calc.DiscountPremiumAmountShortBuyLongSale + calc.MtmAdjtAmtLongSaleShortBuy + -(transaction.FaceValue) + -(calc.CouponReceivable);
            //total = total * -1;

            // Formula: (FaceValue * (CleanPrice / 100)) - (DiscountPremium + MTM + FaceValue)
            var PorL = (transaction.FaceValue * (transaction.Price / 100)) - (calc.DiscountPremiumAmountShortBuyLongSale + calc.MtmAdjtAmtLongSaleShortBuy + transaction.FaceValue);

            //journal.creditEntries.Sum(c => c.creditAmount) + journal.debitEntries.Sum(c => c.debitAmount);
            //TODO: SET p OR L Amount

            if (PorL < 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.PorLAccount,
                    debitAmount = AsPositive(PorL),
                    debitNarration = $"debit P or Loss of {bookingInfo.SecurityName}"
                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.PorLAccount,
                    creditAmount = AsPositive(PorL),
                    creditNarration = $"credit P or Loss of {bookingInfo.SecurityName}"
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
        public async Task Fvoci_ShortSale(Guid bookingId, Guid requestId, SecurityTransaction transaction, AppUser user, string token, CalcInvestmentBondResponse calc  )
        {
            var accountingInfo = await Initialize(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;

            //var calc = _calculator.AllBondCalc(new()
            //{
            //    CleanPrice = transaction.Price,
            //    FaceValue = -(transaction.FaceValue),
            //    CouponRate = productInfo.CouponRate.Value,
            //    Interval = productInfo.CouponFrequency.Value,

            //    ValueDate = bookingInfo.ValueDate,
            //    MaturityDate = productInfo.MaturityDate,

            //}).Data;

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Short sale for security {bookingInfo.SecurityCode}",
                transactionSubSource = TransactionSubSource.SALEOFSECURITIES,
            };

            //dr: cust acct : consideration amount
            //cr: cbn nostro : consideration amount

            //dr: Discount / Premium
            //dr: CBN Nostro
            //Cr: Facevalue Account
            //Cr: Coupon Receivable

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.Discount_PremiumAccount,
                debitAmount = AsPositive(calc.DiscountPremiumAmount),
                debitNarration = $"Premium/Discount, Sale of {bookingInfo.SecurityName}"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CBN_NostroAccount,
                debitAmount = AsPositive(calc.BondConsideration),
                debitNarration = $"Consideration, Sale of {bookingInfo.SecurityName}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.FaceValueAccount,
                creditAmount = AsPositive(transaction.FaceValue),
                creditNarration = $"Face Value Sale of {bookingInfo.SecurityName}",
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CouponRecievableAccount,
                creditAmount = AsPositive(calc.CouponReceivable),
                creditNarration = $"coupon receivable Sale of {bookingInfo.SecurityName}",
            });

            if (bookingInfo.BookingType == BookingType.Customer)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = accountingInfo.portfolio.AccountNumber,
                    debitAmount = AsPositive(transaction.Consideration),
                    debitNarration = $"Consideration, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
                });

                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.CBN_NostroAccount,
                    creditAmount = AsPositive(transaction.Consideration),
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

        //line 16

        //over selling a long position
        public async Task Fvoci_OverSell(Guid bookingId, Guid requestId, SecurityTransaction transaction, AppUser user, string token)
        {
            var accountingInfo = await Initialize(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;

            var calc = _calculator.AllBondCalc(new()
            {
                CleanPrice = transaction.Price,
                FaceValue = -(transaction.FaceValue),
                CouponRate = productInfo.CouponRate.Value,
                Interval = productInfo.CouponFrequency.Value,

                ValueDate = bookingInfo.ValueDate,
                MaturityDate = productInfo.MaturityDate,

            }).Data;

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Short sale for security {bookingInfo.SecurityCode}",
                transactionSubSource = TransactionSubSource.SALEOFSECURITIES,
            };

            //Facevalue Account           1,000,000.00
            //Coupon Receivable           9,861.88
            //Discount / Premium          10, 000.00
            //CBN Nostro(consideration)   999, 861.88

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.FaceValueAccount,
                debitAmount = AsPositive(transaction.FaceValue),
                debitNarration = $"Face Value, Sale of {bookingInfo.SecurityName}"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CouponRecievableAccount,
                debitAmount = AsPositive(calc.CouponReceivable),
                debitNarration = $"Consideration, Sale of {bookingInfo.SecurityName}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Discount_PremiumAccount,
                creditAmount = AsPositive(calc.DiscountPremiumAmount),
                creditNarration = $"Premium/Discount Sale of {bookingInfo.SecurityName}",
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = AsPositive(calc.BondConsideration),
                creditNarration = $"consideration Sale of {bookingInfo.SecurityName}",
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




//if (calc.DiscountPremiumAmount < 0)
//{
//    journal.AddDebitEntry(new()
//    {
//        debitAccountNumber = glMapping.Discount_PremiumAccount,
//        debitAmount = AsPositive(calc.DiscountPremiumAmount),
//        debitNarration = $"Premium/Discount Sale of {bookingInfo.SecurityName}",

//    });
//}
//else
//{
//    journal.AddCreditEntry(new()
//    {
//        creditAccountNumber = glMapping.Discount_PremiumAccount,
//        creditAmount = AsPositive(calc.DiscountPremiumAmount),
//        creditNarration = $"Premium/Discount Sale of {bookingInfo.SecurityName}",

//    });
//}

//journal.AddCreditEntry(new()
//{
//    creditAccountNumber = glMapping.FaceValueAccount,
//    creditAmount = AsPositive(transaction.FaceValue),
//    creditNarration = $"Facevalue, Sale of {bookingInfo.SecurityName}"
//});

//journal.AddCreditEntry(new()
//{
//    creditAccountNumber = glMapping.CouponRecievableAccount,
//    creditAmount = AsPositive(calc.CouponReceivable),
//    creditNarration = $"Sale of {bookingInfo.SecurityName}"
//});


//Facevalue Account               1,000,000.00
//Coupon Receivable               9,861.88
//Discount / Premium              10, 000.00
//CBN Nostro(consideration)       999, 861.88

//journal.AddDebitEntry(new()
//{
//    debitAccountNumber = glMapping.CBN_NostroAccount,
//    debitAmount = AsPositive(calc.BondConsideration),
//    debitNarration = $"Consideration, Sale of {bookingInfo.SecurityName}"
//});

//journal.AddDebitEntry(new()
//{
//    debitAccountNumber = glMapping.Discount_PremiumAccount,
//    debitAmount = AsPositive(bookingInfo.Discount_Premium),
//    debitNarration = $"Premium/Discount Sale of {bookingInfo.SecurityName}",

//});

////TODO: why mupleple discount/premium value

//if (calc.DiscountPremiumAmount < 0)
//{
//    journal.AddDebitEntry(new()
//    {
//        debitAccountNumber = glMapping.Discount_PremiumAccount,
//        debitAmount = calc.DiscountPremiumAmount,
//        debitNarration = $"Premium/Discount Sale of {bookingInfo.SecurityName}",

//    });
//}
//else
//{
//    journal.AddCreditEntry(new()
//    {
//        creditAccountNumber = glMapping.Discount_PremiumAccount,
//        creditAmount = calc.DiscountPremiumAmount,
//        creditNarration = $"Premium/Discount Sale of {bookingInfo.SecurityName}",

//    });
//}

//journal.AddCreditEntry(new()
//{
//    creditAccountNumber = glMapping.Mtm_Adjustment_Account,
//    creditAmount = bookingInfo.Mtm_Adjustment_Amount,
//    creditNarration = $"MTM adjustment, Sale of {bookingInfo.SecurityName}"
//});

//journal.AddDebitEntry(new()
//{
//    debitAccountNumber = glMapping.ReserveAccount,
//    debitAmount = AsPositive(bookingInfo.Mtm_Adjustment_Amount),
//    debitNarration = $"Reserve Sale of {bookingInfo.SecurityName}",

//});

//journal.AddCreditEntry(new()
//{
//    creditAccountNumber = glMapping.PorLAccount,
//    creditAmount = AsPositive(bookingInfo.Mtm_Adjustment_Amount),
//    creditNarration = $"Sale of {bookingInfo.SecurityName}"
//});

//journal.AddCreditEntry(new()
//{
//    creditAccountNumber = glMapping.NewInvestmentAccount,
//    creditAmount = AsPositive(transaction.FaceValue),
//    creditNarration = $"AFS Bond, Sale of {bookingInfo.SecurityName}"
//});

//journal.AddCreditEntry(new()
//{
//    creditAccountNumber = glMapping.CouponRecievableAccount,
//    creditAmount = AsPositive(calc.CouponReceivable),
//    creditNarration = $"Sale of {bookingInfo.SecurityName}"
//});

//var total = calc.BondConsideration + (-bookingInfo.Discount_Premium) + calc.DiscountPremiumAmount + (-bookingInfo.Mtm_Adjustment_Amount) + (-transaction.FaceValue) + (-calc.CouponReceivable);

////TODO: PL Amount
////if (total < 0)
////{
////    journal.AddDebitEntry(new()
////    {
////        debitAccountNumber = glMapping.PorLAccount,
////        debitAmount = AsPositive(total),
////        debitNarration = $"Sale of {bookingInfo.SecurityName}"
////    });
////}
////else
////{
////    journal.AddCreditEntry(new()
////    {
////        creditAccountNumber = glMapping.PorLAccount,
////        creditAmount = AsPositive(total),
////        creditNarration = $"Sale of {bookingInfo.SecurityName}"
////    });

////}

//if (total < 0)
//{
//    journal.AddDebitEntry(new()
//    {
//        debitAccountNumber = glMapping.PorLAccount,
//        debitAmount = AsPositive(total),
//        debitNarration = $"Sale of {bookingInfo.SecurityName}"
//    });
//}
//else
//{
//    journal.AddCreditEntry(new()
//    {
//        creditAccountNumber = glMapping.PorLAccount,
//        creditAmount = AsPositive(total),
//        creditNarration = $"Sale of {bookingInfo.SecurityName}"
//    });

//}

/*
FVOCI LONG + SELL
journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CBN_NostroAccount,
                debitAmount = AsPositive(transaction.Consideration),
                debitNarration = $"Consideration, Sale of {bookingInfo.SecurityName}"
            });

            if (calc.DiscountPremiumAmountShortBuyLongSale < 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.Discount_PremiumAccount,
                    debitAmount = AsPositive(calc.DiscountPremiumAmountShortBuyLongSale),
                    debitNarration = $"discount/premium Sale of {bookingInfo.SecurityName}"
                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.Discount_PremiumAccount,
                    creditAmount = AsPositive(calc.DiscountPremiumAmountShortBuyLongSale),
                    creditNarration = $"discount/premium Sale of {bookingInfo.SecurityName}"
                });
            }

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Mtm_Adjustment_Account,
                creditAmount = AsPositive(calc.MtmAdjtAmtLongSaleShortBuy),
                creditNarration = $"MTM  {bookingInfo.SecurityName}"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.ReserveAccount,
                debitAmount = AsPositive(calc.MtmAdjtAmtLongSaleShortBuy),
                debitNarration = $"Reserve -Sale of {bookingInfo.SecurityName}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.PorLAccount,
                creditAmount = AsPositive(calc.MtmAdjtAmtLongSaleShortBuy),
                creditNarration = $"P or Loss of {bookingInfo.SecurityName}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.NewInvestmentAccount,
                creditAmount = AsPositive(transaction.FaceValue),
                creditNarration = $"Face value of {bookingInfo.SecurityName}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CouponRecievableAccount,
                creditAmount = AsPositive(calc.CouponReceivable),
                creditNarration = $"Coupon {bookingInfo.SecurityName}"
            });

            var total = transaction.Consideration + calc.DiscountPremiumAmountShortBuyLongSale + calc.MtmAdjtAmtLongSaleShortBuy + -(transaction.FaceValue) + -(calc.CouponReceivable);
            total = total * -1;

            //journal.creditEntries.Sum(c => c.creditAmount) + journal.debitEntries.Sum(c => c.debitAmount);
            //TODO: SET p OR L Amount

            if (total < 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.PorLAccount,
                    debitAmount = AsPositive(total),
                    debitNarration = $"P or Loss of {bookingInfo.SecurityName}"
                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.PorLAccount,
                    creditAmount = AsPositive(total),
                    creditNarration = $"P or Loss of {bookingInfo.SecurityName}"
                });
            }

 */