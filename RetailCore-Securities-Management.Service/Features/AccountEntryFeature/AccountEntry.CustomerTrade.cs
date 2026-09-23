using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using System.Text.Json;

namespace RetailCore_Securities_Management.Service.Features.AccountEntryFeature
{
    public partial class AccountEntry
    {
        public async Task CustomerTrade_Buy(
            CustomerTradeGLMapping gl,
            PortfolioCategory portfolioCategory,
            Portfolio_Type_Category portfolioType,
            string customerAccountNo,
            string currency,
            decimal cleanValue,
            decimal accruedInterest,
            decimal dirtyValue,
            decimal faceValue,
            (decimal Premium, decimal Discount) premiumDiscount,
            string securityName,
            string tradeRef,
            SecurityTransaction st,
            AppUser user,
            string token)
        {
            var suf = $" | CT - {st.TradeDate:ddMMyy} {st.ValueDate:ddMMyy} B {st.SecurityCode}";
 
            var journal = new JournalPostModel
            {
                currencyCode          = string.IsNullOrWhiteSpace(currency) ? "NGN" : currency.Trim(),
                transactionSubSource  = TransactionSubSource.PURCHASEOFSECURITIES,
                reconciliationRemarks = $"Customer BUY — {securityName} — {tradeRef}",
                requestId             = st.JournalPostingReference
            };

            // Customer-side entries
            //journal
            //    .AddDebitEntry(new Debitentry
            //    {
            //        debitAccountNumber = gl.CustomerSecuritiesAssetAccount,
            //        debitAmount        = cleanValue,
            //        debitNarration     = $"Securities asset for {securityName}{suf}"
            //    })
            //    .AddDebitEntry(new Debitentry
            //    {
            //        debitAccountNumber = gl.CustomerAccruedInterestAccount,
            //        debitAmount        = accruedInterest,
            //        debitNarration     = $"Accrued interest for {securityName}{suf}"
            //    })
            //    .AddCreditEntry(new Creditentry
            //    {
            //        creditAccountNumber = customerAccountNo,
            //        creditAmount        = dirtyValue,
            //        creditNarration     = $"Customer funding debit for {securityName}{suf}"
            //    });

            // Treasury disposal entries (bank disposes securities to the customer)
            AddCustomerTradeTreasuryDisposalEntries(
                journal, gl, portfolioCategory, portfolioType,
                faceValue, accruedInterest, dirtyValue, premiumDiscount, cleanValue, securityName, suf, customerAccountNo);

            journal.ValidateJournal(user);
            var response = await _journalPostService.PostJournal(journal, user, token);

            st.JournalPayload      = JsonSerializer.Serialize(journal);
            st.JournalResponse     = JsonSerializer.Serialize(response);
            st.TransactionId       = response?.value?.transactionId;
            st.BankInternalAccount = gl.CustomerSettlementControlAccount;
        }

