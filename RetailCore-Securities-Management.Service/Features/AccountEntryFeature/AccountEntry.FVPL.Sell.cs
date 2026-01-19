using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using static Azure.Core.HttpHeader;

namespace RetailCore_Securities_Management.Service.Features.AccountEntryFeature
{
    public partial class AccountEntry
    {
        //when the sale quantity is less than the facevalue
        public async Task LongplusSell(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token)
        {
            var accountingInfo = await Initialize(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;

            var calc = _calculator.AllBondCalc(new()
            {
                CleanPrice = transaction.Price,
                FaceValue = transaction.FaceValue,
                CouponRate = productInfo.CouponRate.Value,
                Interval = productInfo.CouponFrequency.Value,
                CurrentFaceValuePostition = - (bookingInfo.Position),
                CurrentMtmAdjustmentAmount = 0,
                CurrrentDiscountPremiumAmount = bookingInfo.Discount_Premium,
                ValueDate = bookingInfo.ValueDate,
                MaturityDate = productInfo.MaturityDate,

            }).Data;

            transaction.Discount_Premium = calc.DiscountPremiumAmountShortBuyLongSale;

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Long sale for ${bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}",
                transactionSubSource = TransactionSubSource.SALEOFSECURITIES,
                requestId = transaction.JournalPostingReference
            };
            
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CBN_NostroAccount,
                debitAmount = AsPositive(transaction.Consideration),
                debitNarration = $"Consideration, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
            });

