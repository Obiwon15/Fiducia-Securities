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

namespace RetailCore_Securities_Management.Service.Features.AccountEntryFeature
{
    public partial class AccountEntry
    {
        //long plus buy, Initial purchase
        public async Task Fvoci_LongBuy(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token, CalcInvestmentBondResponse calc )
        {
            /*
            FVOCI at PAR : when the face value is equal to the consideration
            DR	    AFS BOND(Face value account)	 1,500.00
            DR	    Coupon Receivable	             103.94
            CR	    Discount/Premium	             103.94 
            CR	    CBN Nostro	                     1,500.00


            FVOCI at premium : when consideration is > than faceValue
            DR	    AFS BOND(facevalue)	             1,500.00
            DR	    Coupon Receivable	             103.94
            CR	    Discount/Premium	             750.00
            CR	    CBN Nostro	                     2,353.94


            FVOCI at discount : when consideration is < than faceValue
            DR	    AFS BOND(faceValue)	            1,500.00
            DR	    Coupon Receivable	            103.94
            CR	    Discount/Premium	            1,350.00 
            CR	    CBN Nostro	                    253.94
             */

            var accountingInfo = await Initialize(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Buy for {bookingInfo.SecurityCode}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                requestId = transaction.JournalPostingReference
            };

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.FaceValueAccount,
                debitAmount = transaction.FaceValue,
                debitNarration = $"Debit of facevalue for {bookingInfo.SecurityName} security"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CouponRecievableAccount,
                debitAmount = calc.CouponReceivable,
                debitNarration = $"Coupon receivable for {bookingInfo.SecurityName} security"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Discount_PremiumAccount,
                creditAmount = AsPositive(calc.DiscountPremiumAmount),
                creditNarration = $"Premium/Discount"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = transaction.Consideration,
                creditNarration = $"Consideration"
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

        public async Task Fvoci_AdditionalPurchase(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token, CalcInvestmentBondResponse calc)
        {
            /*
                FVOCI additional purchase
                DR	    AFS BOND(Face value account)	3,500.00
                DR	    Coupon Receivable	            347.53)
                CR	    Discount/Premium	            347.53 
                CR	    CBN Nostro	                    3,500.00
            */

            var accountingInfo = await Initialize(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;
           
            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Buy for {bookingInfo.SecurityCode}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                requestId = transaction.JournalPostingReference
            };

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.FaceValueAccount,
                debitAmount = transaction.FaceValue,
                debitNarration = $"Debit of facevalue for {bookingInfo.SecurityName} security"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CouponRecievableAccount,
                debitAmount = AsPositive(calc.CouponReceivable),
                debitNarration = $"Coupon recieveable for {bookingInfo.SecurityName} security",

            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Discount_PremiumAccount,
                creditAmount = AsPositive(calc.DiscountPremiumAmount),
                creditNarration = $"credit of Premium Discount of {bookingInfo.SecurityName} security"
            });

