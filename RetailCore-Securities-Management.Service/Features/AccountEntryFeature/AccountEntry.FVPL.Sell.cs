using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using static Azure.Core.HttpHeader;

namespace RetailCore_Securities_Management.Service.Features.AccountEntryFeature
{
    public partial class AccountEntry
    {
        #region LongplusSell - FVPL

        /// <summary>
        /// Long Plus Sell (Partial Sale) Accounting for FVPL
        /// Per Dome Doc "Long + Sale (Partial Sale)" Section:
        ///
        /// Entries:
        /// - Dr Cash/Settlement (proceeds)
        /// - Cr Investment Securities – Face Value (sold portion)
        /// - Cr Premium on Securities (pro-rata)
        /// - Dr Discount on Securities (pro-rata - reduces discount balance)
        /// - Cr/Dr Realized Gain/Loss (P&L)
        /// - Cr Accrued Interest Receivable / Interest Income
        ///
        /// Key Rules:
        /// - Uses Moving Weighted Average for cost calculation
        /// - Pro-rata allocation of Premium and Discount on sale
        /// - CostOfSale_BV = FV_sell + Premium_sold - Discount_sold
        /// </summary>
        public async Task LongplusSell(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token, SecurityBooking existingPosition = null)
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

            // Calculate using Moving Weighted Average
            var calc = _calculator.AllBondCalc(new()
            {
                CleanPrice = transaction.Price,
                FaceValue = transaction.FaceValue,
                CouponRate = productInfo.CouponRate.Value,
                Interval = productInfo.CouponFrequency.Value,
                CurrentFaceValuePostition = -currentFaceValue,
                CurrentMtmAdjustmentAmount = 0,
                CurrrentDiscountPremiumAmount = currentDiscountPremium,
                ValueDate = bookingInfo.ValueDate,
                MaturityDate = productInfo.MaturityDate,
                DayCountBasis = productInfo.CountBasis,
            }).Data;

            //transaction.Discount_Premium = calc.DiscountPremiumAmountShortBuyLongSale;
            transaction.Discount_Premium = calc.DiscountPremiumAmount;

            JournalPostModel journal = new()
            {
                currencyCode = productInfo.Currency,
                reconciliationRemarks = $"Long sale for {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}",
                transactionSubSource = TransactionSubSource.SALEOFSECURITIES,
                requestId = transaction.JournalPostingReference
            };

            // ═══════════════════════════════════════════════════════════════════════
            // Per Dome Doc: "CAMS posting intent" for Partial Sale
            // ═══════════════════════════════════════════════════════════════════════

            // Calculate Pro-Rata Premium/Discount allocation
            // Per Dome Doc: "Sale ratio: r = FV_sell / TotalFV"
            var saleRatio = transaction.FaceValue / currentFaceValue;
            var premiumSold = currentPremium * saleRatio;
            var discountSold = currentDiscount * saleRatio;