            if (calc.DiscountPremiumAmountShortBuyLongSale < 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.Discount_PremiumAccount,
                    debitAmount = AsPositive(calc.DiscountPremiumAmountShortBuyLongSale),
                    debitNarration = $"discount/premium Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()} "
                });
            }

            else if (AsPositive(calc.DiscountPremiumAmountShortBuyLongSale) > 0)
            {
                    journal.AddCreditEntry(new()
                    {
                        creditAccountNumber = glMapping.Discount_PremiumAccount,
                        creditAmount = AsPositive(calc.DiscountPremiumAmountShortBuyLongSale),
                        creditNarration = $"discount/premium Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()} "
                    });
            }

            if (AsPositive(calc.MtmAdjtAmtLongSaleShortBuy) != 0)
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.Mtm_Adjustment_Account,
                    creditAmount = AsPositive(calc.MtmAdjtAmtLongSaleShortBuy),
                    creditNarration = $"MTM  {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
                });
            }

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.NewInvestmentAccount,
                creditAmount = AsPositive(transaction.FaceValue),
                creditNarration = $"Face value of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
            });

            if (calc.CouponReceivable != 0)
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.CouponRecievableAccount,
                    creditAmount = AsPositive( calc.CouponReceivable),
                    creditNarration = $"Coupon {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
                });
            }

            var total = -(transaction.Consideration) + calc.DiscountPremiumAmountShortBuyLongSale + calc.MtmAdjtAmtLongSaleShortBuy + transaction.FaceValue + calc.CouponReceivable;
            total = total * -1;

            //journal.creditEntries.Sum(c => c.creditAmount) + journal.debitEntries.Sum(c => c.debitAmount);
            //TODO: SET p OR L Amount
           
            if (total < 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.PorLAccount,
                    debitAmount = AsPositive(total),
                    debitNarration = $"P or Loss of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.PorLAccount,
                    creditAmount = AsPositive(total),
                    creditNarration = $"P or Loss of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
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
        public async Task ShortSale(Guid bookingId, Guid requestId,SecurityTransaction transaction, AppUser user, string token, CalcInvestmentBondResponse calc)
        {
            var accountingInfo = await Initialize(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;

            //var calc = _calculator.AllBondCalc(new()
            //{
            //    CleanPrice = transaction.Price,
            //    FaceValue = transaction.FaceValue,
            //    CouponRate = productInfo.CouponRate.Value,
            //    Interval = productInfo.CouponFrequency.Value,
            //    ValueDate = bookingInfo.ValueDate,
            //    MaturityDate = productInfo.MaturityDate,
            //}).Data;

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Short sale for security {bookingInfo.SecurityCode} {bookingInfo.Portfolio_Type_Category.ToString()}",
                transactionSubSource = TransactionSubSource.SALEOFSECURITIES,
                requestId = transaction.JournalPostingReference
            };

            //dr: cust acct : consideration amount
            //cr: cbn nostro : consideration amount

            //dr; cbn nostro : consideration
            //dr: premium discount
            //cr: New Investment account
            //cr: coupon receivable


            /*
                Dome Doc 
             
                Dr Cash  = Sale proceeds
                Cr Short Securities – Face Value
                Cr Short Sale Holding / Suspense (if needed)
                
                Dr Interest Expense
                Cr Accrued Interest Payable
             */

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CBN_NostroAccount,
                debitAmount = AsPositive(calc.BondConsideration),
                debitNarration = $"Consideration, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
            });

            //journal.AddDebitEntry(new()
            //{
            //    debitAccountNumber = glMapping.Discount_PremiumAccount,
            //    debitAmount = AsPositive(calc.DiscountPremiumAmount),
            //    debitNarration = $"discount premium, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
            //});

            if (calc.DiscountPremiumAmount > 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.Discount_PremiumAccount,
                    debitAmount = AsPositive(calc.DiscountPremiumAmount),
                    debitNarration = $"discount premium, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
                });
            }
            else if (calc.DiscountPremiumAmount < 0)
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.Discount_PremiumAccount,
                    creditAmount = calc.DiscountPremiumAmount,
                    creditNarration = $"discount premium, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
                });
            }

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.NewInvestmentAccount,
                creditAmount =AsPositive(transaction.FaceValue),
                creditNarration = $"Face value, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
            });

            if (calc.CouponReceivable != 0)
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.CouponRecievableAccount,
                    creditAmount =AsPositive(calc.CouponReceivable),
                    creditNarration = $"coupon receivable, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
                });
            }

            if (bookingInfo.BookingType == BookingType.Customer)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = accountingInfo.portfolio.AccountNumber,
                    debitAmount = AsPositive(calc.BondConsideration),
                    debitNarration = $"Customer Consideration debit of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
                });

                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.CBN_NostroAccount,
                    creditAmount = AsPositive(calc.BondConsideration),
                    creditNarration = $"Customer consideration credit of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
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
        public async Task OverSell(Guid bookingId, Guid requestId, SecurityTransaction st, AppUser user, string token)
        {
            var accountingInfo = await Initialize(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;

            var calc = _calculator.AllBondCalc(new()
            {
                CleanPrice = st.Price,
                FaceValue = st.FaceValue,
                CouponRate = productInfo.CouponRate.Value,
                Interval = productInfo.CouponFrequency.Value,

                ValueDate = bookingInfo.ValueDate,
                MaturityDate = productInfo.MaturityDate,

            }).Data;


            /*
                1. -1200000M debit for face value
                2. -833.33 debit for coupon receivable
                3. Credit 1308833.33M to CBN_NostroAccount
                4. crdit 108000.00M to premium discount
                
                           
                    1200000
                    833.33
                    
                    1308833.33
                    108000.00
                    
                    Dr: 1.20083e6
                    Cr : 1.41683e6
             */

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Short sale for security {bookingInfo.SecurityCode} {bookingInfo.Portfolio_Type_Category.ToString()}",
                transactionSubSource = TransactionSubSource.SALEOFSECURITIES,
                requestId = st.JournalPostingReference  
            };

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.NewInvestmentAccount,
                debitAmount = AsPositive(st.FaceValue),
                debitNarration = $"FaceValue, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
            });

            if (calc.CouponReceivable != 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.CouponRecievableAccount,
                    debitAmount = AsPositive(calc.CouponReceivable),
                    debitNarration = $"coupon receivable, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}",

                });
            }

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = AsPositive(calc.BondConsideration),
                creditNarration = $"Consideration, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
            });

            if (calc.DiscountPremiumAmount > 0 && calc.DiscountPremiumAmount != 0) 
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.Discount_PremiumAccount,
                    debitAmount = AsPositive(calc.DiscountPremiumAmount),
                    debitNarration = $"Premium/Discount  Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
                });
            }
            else if (calc.DiscountPremiumAmount < 0 && calc.DiscountPremiumAmount != 0)
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.Discount_PremiumAccount,
                    creditAmount = AsPositive(calc.DiscountPremiumAmount),
                    creditNarration = $"Premium/Discount  Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
                });
            }


            journal.ValidateJournal(user);

            journal.valueDate = st.ValueDate;
            journal.isFuture = st.IsFutureTransaction;

            var journalResponse = await _journalPostService.PostJournal(journal, user, token);

            st.JournalPayload = System.Text.Json.JsonSerializer.Serialize(journal);
            st.JournalResponse = System.Text.Json.JsonSerializer.Serialize(journalResponse);
            st.TransactionId = journalResponse?.value?.transactionId;
            st.CustomerAccountNumber = accountingInfo.portfolio?.AccountNumber;
            st.BankInternalAccount = glMapping.CBN_NostroAccount;
        }
    }
}


