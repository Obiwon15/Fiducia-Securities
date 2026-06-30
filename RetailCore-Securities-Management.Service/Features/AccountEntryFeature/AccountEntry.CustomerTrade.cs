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
            var journal = new JournalPostModel
            {
                currencyCode          = string.IsNullOrWhiteSpace(currency) ? "NGN" : currency.Trim(),
                transactionSubSource  = TransactionSubSource.PURCHASEOFSECURITIES,
                reconciliationRemarks = $"Customer BUY — {securityName} — {tradeRef}"
            };

            // Customer-side entries
            journal
                .AddDebitEntry(new Debitentry
                {
                    debitAccountNumber = gl.CustomerSecuritiesAssetAccount,
                    debitAmount        = cleanValue,
                    debitNarration     = $"Securities asset — BUY {securityName}"
                })
                .AddDebitEntry(new Debitentry
                {
                    debitAccountNumber = gl.CustomerAccruedInterestAccount,
                    debitAmount        = accruedInterest,
                    debitNarration     = $"Trade accrued interest — BUY {securityName}"
                })
                .AddCreditEntry(new Creditentry
                {
                    creditAccountNumber = customerAccountNo,
                    creditAmount        = dirtyValue,
                    creditNarration     = $"Customer funding debit — BUY {securityName}"
                });

            // Treasury disposal entries (bank disposes securities to the customer)
            AddCustomerTradeTreasuryDisposalEntries(
                journal, gl, portfolioCategory, portfolioType,
                faceValue, accruedInterest, dirtyValue, premiumDiscount, cleanValue);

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
            string securityName,
            string tradeRef,
            SecurityTransaction st,
            AppUser user,
            string token)
        {
            var journal = new JournalPostModel
            {
                currencyCode          = string.IsNullOrWhiteSpace(currency) ? "NGN" : currency.Trim(),
                transactionSubSource  = TransactionSubSource.SALEOFSECURITIES,
                reconciliationRemarks = $"Customer SELL — {securityName} — {tradeRef}"
            };

            journal
                .AddDebitEntry(new Debitentry
                {
                    debitAccountNumber = customerAccountNo,
                    debitAmount        = dirtyValue,
                    debitNarration     = $"Customer proceeds — SELL {securityName}"
                })
                .AddCreditEntry(new Creditentry
                {
                    creditAccountNumber = gl.CustomerSecuritiesAssetAccount,
                    creditAmount        = proRata,
                    creditNarration     = $"Securities asset reduction — SELL {securityName}"
                })
                .AddCreditEntry(new Creditentry
                {
                    creditAccountNumber = gl.CustomerAccruedInterestAccount,
                    creditAmount        = accruedInterest,
                    creditNarration     = $"Trade accrued interest clearance — SELL {securityName}"
                });

            var realisedDiff = cleanValue - proRata;
            if (realisedDiff > 0)
                journal.AddCreditEntry(new Creditentry
                {
                    creditAccountNumber = gl.SuspenseAccount,
                    creditAmount        = realisedDiff,
                    creditNarration     = $"Customer realised gain on sale — {securityName}"
                });
            else if (realisedDiff < 0)
                journal.AddDebitEntry(new Debitentry
                {
                    debitAccountNumber = gl.SuspenseAccount,
                    debitAmount        = Math.Abs(realisedDiff),
                    debitNarration     = $"Customer realised loss on sale — {securityName}"
                });

            AddCustomerTradeTreasuryPurchaseEntries(
                journal, gl, portfolioCategory, portfolioType,
                faceValue, accruedInterest, dirtyValue, premiumDiscount, cleanValue);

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
            decimal cleanValue)
        {
            journal.AddDebitEntry(new Debitentry
            {
                debitAccountNumber = gl.CustomerSettlementControlAccount,
                debitAmount        = dirtyValue,
                debitNarration     = "Settlement control — customer BUY"
            });
            journal.AddCreditEntry(new Creditentry
            {
                creditAccountNumber = portfolioCategory.FaceValueAccount,
                creditAmount        = faceValue,
                creditNarration     = "Treasury securities disposed"
            });
            journal.AddCreditEntry(new Creditentry
            {
                creditAccountNumber = portfolioCategory.CouponRecievableAccount,
                creditAmount        = accruedInterest,
                creditNarration     = "Accrued interest receivable — disposal"
            });

            if (portfolioType == Portfolio_Type_Category.FVOCI)
            {
                if (premiumDiscount.Premium > 0)
                    journal.AddCreditEntry(new Creditentry
                    {
                        creditAccountNumber = portfolioCategory.PremiumAccount,
                        creditAmount        = premiumDiscount.Premium,
                        creditNarration     = "Premium unwind — treasury disposal"
                    });
                if (premiumDiscount.Discount > 0)
                    journal.AddDebitEntry(new Debitentry
                    {
                        debitAccountNumber = portfolioCategory.Discount_PremiumAccount,
                        debitAmount        = premiumDiscount.Discount,
                        debitNarration     = "Discount unwind — treasury disposal"
                    });

                var pl = cleanValue - faceValue - premiumDiscount.Premium + premiumDiscount.Discount;
                AddCustomerTradePorLEntry(journal, portfolioCategory, pl, "Treasury disposal");
            }
            else
            {
                AddCustomerTradePorLEntry(journal, portfolioCategory, cleanValue - faceValue, "Treasury disposal");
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
            decimal cleanValue)
        {
            journal.AddDebitEntry(new Debitentry
            {
                debitAccountNumber = portfolioCategory.FaceValueAccount,
                debitAmount        = faceValue,
                debitNarration     = "Treasury securities received"
            });
            journal.AddDebitEntry(new Debitentry
            {
                debitAccountNumber = portfolioCategory.CouponRecievableAccount,
                debitAmount        = accruedInterest,
                debitNarration     = "Accrued interest receivable — inventory return"
            });

            if (portfolioType == Portfolio_Type_Category.FVOCI)
            {
                if (premiumDiscount.Premium > 0)
                    journal.AddDebitEntry(new Debitentry
                    {
                        debitAccountNumber = portfolioCategory.PremiumAccount,
                        debitAmount        = premiumDiscount.Premium,
                        debitNarration     = "Premium on treasury purchase"
                    });
                if (premiumDiscount.Discount > 0)
                    journal.AddCreditEntry(new Creditentry
                    {
                        creditAccountNumber = portfolioCategory.Discount_PremiumAccount,
                        creditAmount        = premiumDiscount.Discount,
                        creditNarration     = "Discount on treasury purchase"
                    });

                var pl = cleanValue - faceValue - premiumDiscount.Premium + premiumDiscount.Discount;
                AddCustomerTradePorLEntry(journal, portfolioCategory, pl, "Treasury purchase", invert: true);
            }
            else
            {
                AddCustomerTradePorLEntry(
                    journal, portfolioCategory, cleanValue - faceValue, "Treasury purchase", invert: true);
            }

            journal.AddCreditEntry(new Creditentry
            {
                creditAccountNumber = gl.CustomerSettlementControlAccount,
                creditAmount        = dirtyValue,
                creditNarration     = "Settlement control — customer SELL"
            });
        }

        private static void AddCustomerTradePorLEntry(
            JournalPostModel journal,
            PortfolioCategory portfolioCategory,
            decimal amount,
            string context,
            bool invert = false)
        {
            if (amount == 0) return;

            var isGain    = invert ? amount < 0 : amount > 0;
            var entryAmt  = Math.Abs(amount);

            if (isGain)
                journal.AddCreditEntry(new Creditentry
                {
                    creditAccountNumber = portfolioCategory.PorLAccount,
                    creditAmount        = entryAmt,
                    creditNarration     = $"Gain on {context}"
                });
            else
                journal.AddDebitEntry(new Debitentry
                {
                    debitAccountNumber = portfolioCategory.PorLAccount,
                    debitAmount        = entryAmt,
                    debitNarration     = $"Loss on {context}"
                });
        }
    }
}