            // DR: Cash / Settlement (Sale Proceeds - Principal)
            // Per Dome Doc: "Dr Cash/Settlement = ₦412,000,000"
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CBN_NostroAccount,
                debitAmount = AsPositive(transaction.Consideration),
                debitNarration = $"Sale Proceeds, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
            });

            // CR: Investment Securities – Face Value (sold portion)
            // Per Dome Doc: "Cr Investment Securities – Face Value = ₦400,000,000"
            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.NewInvestmentAccount,
                creditAmount = AsPositive(transaction.FaceValue),
                creditNarration = $"Face Value Sold, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
            });

            // CR: Premium on Securities (pro-rata)
            // Per Dome Doc: "Cr Premium on Securities = ₦13,333,333"
            if (premiumSold > 0)
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.Discount_PremiumAccount,
                    creditAmount = AsPositive(premiumSold),
                    creditNarration = $"Premium Allocated to Sale, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                });
            }

            // DR: Discount on Securities (pro-rata - reduces discount balance)
            // Per Dome Doc: "Dr Discount on Securities = ₦2,666,667 (reduces the discount balance)"
            if (discountSold > 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.Discount_PremiumAccount,
                    debitAmount = AsPositive(discountSold),
                    debitNarration = $"Discount Allocated to Sale, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                });
            }

            // Calculate Realized Gain/Loss using Moving Weighted Average
            // Per Dome Doc: "Cost of sale using WA (book value method)"
            // "CostOfSale_BV = FV_sell × WA = FV_sell + Premium_sold - Discount_sold"
            //var costOfSale = transaction.FaceValue + premiumSold - discountSold;
            //var realizedGainLoss = transaction.Consideration - costOfSale;

            var cleanConsideration = transaction.Consideration - calc.CouponReceivable;

            var costOfSale = transaction.FaceValue + premiumSold - discountSold;

            var realizedGainLoss = cleanConsideration - costOfSale;

            // SEC-277: persist realized P&L on the sell transaction so the dashboard's realized figure
            // reflects long sales (read via RealizedPlByBookingAsync). A long sale never creates a closed
            // Sell booking, so without this the realized read stays 0.
            transaction.RealizedPL = realizedGainLoss;

            // CR/DR: Realized Gain/Loss (P&L)
            // Per Dome Doc: "Cr/Dr Realized Gain/Loss (P&L) = ₦1,333,333 gain"
            if (realizedGainLoss > 0)
            {
                // Gain
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.PorLAccount,
                    creditAmount = AsPositive(realizedGainLoss),
                    creditNarration = $"Realized Gain on Sale, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                });
            }
            else if (realizedGainLoss < 0)
            {
                // Loss
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.PorLAccount,
                    debitAmount = AsPositive(realizedGainLoss),
                    debitNarration = $"Realized Loss on Sale, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                });
            }

            // ═══════════════════════════════════════════════════════════════════════
            // Accrued Interest Leg (Received from buyer)
            // Per Dome Doc: "Dr Cash/Settlement = ₦7,890,411"
            //               "Cr Interest Income (Accrued Interest on Sale) = ₦7,890,411"
            // ═══════════════════════════════════════════════════════════════════════
            if (calc.CouponReceivable != 0)
            {
                // DR: Cash/Settlement (Accrued Interest portion) ← ADD THIS!
                //journal.AddDebitEntry(new()
                //{
                //    debitAccountNumber = glMapping.CBN_NostroAccount,
                //    debitAmount = AsPositive(calc.CouponReceivable),
                //    debitNarration = $"Accrued Interest Received, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                //});

                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.CouponRecievableAccount,
                    creditAmount = AsPositive(calc.CouponReceivable),
                    creditNarration = $"Accrued Interest on Sale, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                });
            }

            // MTM Adjustment (if applicable for FVPL)
            if (calc.MtmAdjtAmtLongSaleShortBuy != 0)
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.Mtm_Adjustment_Account,
                    creditAmount = AsPositive(calc.MtmAdjtAmtLongSaleShortBuy),
                    creditNarration = $"MTM Adjustment, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                });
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

        #region ShortSale - FVPL

        /// <summary>
        /// Short Sale Accounting for FVPL
        /// Per Dome Doc "Long + Sale (into short Position)" Section F:
        ///
        /// Entries for Short Portion:
        /// - Dr Cash (DIRTY proceeds = clean + accrued interest)
        /// - Cr Short Securities – Face Value (dedicated Short Sale Face Value GL)
        /// - Cr Short Sale Gain (temporary holding) [if proceeds > face value]
        /// - Cr Accrued Interest Payable (the AI cash received is owed onward; NOT an Interest Expense)
        ///
        /// Important:
        /// - No premium or discount is created for short positions
        /// - No weighted average applies to shorts
        /// - Accrued interest is PAYABLE, not receivable
        /// </summary>
        public async Task ShortSale(Guid bookingId, Guid requestId, SecurityTransaction transaction, AppUser user, string token, CalcInvestmentBondResponse calc)
        {
            var accountingInfo = await Initialize(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;

            JournalPostModel journal = new()
            {
                currencyCode = productInfo.Currency,
                reconciliationRemarks = $"Short sale for security {bookingInfo.SecurityCode}{Suf(bookingInfo, "S")}",
                transactionSubSource = TransactionSubSource.SALEOFSECURITIES,
                requestId = transaction.JournalPostingReference
            };

            // ═══════════════════════════════════════════════════════════════════════
            // Per Dome Doc: "Accounting Entries for Short Portion"
            // ═══════════════════════════════════════════════════════════════════════

            // DR: Cash / Settlement (Sale Proceeds — DIRTY)
            // The short seller receives the dirty consideration (clean proceeds + accrued interest) in
            // cash, so the full amount is credited to the Nostro. The accrued-interest portion is offset by
            // the Accrued Interest Payable below — we no longer debit Interest Expense at trade time.
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CBN_NostroAccount,
                debitAmount = AsPositive(calc.BondConsideration),
                debitNarration = $"Short Sale Proceeds (incl. accrued interest), {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
            });

            // CR: Short Securities – Face Value
            // Per Dome Doc: "Credit Short Securities – Face Value ₦400,000,000"
            journal.AddCreditEntry(new()
            {
                creditAccountNumber = ShortFaceValueGl(glMapping), // SEC-284: short face value → dedicated Short Sale Face Value GL (was NewInvestmentAccount, the long GL)
                creditAmount = AsPositive(transaction.FaceValue),
                creditNarration = $"Short Securities Face Value, {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
            });

            // CR/DR: Short Sale Holding (Gain/Loss)
            // Per Dome Doc: "Credit Short Sale Gain (temporary holding) ₦12,000,000"
            // This represents the difference between sale proceeds and face value
            var shortSaleGainLoss = calc.BondConsideration - calc.CouponReceivable - transaction.FaceValue;

            if (shortSaleGainLoss > 0)
            {
                // Gain: Sold above face value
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
                // Loss: Sold below face value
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
            // "The seller owes accrued interest to the buyer"
            // ═══════════════════════════════════════════════════════════════════════
            if (calc.CouponReceivable != 0)
            {
                // The accrued interest received (already in the Nostro debit above, as part of the dirty
                // proceeds) is what the short seller owes onward — a PAYABLE, not an interest expense. The
                // Interest Expense debit is intentionally removed; the AI cash is offset by the payable.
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

            // ═══════════════════════════════════════════════════════════════════════
            // Customer-specific entries (if applicable)
            // ═══════════════════════════════════════════════════════════════════════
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


        //when the sale quantity is less than the facevalue
        //public async Task LongplusSell(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token)
        //{
        //    var accountingInfo = await Initialize(bookingId);
        //    var glMapping = accountingInfo.glMapping;
        //    var bookingInfo = accountingInfo.booking;
        //    var productInfo = accountingInfo.product;

        //    var calc = _calculator.AllBondCalc(new()
        //    {
        //        CleanPrice = transaction.Price,
        //        FaceValue = transaction.FaceValue,
        //        CouponRate = productInfo.CouponRate.Value,
        //        Interval = productInfo.CouponFrequency.Value,
        //        CurrentFaceValuePostition = - (bookingInfo.Position),
        //        CurrentMtmAdjustmentAmount = 0,
        //        CurrrentDiscountPremiumAmount = bookingInfo.Discount_Premium,
        //        ValueDate = bookingInfo.ValueDate,
        //        MaturityDate = productInfo.MaturityDate,

        //    }).Data;

        //    transaction.Discount_Premium = calc.DiscountPremiumAmountShortBuyLongSale;

        //    JournalPostModel journal = new()
        //    {
        //        currencyCode = accountingInfo.product.Currency,
        //        reconciliationRemarks = $"Long sale for ${bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}",
        //        transactionSubSource = TransactionSubSource.SALEOFSECURITIES,
        //        requestId = transaction.JournalPostingReference
        //    };

        //    journal.AddDebitEntry(new()
        //    {
        //        debitAccountNumber = glMapping.CBN_NostroAccount,
        //        debitAmount = AsPositive(transaction.Consideration),
        //        debitNarration = $"Consideration, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
        //    });

        //    if (calc.DiscountPremiumAmountShortBuyLongSale < 0)
        //    {
        //        journal.AddDebitEntry(new()
        //        {
        //            debitAccountNumber = glMapping.Discount_PremiumAccount,
        //            debitAmount = AsPositive(calc.DiscountPremiumAmountShortBuyLongSale),
        //            debitNarration = $"discount/premium Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()} "
        //        });
        //    }

        //    else if (AsPositive(calc.DiscountPremiumAmountShortBuyLongSale) > 0)
        //    {
        //            journal.AddCreditEntry(new()
        //            {
        //                creditAccountNumber = glMapping.Discount_PremiumAccount,
        //                creditAmount = AsPositive(calc.DiscountPremiumAmountShortBuyLongSale),
        //                creditNarration = $"discount/premium Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()} "
        //            });
        //    }

        //    if (AsPositive(calc.MtmAdjtAmtLongSaleShortBuy) != 0)
        //    {
        //        journal.AddCreditEntry(new()
        //        {
        //            creditAccountNumber = glMapping.Mtm_Adjustment_Account,
        //            creditAmount = AsPositive(calc.MtmAdjtAmtLongSaleShortBuy),
        //            creditNarration = $"MTM  {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
        //        });
        //    }

        //    journal.AddCreditEntry(new()
        //    {
        //        creditAccountNumber = glMapping.NewInvestmentAccount,
        //        creditAmount = AsPositive(transaction.FaceValue),
        //        creditNarration = $"Face value of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
        //    });

        //    if (calc.CouponReceivable != 0)
        //    {
        //        journal.AddCreditEntry(new()
        //        {
        //            creditAccountNumber = glMapping.CouponRecievableAccount,
        //            creditAmount = AsPositive( calc.CouponReceivable),
        //            creditNarration = $"Coupon {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
        //        });
        //    }

        //    var total = -(transaction.Consideration) + calc.DiscountPremiumAmountShortBuyLongSale + calc.MtmAdjtAmtLongSaleShortBuy + transaction.FaceValue + calc.CouponReceivable;
        //    total = total * -1;

        //    //journal.creditEntries.Sum(c => c.creditAmount) + journal.debitEntries.Sum(c => c.debitAmount);
        //    //TODO: SET p OR L Amount

        //    if (total < 0)
        //    {
        //        journal.AddDebitEntry(new()
        //        {
        //            debitAccountNumber = glMapping.PorLAccount,
        //            debitAmount = AsPositive(total),
        //            debitNarration = $"P or Loss of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
        //        });
        //    }
        //    else
        //    {
        //        journal.AddCreditEntry(new()
        //        {
        //            creditAccountNumber = glMapping.PorLAccount,
        //            creditAmount = AsPositive(total),
        //            creditNarration = $"P or Loss of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
        //        });
        //    }
        //    journal.ValidateJournal(user);

        //    journal.valueDate = transaction.ValueDate;
        //    journal.isFuture = transaction.IsFutureTransaction;

        //    var journalResponse = await _journalPostService.PostJournal(journal, user, token);

        //    transaction.JournalPayload = System.Text.Json.JsonSerializer.Serialize(journal);
        //    transaction.JournalResponse = System.Text.Json.JsonSerializer.Serialize(journalResponse);
        //    transaction.TransactionId = journalResponse?.value?.transactionId;
        //    transaction.CustomerAccountNumber = accountingInfo.portfolio?.AccountNumber;
        //    transaction.BankInternalAccount = glMapping.CBN_NostroAccount;
        //}

        //line 20
        //public async Task ShortSale(Guid bookingId, Guid requestId,SecurityTransaction transaction, AppUser user, string token, CalcInvestmentBondResponse calc)
        //{
        //    var accountingInfo = await Initialize(bookingId);
        //    var glMapping = accountingInfo.glMapping;
        //    var bookingInfo = accountingInfo.booking;
        //    var productInfo = accountingInfo.product;

        //    //var calc = _calculator.AllBondCalc(new()
        //    //{
        //    //    CleanPrice = transaction.Price,
        //    //    FaceValue = transaction.FaceValue,
        //    //    CouponRate = productInfo.CouponRate.Value,
        //    //    Interval = productInfo.CouponFrequency.Value,
        //    //    ValueDate = bookingInfo.ValueDate,
        //    //    MaturityDate = productInfo.MaturityDate,
        //    //}).Data;

        //    JournalPostModel journal = new()
        //    {
        //        currencyCode = accountingInfo.product.Currency,
        //        reconciliationRemarks = $"Short sale for security {bookingInfo.SecurityCode} {bookingInfo.Portfolio_Type_Category.ToString()}",
        //        transactionSubSource = TransactionSubSource.SALEOFSECURITIES,
        //        requestId = transaction.JournalPostingReference
        //    };

        //    //dr: cust acct : consideration amount
        //    //cr: cbn nostro : consideration amount

        //    //dr; cbn nostro : consideration
        //    //dr: premium discount
        //    //cr: New Investment account
        //    //cr: coupon receivable


        //    /*
        //        Dome Doc 

        //        Dr Cash  = Sale proceeds
        //        Cr Short Securities – Face Value
        //        Cr Short Sale Holding / Suspense (if needed)

        //        Dr Interest Expense
        //        Cr Accrued Interest Payable
        //     */

        //    //journal.AddDebitEntry(new()
        //    //{
        //    //    debitAccountNumber = glMapping.CBN_NostroAccount,
        //    //    debitAmount = AsPositive(calc.BondConsideration),
        //    //    debitNarration = $"Consideration, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
        //    //});

        //    ////journal.AddDebitEntry(new()
        //    ////{
        //    ////    debitAccountNumber = glMapping.Discount_PremiumAccount,
        //    ////    debitAmount = AsPositive(calc.DiscountPremiumAmount),
        //    ////    debitNarration = $"discount premium, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
        //    ////});

        //    //if (calc.DiscountPremiumAmount > 0)
        //    //{
        //    //    journal.AddDebitEntry(new()
        //    //    {
        //    //        debitAccountNumber = glMapping.Discount_PremiumAccount,
        //    //        debitAmount = AsPositive(calc.DiscountPremiumAmount),
        //    //        debitNarration = $"discount premium, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
        //    //    });
        //    //}
        //    //else if (calc.DiscountPremiumAmount < 0)
        //    //{
        //    //    journal.AddCreditEntry(new()
        //    //    {
        //    //        creditAccountNumber = glMapping.Discount_PremiumAccount,
        //    //        creditAmount = calc.DiscountPremiumAmount,
        //    //        creditNarration = $"discount premium, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
        //    //    });
        //    //}

        //    //journal.AddCreditEntry(new()
        //    //{
        //    //    creditAccountNumber = glMapping.NewInvestmentAccount,
        //    //    creditAmount =AsPositive(transaction.FaceValue),
        //    //    creditNarration = $"Face value, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
        //    //});

        //    //if (calc.CouponReceivable != 0)
        //    //{
        //    //    journal.AddCreditEntry(new()
        //    //    {
        //    //        creditAccountNumber = glMapping.CouponRecievableAccount,
        //    //        creditAmount =AsPositive(calc.CouponReceivable),
        //    //        creditNarration = $"coupon receivable, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
        //    //    });
        //    //}

        //    //if (bookingInfo.BookingType == BookingType.Customer)
        //    //{
        //    //    journal.AddDebitEntry(new()
        //    //    {
        //    //        debitAccountNumber = accountingInfo.portfolio.AccountNumber,
        //    //        debitAmount = AsPositive(calc.BondConsideration),
        //    //        debitNarration = $"Customer Consideration debit of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}"
        //    //    });

        //    //    journal.AddCreditEntry(new()
        //    //    {
        //    //        creditAccountNumber = glMapping.CBN_NostroAccount,
        //    //        creditAmount = AsPositive(calc.BondConsideration),
        //    //        creditNarration = $"Customer consideration credit of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
        //    //    });
        //    //}

        //    // DR: Cash (Sale Proceeds) - Matches requirement
        //    journal.AddDebitEntry(new()
        //    {
        //        debitAccountNumber = glMapping.CBN_NostroAccount,
        //        debitAmount = AsPositive(calc.BondConsideration),
        //        debitNarration = $"Consideration, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category}"
        //    });

        //    // Handle Discount/Premium conditionally
        //    if (calc.DiscountPremiumAmount > 0)
        //    {
        //        journal.AddDebitEntry(new()
        //        {
        //            debitAccountNumber = glMapping.Discount_PremiumAccount,
        //            debitAmount = AsPositive(calc.DiscountPremiumAmount),
        //            debitNarration = $"Discount/Premium, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category}"
        //        });
        //    }
        //    else if (calc.DiscountPremiumAmount < 0)
        //    {
        //        journal.AddCreditEntry(new()
        //        {
        //            creditAccountNumber = glMapping.Discount_PremiumAccount,
        //            creditAmount = AsPositive(calc.DiscountPremiumAmount),
        //            creditNarration = $"Discount/Premium, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category}"
        //        });
        //    }

        //    // CR: Short Securities (Face Value) - Matches requirement
        //    journal.AddCreditEntry(new()
        //    {
        //        creditAccountNumber = glMapping.NewInvestmentAccount,
        //        creditAmount = AsPositive(transaction.FaceValue),
        //        creditNarration = $"Face value, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category}"
        //    });

        //    // CR: Short Sale Holding/Suspense (if needed - per Dome Doc)
        //    if (!string.IsNullOrEmpty(glMapping.ShortSaleHoldingAccount))
        //    {
        //        var shortSaleDifference = calc.BondConsideration - transaction.FaceValue
        //                                  - calc.CouponReceivable - calc.DiscountPremiumAmount;

        //        if (shortSaleDifference > 0)
        //        {
        //            journal.AddCreditEntry(new()
        //            {
        //                creditAccountNumber = glMapping.ShortSaleHoldingAccount,
        //                creditAmount = AsPositive(shortSaleDifference),
        //                creditNarration = $"Short Sale Holding, {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category}"
        //            });
        //        }
        //        else if (shortSaleDifference < 0)
        //        {
        //            journal.AddDebitEntry(new()
        //            {
        //                debitAccountNumber = glMapping.ShortSaleHoldingAccount,
        //                debitAmount = AsPositive(shortSaleDifference),
        //                debitNarration = $"Short Sale Holding, {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category}"
        //            });
        //        }
        //    }

        //    // DR: Interest Expense (per Dome Doc requirement)
        //    if (calc.CouponReceivable != 0)
        //    {
        //        if (!string.IsNullOrEmpty(glMapping.InterestExpenseAccount))
        //        {
        //            journal.AddDebitEntry(new()
        //            {
        //                debitAccountNumber = glMapping.InterestExpenseAccount,
        //                debitAmount = AsPositive(calc.CouponReceivable),
        //                debitNarration = $"Interest Expense, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category}"
        //            });
        //        }

        //        // CR: Accrued Interest Payable (per Dome Doc requirement)
        //        var accruedInterestAccount = !string.IsNullOrEmpty(glMapping.AccruedInterestPayableAccount)
        //            ? glMapping.AccruedInterestPayableAccount
        //            : glMapping.CouponRecievableAccount; // Fallback for backward compatibility

        //        journal.AddCreditEntry(new()
        //        {
        //            creditAccountNumber = accruedInterestAccount,
        //            creditAmount = AsPositive(calc.CouponReceivable),
        //            creditNarration = $"Accrued Interest Payable, Sale of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category}"
        //        });
        //    }

        //    // Customer-specific entries (existing logic preserved)
        //    if (bookingInfo.BookingType == BookingType.Customer)
        //    {
        //        journal.AddDebitEntry(new()
        //        {
        //            debitAccountNumber = accountingInfo.portfolio.AccountNumber,
        //            debitAmount = AsPositive(calc.BondConsideration),
        //            debitNarration = $"Customer Consideration debit of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category}"
        //        });

        //        journal.AddCreditEntry(new()
        //        {
        //            creditAccountNumber = glMapping.CBN_NostroAccount,
        //            creditAmount = AsPositive(calc.BondConsideration),
        //            creditNarration = $"Customer consideration credit of {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category}/{bookingInfo.Portfolio_Type_Sub_Category}"
        //        });
        //    }

        //    journal.ValidateJournal(user);

        //    journal.valueDate = transaction.ValueDate;
        //    journal.isFuture = transaction.IsFutureTransaction;

        //    var journalResponse = await _journalPostService.PostJournal(journal, user, token);

        //    transaction.JournalPayload = System.Text.Json.JsonSerializer.Serialize(journal);
        //    transaction.JournalResponse = System.Text.Json.JsonSerializer.Serialize(journalResponse);
        //    transaction.TransactionId = journalResponse?.value?.transactionId;
        //    transaction.CustomerAccountNumber = accountingInfo.portfolio?.AccountNumber;
        //    transaction.BankInternalAccount = glMapping.CBN_NostroAccount;
        //}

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
                DayCountBasis = productInfo.CountBasis,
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
                reconciliationRemarks = $"Short sale for security {bookingInfo.SecurityCode}{Suf(bookingInfo, "S")}",
                transactionSubSource = TransactionSubSource.SALEOFSECURITIES,
                requestId = st.JournalPostingReference  
            };

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.NewInvestmentAccount,
                debitAmount = AsPositive(st.FaceValue),
                debitNarration = $"FaceValue, Sale of {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
            });

            if (calc.CouponReceivable != 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.CouponRecievableAccount,
                    debitAmount = AsPositive(calc.CouponReceivable),
                    debitNarration = $"coupon receivable, Sale of {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}",

                });
            }

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = AsPositive(calc.BondConsideration),
                creditNarration = $"Consideration, Sale of {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
            });

            if (calc.DiscountPremiumAmount > 0 && calc.DiscountPremiumAmount != 0) 
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.Discount_PremiumAccount,
                    debitAmount = AsPositive(calc.DiscountPremiumAmount),
                    debitNarration = $"Premium/Discount  Sale of {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
                });
            }
            else if (calc.DiscountPremiumAmount < 0 && calc.DiscountPremiumAmount != 0)
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.Discount_PremiumAccount,
                    creditAmount = AsPositive(calc.DiscountPremiumAmount),
                    creditNarration = $"Premium/Discount  Sale of {bookingInfo.SecurityName}{Suf(bookingInfo, "S")}"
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