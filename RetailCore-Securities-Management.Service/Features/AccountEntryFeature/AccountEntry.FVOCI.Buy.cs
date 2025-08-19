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

        public async Task Fvoci_LongBuy(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token)
        {
            var accountingInfo = await Initialize(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;

            var calc = _calculator.AllBondCalc(new()
            {
                CleanPrice = bookingInfo.Price,
                FaceValue = bookingInfo.FaceValue,
                CouponRate = productInfo.CouponRate.Value,
                Interval = productInfo.CouponFrequency.Value,

                ValueDate = bookingInfo.ValueDate,
                MaturityDate = productInfo.MaturityDate,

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
            });

            journal.ValidateJournal(user);

            var journalResponse = await _journalPostService.PostJournal(journal, user, token);

            if (transaction != null)
            {
                transaction.JournalPayload = System.Text.Json.JsonSerializer.Serialize(journal);
                transaction.JournalResponse = System.Text.Json.JsonSerializer.Serialize(journalResponse);
                transaction.TransactionId = journalResponse?.value?.transactionId;
                transaction.CustomerAccountNumber = accountingInfo.portfolio?.AccountNumber;
                transaction.BankInternalAccount = glMapping.CBN_NostroAccount;
            }

        }

        //line 2 additional purchase
        public async Task Fvoci_AdditionalPurchase(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token)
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
                reconciliationRemarks = $"Buy for {bookingInfo.SecurityCode}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                requestId = transaction.JournalPostingReference
            };


            //debit facevalue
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
            }

            journal.ValidateJournal(user);

            var journalResponse = await _journalPostService.PostJournal(journal, user, token);
            
            if (transaction != null)
            {
                transaction.JournalPayload = System.Text.Json.JsonSerializer.Serialize(journal);
                transaction.JournalResponse = System.Text.Json.JsonSerializer.Serialize(journalResponse);
                transaction.TransactionId = journalResponse?.value?.transactionId;
                transaction.CustomerAccountNumber = accountingInfo.portfolio?.AccountNumber;
                transaction.BankInternalAccount = glMapping.CBN_NostroAccount;
            }
        }


        //line 24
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

            await _journalPostService.PostJournal(journal, user, token);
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

            transaction.Discount_Premium = calc.DiscountPremiumAmount;
            transaction.Mtm_Adjustment_Amount -= bookingInfo.Mtm_Adjustment_Amount;

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Over buying into long postion for security {bookingInfo.SecurityName}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                requestId = transaction.JournalPostingReference
            };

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

            journal.ValidateJournal(user);

            await _journalPostService.PostJournal(journal, user, token);
        }
    }
}


/*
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