            if (bookingInfo.BookingType == BookingType.CouterParty)
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.CBN_NostroAccount,
                    creditAmount = AsPositive( calc.BondConsideration),
                    creditNarration = $"credit of Booking Consideration of {bookingInfo.SecurityName} security"
                });
            }

            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = accountingInfo.portfolio.AccountNumber,
                    creditAmount = AsPositive(calc.BondConsideration),
                    creditNarration = $"credit of Booking Consideration of {bookingInfo.SecurityName} security"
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

        //when the face value will still be in negative after deducting
        public async Task Fvoci_ShortplusBuy(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token)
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

                ValueDate = transaction.ValueDate,
                MaturityDate = productInfo.MaturityDate,

            }).Data;

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Short buy for security {bookingInfo.SecurityName}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                requestId = transaction.JournalPostingReference
            };

            //Ugo to provide the correct entries
            
            //DR FaceValue Acct
            //DR Coupon Receivable
            //CR MTM Adjustment

            // if DiscountPremiumAmount < 0
            //DR: discount Premium
            //if DiscountPremiumAmount > 0 
            //CR : discount Premium

            //total amount = (-transaction.FaceValue) + calc.DiscountPremiumAmount +  (-calc.CouponReceivable) + calc.MtmAdjtAmtLongSaleShortBuy + calc.BondConsideration;
            // if total amount < 0
            //DR PoL with total amount
            //if total amount > 0
            //CR PoL with total amount (total credit + total debit)

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.FaceValueAccount,
                debitAmount = transaction.FaceValue,
                debitNarration = $"Face value for short buy {bookingInfo.SecurityName} security"
            });

            if (calc.DiscountPremiumAmount < 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.Discount_PremiumAccount,
                    debitAmount = AsPositive(calc.DiscountPremiumAmount),
                    debitNarration = $"Discount/premium for shot buy {bookingInfo.SecurityName} security",

                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.Discount_PremiumAccount,
                    creditAmount = AsPositive(calc.DiscountPremiumAmount),
                    creditNarration = $"Discount/premium for shot buy {bookingInfo.SecurityName} security",

                });
            }

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CouponRecievableAccount,
                debitAmount = calc.CouponReceivable,
                debitNarration = $"CouponReceivable for shot buy {bookingInfo.SecurityName} security",

            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Mtm_Adjustment_Account,
                creditAmount = calc.MtmAdjtAmtLongSaleShortBuy,
                creditNarration = $"MTM Adjustment for short buy {bookingInfo.SecurityName} security"
            });

            if (bookingInfo.BookingType == BookingType.CouterParty)
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.CBN_NostroAccount,
                    creditAmount = calc.BondConsideration,
                    creditNarration = $"Consideration for short buy {bookingInfo.SecurityName} security"
                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = accountingInfo.portfolio.AccountNumber,
                    creditAmount = calc.BondConsideration,
                    creditNarration = $"Consideration for short buy {bookingInfo.SecurityName} security"
                });
            }



            //var total = journal.creditEntries.Sum(c => c.creditAmount) + journal.debitEntries.Sum(c => c.debitAmount);
            var total = (-transaction.FaceValue) + calc.DiscountPremiumAmount +  (-calc.CouponReceivable) + calc.MtmAdjtAmtLongSaleShortBuy + calc.BondConsideration;

            if (total < 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.PorLAccount,
                    debitAmount = AsPositive(total),
                    debitNarration = $"P or L for shot buy {bookingInfo.SecurityName} security"
                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.PorLAccount,
                    creditAmount = AsPositive(total),
                    creditNarration = $"P or L for shot buy {bookingInfo.SecurityName} security"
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
        public async Task Fvoci_OverBuyingTopUp(Guid bookingId, Guid requestId, AppUser user,SecurityTransaction transaction, string token)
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
                ValueDate = transaction.ValueDate,
                MaturityDate = productInfo.MaturityDate,

            }).Data;

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Over buying into long postion for security {bookingInfo.SecurityName}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                requestId = transaction.JournalPostingReference
            };

            //DR Facevalue Account(1, 000, 000.00)
            //DR Coupon Receivable(9, 861.88)
            //CR Discount/ Premium     10,000.00
            //CR CBN Nostro(consideration)    999,861.88


            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.FaceValueAccount,
                debitAmount = transaction.FaceValue,
                debitNarration = $"Facevalue for buy {bookingInfo.SecurityName} security"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CouponRecievableAccount,
                debitAmount = AsPositive(calc.CouponReceivable),
                debitNarration = $"Coupon receiveable for long position  buy {bookingInfo.SecurityName} security",

            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Discount_PremiumAccount,
                creditAmount = AsPositive(calc.DiscountPremiumAmount),
                creditNarration = $"Discount/Premium for long position  buy {bookingInfo.SecurityName} security",
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = AsPositive(calc.BondConsideration),
                creditNarration = $"Consideration for long position  buy {bookingInfo.SecurityName} security",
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

