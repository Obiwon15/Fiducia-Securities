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
             FVOCI at PAR (Price = 100):
             DR      FVOCI Investment Securities (Face Value)   FV
             DR      Accrued Interest Receivable                AI
             CR      Cash / Settlement                          FV + AI

             FVOCI at Premium (Price > 100):
             DR      FVOCI Investment Securities – Face Value   FV
             DR      Premium on Securities                      Premium
             DR      Accrued Interest Receivable                AI
             CR      Cash / Settlement                          CleanValue + AI

             FVOCI at Discount (Price < 100):
             DR      FVOCI Investment Securities – Face Value   FV
             CR      Discount on Securities                     Discount
             DR      Accrued Interest Receivable                AI
             CR      Cash / Settlement                          CleanValue + AI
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

            // DR: FVOCI Investment Securities – Face Value
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.FaceValueAccount,
                debitAmount = transaction.FaceValue,
                debitNarration = $"Debit of facevalue for {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
            });

            // Premium/Discount: cleanly separated per FVOCI spec
            if (transaction.Price > 100)
            {
                // At Premium: DR Premium on Securities
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.Discount_PremiumAccount,
                    debitAmount = AsPositive(calc.Premium),
                    debitNarration = $"Premium on {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
                });
            }
            else if (transaction.Price < 100)
            {
                // At Discount: CR Discount on Securities
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.Discount_PremiumAccount,
                    creditAmount = AsPositive(calc.Discount),
                    creditNarration = $"Discount on {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
                });
            }

            // DR: Accrued Interest Receivable
            if (calc.CouponReceivable != 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.CouponRecievableAccount,
                    debitAmount = AsPositive(calc.CouponReceivable),
                    debitNarration = $"Accrued interest receivable for {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
                });
            }

            // CR: Cash / Settlement = CleanValue + AI (BondConsideration)
            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = calc.BondConsideration,
                creditNarration = $"Settlement for {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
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
            transaction.Premium = calc.Premium;
            transaction.Discount = calc.Discount;
            transaction.Discount_Premium = calc.DiscountPremiumAmount;
        }

        public async Task Fvoci_AdditionalBuy(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token, CalcInvestmentBondResponse calc)
        {
            /*
            FVOCI Additional Purchase - same entry structure as initial:
            DR      FVOCI Investment Securities – Face Value   FV
            DR      Premium on Securities (if Price > 100)     Premium
            CR      Discount on Securities (if Price < 100)    Discount
            DR      Accrued Interest Receivable                AI
            CR      Cash / Settlement                          BondConsideration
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

            // DR: FVOCI Investment Securities – Face Value
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.FaceValueAccount,
                debitAmount = transaction.FaceValue,
                debitNarration = $"Debit of facevalue for {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
            });

            // Premium/Discount: cleanly separated per FVOCI spec
            if (transaction.Price > 100)
            {
                // At Premium: DR Premium on Securities
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.Discount_PremiumAccount,
                    debitAmount = AsPositive(calc.Premium),
                    debitNarration = $"Premium on {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
                });
            }
            else if (transaction.Price < 100)
            {
                // At Discount: CR Discount on Securities
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.Discount_PremiumAccount,
                    creditAmount = AsPositive(calc.Discount),
                    creditNarration = $"Discount on {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
                });
            }

            // DR: Accrued Interest Receivable
            if (calc.CouponReceivable != 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.CouponRecievableAccount,
                    debitAmount = AsPositive(calc.CouponReceivable),
                    debitNarration = $"Accrued interest receivable for {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}",
                });
            }

            // CR: Cash / Settlement
            if (bookingInfo.BookingType == BookingType.CouterParty)
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.CBN_NostroAccount,
                    creditAmount = AsPositive(calc.BondConsideration),
                    creditNarration = $"Settlement for {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = accountingInfo.portfolio.AccountNumber,
                    creditAmount = AsPositive(calc.BondConsideration),
                    creditNarration = $"Settlement for {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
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
            transaction.Premium = calc.Premium;
            transaction.Discount = calc.Discount;
            transaction.Discount_Premium = calc.DiscountPremiumAmount;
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
                DayCountBasis = productInfo.CountBasis,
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
                debitNarration = $"Face value for short buy {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
            });

            // Premium/Discount: cleanly separated per FVOCI spec
            if (transaction.Price > 100)
            {
                // At Premium: DR Premium on Securities
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.Discount_PremiumAccount,
                    debitAmount = AsPositive(calc.Premium),
                    debitNarration = $"Premium for short buy {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}",
                });
            }
            else if (transaction.Price < 100)
            {
                // At Discount: CR Discount on Securities
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.Discount_PremiumAccount,
                    creditAmount = AsPositive(calc.Discount),
                    creditNarration = $"Discount for short buy {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}",
                });
            }

            // DR: Accrued Interest Receivable
            if (calc.CouponReceivable != 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.CouponRecievableAccount,
                    debitAmount = AsPositive(calc.CouponReceivable),
                    debitNarration = $"Accrued interest receivable for short buy {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}",
                });
            }

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Mtm_Adjustment_Account,
                creditAmount = calc.MtmAdjtAmtLongSaleShortBuy,
                creditNarration = $"MTM Adjustment for short buy {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
            });

            if (bookingInfo.BookingType == BookingType.CouterParty)
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.CBN_NostroAccount,
                    creditAmount = calc.BondConsideration,
                    creditNarration = $"Consideration for short buy {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = accountingInfo.portfolio.AccountNumber,
                    creditAmount = calc.BondConsideration,
                    creditNarration = $"Consideration for short buy {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
                });
            }

            //var total = journal.creditEntries.Sum(c => c.creditAmount) + journal.debitEntries.Sum(c => c.debitAmount);
            var total = (-transaction.FaceValue) + calc.DiscountPremiumAmount + (-calc.CouponReceivable) + calc.MtmAdjtAmtLongSaleShortBuy + calc.BondConsideration;

            if (total < 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.PorLAccount,
                    debitAmount = AsPositive(total),
                    debitNarration = $"P or L for shot buy {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.PorLAccount,
                    creditAmount = AsPositive(total),
                    creditNarration = $"P or L for shot buy {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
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
            transaction.Premium = calc.Premium;
            transaction.Discount = calc.Discount;
            transaction.Discount_Premium = calc.DiscountPremiumAmount;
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
                DayCountBasis = productInfo.CountBasis,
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
                debitNarration = $"Facevalue for buy {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}"
            });

            // Premium/Discount: cleanly separated per FVOCI spec
            if (transaction.Price > 100)
            {
                // At Premium: DR Premium on Securities
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.Discount_PremiumAccount,
                    debitAmount = AsPositive(calc.Premium),
                    debitNarration = $"Premium for long position buy {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}",
                });
            }
            else if (transaction.Price < 100)
            {
                // At Discount: CR Discount on Securities
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.Discount_PremiumAccount,
                    creditAmount = AsPositive(calc.Discount),
                    creditNarration = $"Discount for long position buy {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}",
                });
            }

            // DR: Accrued Interest Receivable
            if (calc.CouponReceivable != 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.CouponRecievableAccount,
                    debitAmount = AsPositive(calc.CouponReceivable),
                    debitNarration = $"Accrued interest receivable for long position buy {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}",
                });
            }

            // CR: Cash / Settlement
            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = AsPositive(calc.BondConsideration),
                creditNarration = $"Settlement for long position buy {bookingInfo.SecurityName}{Suf(bookingInfo, "B")}",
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