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
        #region Fvoci_LongplusSell - FVOCI

        /// <summary>
        /// Long Plus Sell (Partial Sale) Accounting for FVOCI
        /// Per FVOCI Spec:
        ///
        /// Cost layer derecognition:
        /// - DR Cash = Clean Sale Value + Accrued Interest
        /// - CR FVOCI Investment Securities – Face Value = FV_sold
        /// - CR Premium on Securities = Premium_unwind (if premium exists)
        /// - DR Discount on Securities = Discount_unwind (if discount exists)
        /// - CR Accrued Interest Receivable = Accrued Interest
        ///
        /// Gain/Loss to P&L:
        /// - Realised Gain/Loss = Clean Sale Value − Book Value Sold
        ///
        /// OCI Recycling on Disposal (FVOCI signature rule):
        /// - Pro-rata OCI reserve MUST be reclassified to P&L
        /// - Full disposal: recycle 100%
        /// - Partial disposal: recycle pro-rata only
        /// </summary>
        public async Task Fvoci_LongplusSell(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token, SecurityBooking existingPosition = null)
        {
            var accountingInfo = await Initialize(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;

            // Use existing position data if provided, otherwise use booking info
            var currentFaceValue = existingPosition?.FaceValue ?? bookingInfo.FaceValue;
            var currentPremium = existingPosition?.Premium ?? bookingInfo.Premium;
            var currentDiscount = existingPosition?.Discount ?? bookingInfo.Discount;
            var currentDiscountPremium = existingPosition?.Discount_Premium ?? bookingInfo.Discount_Premium;
            var currentMtmAdjustment = existingPosition?.Mtm_Adjustment_Amount ?? bookingInfo.Mtm_Adjustment_Amount;

            var calc = _calculator.AllBondCalc(new()
            {
                CleanPrice = transaction.Price,
                FaceValue = -(transaction.FaceValue),
                CouponRate = productInfo.CouponRate.Value,
                Interval = productInfo.CouponFrequency.Value,
                CurrentFaceValuePostition = -currentFaceValue,
                CurrentMtmAdjustmentAmount = 0,
                CurrrentDiscountPremiumAmount = currentDiscountPremium,
                ValueDate = bookingInfo.ValueDate,
                MaturityDate = productInfo.MaturityDate,
                DayCountBasis = productInfo.CountBasis,
            }).Data;

            transaction.Discount_Premium = calc.DiscountPremiumAmountShortBuyLongSale;

            JournalPostModel journal = new()
            {
                currencyCode = productInfo.Currency,
                reconciliationRemarks = $"Long sale for {bookingInfo.SecurityName} FVOCI",
                transactionSubSource = TransactionSubSource.SALEOFSECURITIES,
                requestId = transaction.JournalPostingReference
            };

            // Calculate Pro-Rata allocation
            var saleRatio = transaction.FaceValue / currentFaceValue;
            var premiumSold = currentPremium * saleRatio;
            var discountSold = currentDiscount * saleRatio;
            var ociUnwind = currentMtmAdjustment * saleRatio;

            // DR: Cash / Settlement (Sale Proceeds)
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CBN_NostroAccount,
                debitAmount = AsPositive(transaction.Consideration),
                debitNarration = $"Consideration, Sale of {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
            });

            // Premium unwind: CR Premium on Securities (separate account per FVOCI spec)
            if (premiumSold > 0)
            {
                journal.AddCreditEntry(new()
                {
                    //creditAccountNumber = glMapping.PremiumAccount,
                    creditAccountNumber = glMapping.Discount_PremiumAccount,
                    creditAmount = AsPositive(premiumSold),
                    creditNarration = $"Premium Allocated to Sale, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                });
            }

            // Discount unwind: DR Discount on Securities (separate account per FVOCI spec)
            if (discountSold > 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.Discount_PremiumAccount,
                    debitAmount = AsPositive(discountSold),
                    debitNarration = $"Discount Allocated to Sale, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                });
            }

            // CR: FVOCI Fair Value Adjustment (reverse pro-rata valuation layer)
            // Per FVOCI spec: OCI_unwind = FVOCI Valuation Reserve × Ratio (pro-rata)
            //if (ociUnwind != 0)
            //{
            //    journal.AddCreditEntry(new()
            //    {
            //        creditAccountNumber = glMapping.Mtm_Adjustment_Account,
            //        creditAmount = AsPositive(ociUnwind),
            //        creditNarration = $"FVOCI Fair Value Adjustment reversal, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
            //    });
            //}

            // CR: FVOCI Investment Securities – Face Value
            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.FaceValueAccount,
                creditAmount = AsPositive(transaction.FaceValue),
                creditNarration = $"Face value of {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
            });

            // Accrued Interest Leg (Received from buyer)
            // Per FVOCI spec: AI on sale is interest receivable, not gain/loss
            if (calc.CouponReceivable != 0)
            {
                // DR: Cash / Settlement (Accrued Interest portion received from buyer)
                //journal.AddDebitEntry(new()
                //{
                //    debitAccountNumber = glMapping.CBN_NostroAccount,
                //    debitAmount = AsPositive(calc.CouponReceivable),
                //    debitNarration = $"Accrued Interest Received, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                //});

                // CR: Accrued Interest Receivable (reduce the receivable)
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.CouponRecievableAccount,
                    creditAmount = AsPositive(calc.CouponReceivable),
                    creditNarration = $"Accrued interest receivable, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                });
            }

            // Calculate Realized Gain/Loss
            // Book Value Sold = FV_sold + Premium_unwind − Discount_unwind
            //var costOfSale = transaction.FaceValue + premiumSold - discountSold;
            //var PorL = transaction.Consideration - costOfSale;

            var cleanConsideration = transaction.Consideration + calc.CouponReceivable;
            var costOfSale = transaction.FaceValue + premiumSold - discountSold;
            var PorL = cleanConsideration - costOfSale;

            // SEC-277: persist realized P&L on the sell transaction so the dashboard reads long-sale
            // realized (via RealizedPlByBookingAsync); a long sale creates no closed Sell booking.
            transaction.RealizedPL = PorL;

            // DR/CR: Realized Gain/Loss to P&L
            if (PorL < 0)
            {
                //Loss
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.PorLAccount,
                    debitAmount = AsPositive(PorL),
                    debitNarration = $"Realized Loss, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                });
            }
            else if (PorL > 0)
            {
                //Gain
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.PorLAccount,
                    creditAmount = AsPositive(PorL),
                    creditNarration = $"Realized Gain, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                });
            }

            // ═══════════════════════════════════════════════════════════════════════
            // OCI RECYCLING ON DISPOSAL (FVOCI signature rule)
            // On disposal, the related OCI balance MUST be reclassified to P&L.
            // Full disposal: recycle 100% of OCI reserve
            // Partial disposal: recycle pro-rata only
            // ═══════════════════════════════════════════════════════════════════════
            if (ociUnwind != 0 && !string.IsNullOrEmpty(glMapping.ReserveAccount))
            {
                if (ociUnwind > 0)
                {
                    // Recycling unrealised gain from OCI to P&L
                    journal.AddDebitEntry(new()
                    {
                        debitAccountNumber = glMapping.ReserveAccount,
                        debitAmount = AsPositive(ociUnwind),
                        debitNarration = $"OCI Recycling on Disposal, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                    });

                    journal.AddCreditEntry(new()
                    {
                        creditAccountNumber = glMapping.PorLAccount,
                        creditAmount = AsPositive(ociUnwind),
                        creditNarration = $"OCI Recycled to P&L, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                    });
                }
                else
                {
                    // Recycling unrealised loss from OCI to P&L
                    journal.AddCreditEntry(new()
                    {
                        creditAccountNumber = glMapping.ReserveAccount,
                        creditAmount = AsPositive(ociUnwind),
                        creditNarration = $"OCI Recycling on Disposal, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                    });

                    journal.AddDebitEntry(new()
                    {
                        debitAccountNumber = glMapping.PorLAccount,
                        debitAmount = AsPositive(ociUnwind),
                        debitNarration = $"OCI Recycled to P&L, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                    });
                }
            }

            // Customer-specific entries
            if (bookingInfo.BookingType == BookingType.Customer)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = accountingInfo.portfolio.AccountNumber,
                    debitAmount = AsPositive(transaction.Consideration),
                    debitNarration = $"Customer Sale Debit, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                });

                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.CBN_NostroAccount,
                    creditAmount = AsPositive(transaction.Consideration),
                    creditNarration = $"Customer Sale Credit, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                });
            }

            journal.ValidateJournal(user);
            journal.valueDate = transaction.ValueDate;
            journal.isFuture = transaction.IsFutureTransaction;

            var journalResponse = await _journalPostService.PostJournal(journal, user, token);

            transaction.Premium = premiumSold;
            transaction.Discount = discountSold;

            transaction.JournalPayload = System.Text.Json.JsonSerializer.Serialize(journal);
            transaction.JournalResponse = System.Text.Json.JsonSerializer.Serialize(journalResponse);
            transaction.TransactionId = journalResponse?.value?.transactionId;
            transaction.CustomerAccountNumber = accountingInfo.portfolio?.AccountNumber;
            transaction.BankInternalAccount = glMapping.CBN_NostroAccount;
        }

        #endregion


        #region Fvoci_ShortSale - FVOCI

        /// <summary>
        /// Short Sale Accounting for FVOCI
        /// Per Dome Doc "Long + Sale (into short Position)" Section:
        ///
        /// Entries for Short Portion:
        /// - Dr Cash (proceeds)
        /// - Cr Short Securities – Face Value
        /// - Cr Short Sale Holding (if proceeds > face value)
        /// - Dr Interest Expense
        /// - Cr Accrued Interest Payable
        ///
        /// Important:
        /// - No premium or discount is created for short positions
        /// - No weighted average applies to shorts
        /// - Accrued interest is PAYABLE, not receivable
        ///
        /// BUG FIX: Discount/Premium is now CONDITIONAL (was always debiting)
        /// </summary>
        public async Task Fvoci_ShortSale(Guid bookingId, Guid requestId, SecurityTransaction transaction, AppUser user, string token, CalcInvestmentBondResponse calc)
        {
            var accountingInfo = await Initialize(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;

            JournalPostModel journal = new()
            {
                currencyCode = productInfo.Currency,
                reconciliationRemarks = $"Short sale for security {bookingInfo.SecurityCode} FVOCI",
                transactionSubSource = TransactionSubSource.SALEOFSECURITIES,
                requestId = transaction.JournalPostingReference
            };

            // ═══════════════════════════════════════════════════════════════════════
            // Per Dome Doc: Short Sale Entries
            // Note: No Premium/Discount for short positions
            // ═══════════════════════════════════════════════════════════════════════

            // DR: Cash / Settlement (Sale Proceeds)
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CBN_NostroAccount,
                debitAmount = AsPositive(calc.BondConsideration),
                debitNarration = $"Short Sale Proceeds, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
            });

            // CR: Short Securities – Face Value
            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.FaceValueAccount,
                creditAmount = AsPositive(transaction.FaceValue),
                creditNarration = $"Short Securities Face Value, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
            });

            // CR/DR: Short Sale Holding (Gain/Loss)
            var shortSaleGainLoss = calc.BondConsideration - transaction.FaceValue;

            if (shortSaleGainLoss > 0)
            {
                var holdingAccount = !string.IsNullOrEmpty(glMapping.ShortSaleHoldingAccount)
                    ? glMapping.ShortSaleHoldingAccount
                    : glMapping.PorLAccount;

                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = holdingAccount,
                    creditAmount = AsPositive(shortSaleGainLoss),
                    creditNarration = $"Short Sale Holding Gain, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                });
            }
            else if (shortSaleGainLoss < 0)
            {
                var holdingAccount = !string.IsNullOrEmpty(glMapping.ShortSaleHoldingAccount)
                    ? glMapping.ShortSaleHoldingAccount
                    : glMapping.PorLAccount;

                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = holdingAccount,
                    debitAmount = AsPositive(shortSaleGainLoss),
                    debitNarration = $"Short Sale Holding Loss, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                });
            }

            // ═══════════════════════════════════════════════════════════════════════
            // Accrued Interest for Short Sale
            // Per Dome Doc: "For a short sale: Accrued interest is PAYABLE, not receivable"
            // ═══════════════════════════════════════════════════════════════════════
            if (calc.CouponReceivable != 0)
            {
                // DR: Interest Expense
                var interestExpenseAccount = !string.IsNullOrEmpty(glMapping.InterestExpenseAccount)
                    ? glMapping.InterestExpenseAccount
                    : glMapping.CouponRecievableAccount;

                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = interestExpenseAccount,
                    debitAmount = AsPositive(calc.CouponReceivable),
                    debitNarration = $"Interest Expense on Short Sale, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                });

                // CR: Accrued Interest Payable
                var accruedInterestPayableAccount = !string.IsNullOrEmpty(glMapping.AccruedInterestPayableAccount)
                    ? glMapping.AccruedInterestPayableAccount
                    : glMapping.CouponRecievableAccount;

                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = accruedInterestPayableAccount,
                    creditAmount = AsPositive(calc.CouponReceivable),
                    creditNarration = $"Accrued Interest Payable on Short Sale, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                });
            }

            // Customer-specific entries
            if (bookingInfo.BookingType == BookingType.Customer)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = accountingInfo.portfolio.AccountNumber,
                    debitAmount = AsPositive(calc.BondConsideration),
                    debitNarration = $"Customer Short Sale Debit, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                });

                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.CBN_NostroAccount,
                    creditAmount = AsPositive(calc.BondConsideration),
                    creditNarration = $"Customer Short Sale Credit, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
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

        #endregion

        /// <summary>
        /// Over-selling a long position for FVOCI
        /// Per FVOCI spec: When selling more than the current position, the long portion
        /// must be fully unwound (with OCI recycling) and the excess becomes a short position.
        ///
        /// This method handles the over-sell entries with separated premium/discount
        /// accounts and OCI recycling on the disposed long portion.
        /// </summary>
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
                DayCountBasis = productInfo.CountBasis,
            }).Data;

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Over-sell for security {bookingInfo.SecurityCode} FVOCI",
                transactionSubSource = TransactionSubSource.SALEOFSECURITIES,
                requestId = transaction.JournalPostingReference
            };

            // DR: FVOCI Investment Securities – Face Value (derecognise)
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.FaceValueAccount,
                debitAmount = AsPositive(transaction.FaceValue),
                debitNarration = $"Face Value, Sale of {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
            });

            // DR: Accrued Interest Receivable
            if (calc.CouponReceivable != 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.CouponRecievableAccount,
                    debitAmount = AsPositive(calc.CouponReceivable),
                    debitNarration = $"Accrued interest receivable, Sale of {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                });
            }

            // Premium/Discount: cleanly separated per FVOCI spec
            if (calc.Premium > 0)
            {
                // CR Premium on Securities (unwind premium)
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.Discount_PremiumAccount,
                    creditAmount = AsPositive(calc.Premium),
                    creditNarration = $"Premium unwind, Sale of {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}",
                });
            }
            else if (calc.Discount > 0)
            {
                // DR Discount on Securities (unwind discount)
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.Discount_PremiumAccount,
                    debitAmount = AsPositive(calc.Discount),
                    debitNarration = $"Discount unwind, Sale of {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}",
                });
            }

            // CR: Cash / Settlement
            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = AsPositive(calc.BondConsideration),
                creditNarration = $"Settlement, Sale of {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}",
            });

            // OCI RECYCLING ON DISPOSAL (FVOCI signature rule)
            // Recycle the entire OCI balance since this is over-selling (full disposal of long)
            var ociBalance = bookingInfo.Mtm_Adjustment_Amount;
            if (ociBalance != 0 && !string.IsNullOrEmpty(glMapping.ReserveAccount))
            {
                if (ociBalance > 0)
                {
                    // Recycling unrealised gain from OCI to P&L
                    journal.AddDebitEntry(new()
                    {
                        debitAccountNumber = glMapping.ReserveAccount,
                        debitAmount = AsPositive(ociBalance),
                        debitNarration = $"OCI Recycling on Disposal, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                    });

                    journal.AddCreditEntry(new()
                    {
                        creditAccountNumber = glMapping.PorLAccount,
                        creditAmount = AsPositive(ociBalance),
                        creditNarration = $"OCI Recycled to P&L, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                    });
                }
                else
                {
                    // Recycling unrealised loss from OCI to P&L
                    journal.AddCreditEntry(new()
                    {
                        creditAccountNumber = glMapping.ReserveAccount,
                        creditAmount = AsPositive(ociBalance),
                        creditNarration = $"OCI Recycling on Disposal, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                    });

                    journal.AddDebitEntry(new()
                    {
                        debitAccountNumber = glMapping.PorLAccount,
                        debitAmount = AsPositive(ociBalance),
                        debitNarration = $"OCI Recycled to P&L, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                    });
                }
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