        public async Task CustomerTrade_Sell(
            CustomerTradeGLMapping gl,
            PortfolioCategory portfolioCategory,
            Portfolio_Type_Category portfolioType,
            string customerAccountNo,
            string currency,
            decimal cleanValue,
            decimal accruedInterest,
            decimal dirtyValue,
            decimal proRata,
            decimal faceValue,
            (decimal Premium, decimal Discount) premiumDiscount,
            bool postRealisedGainLoss,
            string securityName,
            string tradeRef,
            SecurityTransaction st,
            AppUser user,
            string token)
        {
            var suf = $" | CT - {st.TradeDate:ddMMyy} {st.ValueDate:ddMMyy} S {st.SecurityCode}";

            var journal = new JournalPostModel
            {
                currencyCode          = string.IsNullOrWhiteSpace(currency) ? "NGN" : currency.Trim(),
                transactionSubSource  = TransactionSubSource.SALEOFSECURITIES,
                reconciliationRemarks = $"Customer SELL — {securityName} — {tradeRef}",
                requestId             = st.JournalPostingReference
            };

            //journal
            //    .AddDebitEntry(new Debitentry
            //    {
            //        debitAccountNumber = customerAccountNo,
            //        debitAmount = dirtyValue,
            //        debitNarration = $"Customer proceeds for {securityName}{suf}"
            //    })
            //    .AddCreditEntry(new Creditentry
            //    {
            //        creditAccountNumber = gl.CustomerSecuritiesAssetAccount,
            //        creditAmount = proRata,
            //        creditNarration = $"Securities asset reduction for {securityName}{suf}"
            //    })
            //    .AddCreditEntry(new Creditentry
            //    {
            //        creditAccountNumber = gl.CustomerAccruedInterestAccount,
            //        creditAmount = accruedInterest,
            //        creditNarration = $"Accrued interest clearance for {securityName}{suf}"
            //    });

            //if (postRealisedGainLoss)
            //{
            //    var realisedDiff = cleanValue - proRata;
            //    if (realisedDiff > 0)
            //        journal.AddCreditEntry(new Creditentry
            //        {
            //            creditAccountNumber = gl.SuspenseAccount,
            //            creditAmount        = realisedDiff,
            //            creditNarration     = $"Realised gain on {securityName}{suf}"
            //        });
            //    else if (realisedDiff < 0)
            //        journal.AddDebitEntry(new Debitentry
            //        {
            //            debitAccountNumber = gl.SuspenseAccount,
            //            debitAmount        = Math.Abs(realisedDiff),
            //            debitNarration     = $"Realised loss on {securityName}{suf}"
            //        });
            //}

            AddCustomerTradeTreasuryPurchaseEntries(
                journal, gl, portfolioCategory, portfolioType,
                faceValue, accruedInterest, dirtyValue, premiumDiscount, cleanValue, securityName, suf, customerAccountNo);

            journal.ValidateJournal(user);
            var response = await _journalPostService.PostJournal(journal, user, token);

            st.JournalPayload      = JsonSerializer.Serialize(journal);
            st.JournalResponse     = JsonSerializer.Serialize(response);
            st.TransactionId       = response?.value?.transactionId;
            st.BankInternalAccount = gl.CustomerSettlementControlAccount;
        }

        private static void AddCustomerTradeTreasuryDisposalEntries(
            JournalPostModel journal,
            CustomerTradeGLMapping gl,
            PortfolioCategory portfolioCategory,
            Portfolio_Type_Category portfolioType,
            decimal faceValue,
            decimal accruedInterest,
            decimal dirtyValue,
            (decimal Premium, decimal Discount) premiumDiscount,
            decimal cleanValue,
            string securityName,
            string suf, string customerAccountNo)
        {
            journal.AddDebitEntry(new Debitentry
            {
                //debitAccountNumber = gl.CustomerSettlementControlAccount,
                debitAccountNumber = customerAccountNo,
                debitAmount = dirtyValue,
                debitNarration     = $"Settlement control for {securityName}{suf}"
            });
            journal.AddCreditEntry(new Creditentry
            {
                creditAccountNumber = portfolioType == Portfolio_Type_Category.FVPL
                    ? portfolioCategory.NewInvestmentAccount
                    : portfolioCategory.FaceValueAccount,
                creditAmount        = faceValue,
                creditNarration     = $"Treasury securities disposed for {securityName}{suf}"
            });
            if (accruedInterest > 0)
                journal.AddCreditEntry(new Creditentry
                {
                    creditAccountNumber = portfolioCategory.CouponRecievableAccount,
                    creditAmount        = accruedInterest,
                    creditNarration     = $"Accrued interest receivable disposal for {securityName}{suf}"
                });

            if (portfolioType == Portfolio_Type_Category.FVOCI)
            {
                if (premiumDiscount.Premium > 0)
                    journal.AddCreditEntry(new Creditentry
                    {
                        creditAccountNumber = portfolioCategory.PremiumAccount,
                        creditAmount        = premiumDiscount.Premium,
                        creditNarration     = $"Premium unwind for {securityName}{suf}"
                    });
                if (premiumDiscount.Discount > 0)
                    journal.AddDebitEntry(new Debitentry
                    {
                        debitAccountNumber = portfolioCategory.Discount_PremiumAccount,
                        debitAmount        = premiumDiscount.Discount,
                        debitNarration     = $"Discount unwind for {securityName}{suf}"
                    });

                var pl = cleanValue - faceValue - premiumDiscount.Premium + premiumDiscount.Discount;
                AddCustomerTradePorLEntry(journal, portfolioCategory, pl, securityName, suf);
            }
            else
            {
                AddCustomerTradePorLEntry(journal, portfolioCategory, cleanValue - faceValue, securityName, suf);
            }
        }