/*fvoci long buy

  journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.FaceValueAccount,
                debitAmount = transaction.FaceValue,
                debitNarration = $"Debit of facevalue for {bookingInfo.SecurityName} security"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CouponRecievableAccount,
                debitAmount = calc.CouponReceivable,
                debitNarration = $"Coupon receivable for {bookingInfo.SecurityName} security"
            });

            if (calc.DiscountPremiumAmount < 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.Discount_PremiumAccount,
                    debitAmount = AsPositive(calc.DiscountPremiumAmount),
                    debitNarration = $"Premium/Discount"
                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.Discount_PremiumAccount,
                    creditAmount = AsPositive(calc.DiscountPremiumAmount),
                    creditNarration = $"Premium/Discount"
                });
            }

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = transaction.Consideration,
                creditNarration = $"Consideration"
            });*/
/*
 * transaction.Discount_Premium = calc.DiscountPremiumAmount;
            transaction.Mtm_Adjustment_Amount -= bookingInfo.Mtm_Adjustment_Amount;

   journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.NewInvestmentAccount,
                debitAmount = transaction.FaceValue,
                debitNarration = $"Facevalue for buy {bookingInfo.SecurityName} security"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CouponRecievableAccount,
                debitAmount = AsPositive(calc.CouponReceivable),
                debitNarration = $"Coupon receiveable for long position  buy {bookingInfo.SecurityName} security",

            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.Discount_PremiumAccount,
                debitAmount = AsPositive(bookingInfo.Discount_Premium),
                debitNarration = $"Discount/Premium for long position  buy {bookingInfo.SecurityName} security",
             });

            if (calc.DiscountPremiumAmount < 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.Discount_PremiumAccount,
                    debitAmount = AsPositive(calc.DiscountPremiumAmount),
                    debitNarration = $"Discount/Premium for long position  buy {bookingInfo.SecurityName} security",
                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.Discount_PremiumAccount,
                    creditAmount = AsPositive(calc.DiscountPremiumAmount),
                    creditNarration = $"Discount/Premium for long position  buy {bookingInfo.SecurityName} security",

                });
            }


            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.Mtm_Adjustment_Account,
                debitAmount = AsPositive(calc.MtmAdjtAmtLongBuy),
                debitNarration = $"MTM Adjustment for long position  buy {bookingInfo.SecurityName} security",

            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = AsPositive(calc.BondConsideration),
                creditNarration = $"Consideration for long position  buy {bookingInfo.SecurityName} security",
            });



            var total = (-transaction.FaceValue) + (-calc.CouponReceivable) + 
                (-bookingInfo.Discount_Premium) + calc.DiscountPremiumAmount + 
                (-bookingInfo.Mtm_Adjustment_Amount) + calc.BondConsideration;
            //TODO: P or L
            if (total < 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.PorLAccount,
                    debitAmount = AsPositive(total),
                    debitNarration = $"P or L for additional buy"
                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.PorLAccount,
                    creditAmount = AsPositive(total),
                    creditNarration = $"P or L for additional buy"
                });
            }
 */

/*FVOCI Additional Purchase

journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.FaceValueAccount,
                debitAmount = transaction.FaceValue,
                debitNarration = $"Debit of facevalue for {bookingInfo.SecurityName} security"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CouponRecievableAccount,
                debitAmount = AsPositive(calc.CouponReceivable),
                debitNarration = $"Coupon recieveable",

            });

            if (calc.DiscountPremiumAmount < 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.Discount_PremiumAccount,
                    debitAmount = AsPositive(calc.DiscountPremiumAmount),
                    debitNarration = $"Premium/Discount"
                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.Discount_PremiumAccount,
                    creditAmount = AsPositive(calc.DiscountPremiumAmount),
                    creditNarration = $"Premium/Discount"
                });
            }

            if (bookingInfo.BookingType == BookingType.CouterParty)
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.CBN_NostroAccount,
                    creditAmount = AsPositive( calc.BondConsideration),
                    creditNarration = $"Booking Consideration"
                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = accountingInfo.portfolio.AccountNumber,
                    creditAmount = AsPositive(calc.BondConsideration),
                    creditNarration = $"Booking Consideration"
                });
            }*/