//oversell
//journal.AddDebitEntry(new()
//{
//    debitAccountNumber = glMapping.CBN_NostroAccount,
//    debitAmount =AsPositive( calc.BondConsideration),
//    debitNarration = $"Consideration, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
//});

//journal.AddDebitEntry(new()
//{
//    debitAccountNumber = glMapping.Discount_PremiumAccount,
//    debitAmount = AsPositive( calc.DiscountPremiumAmount),
//    debitNarration = $"Premium/Discount Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}",

//});

////TODO: why mupleple discount/premium value

//if (calc.DiscountPremiumAmount < 0)
//{
//    journal.AddDebitEntry(new()
//    {
//        debitAccountNumber = glMapping.Discount_PremiumAccount,
//        debitAmount = calc.DiscountPremiumAmount,
//        debitNarration = $"Premium/Discount Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}",

//    });
//}
//else
//{
//    journal.AddCreditEntry(new()
//    {
//        creditAccountNumber = glMapping.Discount_PremiumAccount,
//        creditAmount = calc.DiscountPremiumAmount,
//        creditNarration = $"Premium/Discount Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}",

//    });
//}

//journal.AddCreditEntry(new()
//{
//    creditAccountNumber = glMapping.Mtm_Adjustment_Account,
//    creditAmount = calc.MtmAdjtAmtLongSaleShortBuy,
//    creditNarration = $"MTM adjustment, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
//});

//journal.AddCreditEntry(new()
//{
//    creditAccountNumber = glMapping.NewInvestmentAccount,
//    creditAmount = st.FaceValue,
//    creditNarration = $"Facevalue, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
//});

//journal.AddCreditEntry(new()
//{
//    creditAccountNumber = glMapping.CouponRecievableAccount,
//    creditAmount = calc.CouponReceivable,
//    creditNarration = $"Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
//});

//var total = calc.BondConsideration + calc.DiscountPremiumAmount + calc.MtmAdjtAmtLongSaleShortBuy + st.FaceValue + calc.CouponReceivable;

////TODO: PL Amount
//if (total < 0)
//{
//    journal.AddDebitEntry(new()
//    {
//        debitAccountNumber = glMapping.PorLAccount,
//        debitAmount = AsPositive(total),
//        debitNarration = $"Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
//    });
//}
//else
//{
//    journal.AddCreditEntry(new()
//    {
//        creditAccountNumber = glMapping.PorLAccount,
//        creditAmount = AsPositive(total),
//        creditNarration = $"Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
//    });

//}


//shortsale
//if (calc.DiscountPremiumAmount < 0)
//{
//    journal.AddDebitEntry(new()
//    {
//        debitAccountNumber = glMapping.Discount_PremiumAccount,
//        debitAmount = AsPositive(calc.DiscountPremiumAmount),
//        debitNarration = $"Premium/Discount Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}",

//    });
//}
//else
//{
//    journal.AddCreditEntry(new()
//    {
//        creditAccountNumber = glMapping.Discount_PremiumAccount,
//        creditAmount = AsPositive(calc.DiscountPremiumAmount),
//        creditNarration = $"Premium/Discount Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}",

//    });
//}