        private static void AddCustomerTradeTreasuryPurchaseEntries(
            JournalPostModel journal,
            CustomerTradeGLMapping gl,
            PortfolioCategory portfolioCategory,
            Portfolio_Type_Category portfolioType,
            decimal faceValue,
            decimal accruedInterest,
            decimal dirtyValue,
            (decimal Premium, decimal Discount) premiumDiscount,
            decimal cleanValue,
            string securityName,
            string suf, string customerAccountNo)
        {
            journal.AddDebitEntry(new Debitentry
            {
                debitAccountNumber = portfolioType == Portfolio_Type_Category.FVPL
                    ? portfolioCategory.NewInvestmentAccount
                    : portfolioCategory.FaceValueAccount,
                debitAmount        = faceValue,
                debitNarration     = $"Treasury securities received for {securityName}{suf}"
            });
            if (accruedInterest > 0)
                journal.AddDebitEntry(new Debitentry
                {
                    debitAccountNumber = portfolioCategory.CouponRecievableAccount,
                    debitAmount        = accruedInterest,
                    debitNarration     = $"Accrued interest receivable return for {securityName}{suf}"
                });

            if (portfolioType == Portfolio_Type_Category.FVOCI)
            {
                if (premiumDiscount.Premium > 0)
                    journal.AddDebitEntry(new Debitentry
                    {
                        debitAccountNumber = portfolioCategory.PremiumAccount,
                        debitAmount        = premiumDiscount.Premium,
                        debitNarration     = $"Premium on treasury purchase for {securityName}{suf}"
                    });
                if (premiumDiscount.Discount > 0)
                    journal.AddCreditEntry(new Creditentry
                    {
                        creditAccountNumber = portfolioCategory.Discount_PremiumAccount,
                        creditAmount        = premiumDiscount.Discount,
                        creditNarration     = $"Discount on treasury purchase for {securityName}{suf}"
                    });

                var pl = cleanValue - faceValue - premiumDiscount.Premium + premiumDiscount.Discount;
                AddCustomerTradePorLEntry(journal, portfolioCategory, pl, securityName, suf, invert: true);
            }
            else
            {
                AddCustomerTradePorLEntry(
                    journal, portfolioCategory, cleanValue - faceValue, securityName, suf, invert: true);
            }

            journal.AddCreditEntry(new Creditentry
            {
                //creditAccountNumber = gl.CustomerSettlementControlAccount,
                creditAccountNumber = customerAccountNo,
                creditAmount = dirtyValue,
                creditNarration     = $"Settlement control for {securityName}{suf}"
            });
        }

        private static void AddCustomerTradePorLEntry(
            JournalPostModel journal,
            PortfolioCategory portfolioCategory,
            decimal amount,
            string securityName,
            string suf,
            bool invert = false)
        {
            if (amount == 0) return;

            var isGain   = invert ? amount < 0 : amount > 0;
            var entryAmt = Math.Abs(amount);

            if (isGain)
                journal.AddCreditEntry(new Creditentry
                {
                    creditAccountNumber = portfolioCategory.PorLAccount,
                    creditAmount        = entryAmt,
                    creditNarration     = $"Gain on {securityName}{suf}"
                });
            else
                journal.AddDebitEntry(new Debitentry
                {
                    debitAccountNumber = portfolioCategory.PorLAccount,
                    debitAmount        = entryAmt,
                    debitNarration     = $"Loss on {securityName}{suf}"
                });
        }
    }
}
