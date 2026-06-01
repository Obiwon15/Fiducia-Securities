using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature;
using RetailCore_Securities_Management.Service.Features.DiscountCalculationFeature.cs;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using System.ComponentModel.DataAnnotations;
using static Azure.Core.HttpHeader;

namespace RetailCore_Securities_Management.Service.Features.AccountEntryFeature
{
    public partial class AccountEntry : IAccountEntry
    {
        private readonly IGenericRepository<PortfolioCategory> _repoPortfolioCategory;
        private readonly IGenericRepository<SecurityBooking> _repoBooking;
        private readonly IGenericRepository<Product> _repoProduct;
        private readonly IJournalPostService _journalPostService;
        private readonly IBondCalculationService _calculator;
        private readonly IDiscountCalculatorService _discountCalculator;
        private readonly ICustomerPortfolioService _customerPortfolioService;
        public AccountEntry(IGenericRepository<PortfolioCategory> repoPortfolioCategory, IGenericRepository<SecurityBooking> repoBooking, IGenericRepository<Product> repoProduct, IJournalPostService journalPostService, IBondCalculationService calculator, IDiscountCalculatorService discountCalculator, ICustomerPortfolioService customerPortfolioService)
        {
            _repoPortfolioCategory = repoPortfolioCategory;
            _repoBooking = repoBooking;
            _repoProduct = repoProduct;
            _journalPostService = journalPostService;
            _calculator = calculator;
            _discountCalculator = discountCalculator;
            _customerPortfolioService = customerPortfolioService;
        }
        private async Task<(PortfolioCategory glMapping, SecurityBooking booking, Product product, CustomerPortfolio portfolio)> Initialize(Guid bookingId)
        {
            var booking = await _repoBooking.GetByIdAsync(bookingId);
            if (booking is null)
            {
                throw new ValidationException("Booking record not found");
            }

            var product = await _repoProduct.GetByIdAsync(booking.ProductId);
            if (product is null)
            {
                throw new ValidationException("Product not found");
            }
 
            var sanitizedValue = product.InstrumentName.Replace(" ", "_");
            var subCategoryEnum = Enum.Parse<Security_Category>(sanitizedValue);
            var portfolioAccountDetails = await _repoPortfolioCategory.GetBy(c =>
               c.Category == booking.Portfolio_Type_Category &&
               c.Sub_Category == subCategoryEnum &&
               !c.Deleted);

            if (portfolioAccountDetails is null)
            {
                throw new ValidationException($"Portfolio mapping not found for {booking.Portfolio_Type_Category} and {booking.Portfolio_Type_Sub_Category}");
            }
            CustomerPortfolio portfolio = null;
            if (booking.BookingType == BookingType.Customer)
            {

                var customerPortfolio = await _customerPortfolioService.GetDetails(booking.CustomerPortfolioId.Value);
                portfolio = customerPortfolio.Data;
               
            }

            return (portfolioAccountDetails, booking, product,portfolio);

        }

        public async Task LongBuy(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token, CalcInvestmentBondResponse calc)
        {
            /*
               FVPL at PAR : when the face value is equal to the consideration)   
                DR	    Investment 	            1,500.00
                DR	    Coupon Receivable	    103.94
                CR	    Discount/Premium	    103.94 
                CR	    CBN Nostro	            1,500.00

              FVPL at premium : when consideration is > than faceValue)
                DR	    Investment 	            1,500.00
                DR	    Coupon Receivable	    103.94
                CR	    Discount/Premium	    750.00
                CR	    CBN Nostro	            2,353.94

              FVPL at discount : when consideration is < than faceValue
                DR	    Investment 	            1,500.00
                DR	    Coupon Receivable	    103.94
                CR	    Discount/Premium	    1,350.00 
                CR	    CBN Nostro	            253.94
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
            };

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.NewInvestmentAccount,
                //debitAmount = bookingInfo.FaceValue,
                debitAmount = transaction.FaceValue,
                debitNarration = $"Debit of facevalue for {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()} security{Suf(bookingInfo, "B")}"
            });

            if (calc.CouponReceivable != 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.CouponRecievableAccount,
                    debitAmount = AsPositive(calc.CouponReceivable),
                    debitNarration = $"Coupon recieveable {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}{Suf(bookingInfo, "B")}",
                });
            }

            //At Premium
            //if (calc.DiscountPremiumAmount < 0)
            if (transaction.Price > 100)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.Discount_PremiumAccount,
                    debitAmount = AsPositive(calc.DiscountPremiumAmount),
                    debitNarration = $"Debit Premium {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}{Suf(bookingInfo, "B")}"
                });
            }

            //At Discount
            //else if (calc.DiscountPremiumAmount > 0)
            if (transaction.Price < 100)
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.Discount_PremiumAccount,
                    creditAmount = calc.DiscountPremiumAmount,
                    creditNarration = $"Credit Discount {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}{Suf(bookingInfo, "B")}"
                });
            }

            if (bookingInfo.BookingType == BookingType.CouterParty)
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.CBN_NostroAccount,
                    creditAmount = calc.BondConsideration,
                    creditNarration = $"Booking Consideration {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}{Suf(bookingInfo, "B")}"
                });
            }

            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = accountingInfo.portfolio.AccountNumber,
                    creditAmount = calc.BondConsideration,
                    creditNarration = $"Booking Consideration {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}{Suf(bookingInfo, "B")}"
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

        //If a customer wants to sell to a bank
        public async Task AdditionalPurchase(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token, CalcInvestmentBondResponse calc)
        {
            /*
             FVPL additional buy at par
             DR      Investment           3, 500.00
             DR      Coupon Receivable    347.53

             if DiscountPremiumAmount < 0: 
                DR      Discount/ Premium    347.53
             if DiscountPremiumAmount > 0: 
                CR      Discount/ Premium    347.53

             if  CouterParty:
                CR: CBN_NostroAccount: BondConsideration
            if Customer: 
                CR: portfolio.AccountNumber: BondConsideration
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
                debitAccountNumber = glMapping.NewInvestmentAccount,
                debitAmount = transaction.FaceValue,
                debitNarration = $"Debit of facevalue for {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            });

            if (calc.CouponReceivable != 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.CouponRecievableAccount,
                    debitAmount = AsPositive(calc.CouponReceivable),
                    debitNarration = $"Coupon recieveable {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}{Suf(bookingInfo, "B")}"
                });
            }

            if (calc.DiscountPremiumAmount < 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.Discount_PremiumAccount,
                    debitAmount = AsPositive(calc.DiscountPremiumAmount),
                    debitNarration = $"Premium/Discount {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}{Suf(bookingInfo, "B")}"
                });
            }
            else if (calc.DiscountPremiumAmount > 0)
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.Discount_PremiumAccount,
                    creditAmount = calc.DiscountPremiumAmount,
                    creditNarration = $"Premium/Discount {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}{Suf(bookingInfo, "B")}"
                });
            }

            if (bookingInfo.BookingType == BookingType.CouterParty)
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.CBN_NostroAccount,
                    creditAmount = calc.BondConsideration,
                    creditNarration = $"Booking Consideration {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}{Suf(bookingInfo, "B")}"
                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = accountingInfo.portfolio.AccountNumber,
                    creditAmount = calc.BondConsideration,
                    creditNarration = $"Booking Consideration {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}{Suf(bookingInfo, "B")}"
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

        //bank wants to buy more and top up existing instrument
        public async Task FVPL_AdditionalBuy(Guid bookingId, Guid requestId, AppUser user, DateOnly valueDate, SecurityTransaction st, string token, CalcInvestmentBondResponse calc)
        {
            /*
             FVPL additional buy at par
             DR      Investment           3, 500.00
             DR      Coupon Receivable    347.53
             CR      CBN Nostro           3,500.00

             if DiscountPremiumAmount < 0: 
                DR      Discount/ Premium    347.53
             if DiscountPremiumAmount > 0: 
                CR      Discount/ Premium    347.53
             */

            var accountingInfo = await Initialize(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;
            var productInfo = accountingInfo.product;

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Additional buy for security {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
            };

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.NewInvestmentAccount,
                debitAmount = st.FaceValue,
                debitNarration = $"Facevalue for additional buy {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            });

            if (calc.CouponReceivable != 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.CouponRecievableAccount,
                    debitAmount =  AsPositive(calc.CouponReceivable),
                    debitNarration = $"Coupon receivable {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",

                });
            }
           
            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = calc.BondConsideration,
                creditNarration = $"Consideration for additional buy {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()} "
            });

            if (calc.DiscountPremiumAmount < 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.Discount_PremiumAccount,
                    debitAmount = AsPositive(calc.DiscountPremiumAmount),
                    debitNarration = $"Discount/Premium for {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
                });
            }
            else if (calc.DiscountPremiumAmount > 0)
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.Discount_PremiumAccount,
                    creditAmount = calc.DiscountPremiumAmount,
                    creditNarration = $"Discount/Premium for {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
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

        //when facevalue is negative and you buy it into positive
        public async Task OverBuyingTopUp(Guid bookingId, Guid requestId, AppUser user, DateOnly valueDate, SecurityTransaction st, decimal mtmAdjustment, string token)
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
                ValueDate = valueDate,
                MaturityDate = productInfo.MaturityDate,

            }).Data;

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Over buying into long postion for security {bookingInfo.SecurityName}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                requestId = st.JournalPostingReference
            };

            if (st.FaceValue > 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.NewInvestmentAccount,
                    debitAmount = st.FaceValue,
                    debitNarration = $"Face value for buy {bookingInfo.SecurityName} security"
                });
            }

            if (calc.CouponReceivable > 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.CouponRecievableAccount,
                    debitAmount = AsPositive(calc.CouponReceivable),
                    debitNarration = $"Coupon receivable for long position  buy {bookingInfo.SecurityName} security",
                });
            }

            if (calc.DiscountPremiumAmount < 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.Discount_PremiumAccount,
                    debitAmount = AsPositive(calc.DiscountPremiumAmount),
                    debitNarration = $"Discount/Premium for long position  buy {bookingInfo.SecurityName} security",
                });
            }
            else if (calc.DiscountPremiumAmount > 0)
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.Discount_PremiumAccount,
                    creditAmount = calc.DiscountPremiumAmount,
                    creditNarration = $"Discount/Premium for long position  buy {bookingInfo.SecurityName} security",
                });
            }

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = calc.BondConsideration,
                creditNarration = $"Consideration for long position  buy {bookingInfo.SecurityName} security",
            });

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

        //when the face value will still be in negative after deducting
        public async Task ShortBuy(Guid bookingId, Guid requestId, AppUser user, DateOnly valueDate,SecurityTransaction st, decimal mtmAdjustment, string token)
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
               
                ValueDate = valueDate,
                MaturityDate = productInfo.MaturityDate,

            }).Data;

            JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Short buy for security {bookingInfo.SecurityName}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                requestId = st.JournalPostingReference
            };

            //Ugo to provide the correct entries
            //DR Investment Acct
            //DR Coupon Receivable
            //DR PoL with total amount (total credit + total debit)
            //CR MTM Adjustment

            // if DiscountPremiumAmount < 0
            //DR: discount Premium
            //if DiscountPremiumAmount > 0 
            //CR : discount Premium

            /* corrected
            Cr FVPL Investment Asset

            If you buy cheaper than you sold (profit):
            Dr Securities Sold Short        100
            Cr Cash/Bank                    98
            Cr Trading Gain (P&L)           2

            If you buy higher than you sold (loss):
            Dr Securities Sold Short        100
            Dr Trading Loss (P&L)           2
            Cr Cash/Bank                    102
            */


            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.NewInvestmentAccount,
                //debitAmount = bookingInfo.FaceValue,
                debitAmount = AsPositive(st.FaceValue),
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

            else if(calc.DiscountPremiumAmount != 0)
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.Discount_PremiumAccount,
                    creditAmount = calc.DiscountPremiumAmount,
                    creditNarration = $"Discount/premium for shot buy {bookingInfo.SecurityName} security",

                });
            }

            if (calc.CouponReceivable != 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.CouponRecievableAccount,
                    debitAmount = AsPositive(calc.CouponReceivable),
                    debitNarration = $"CouponReceivable for shot buy {bookingInfo.SecurityName} security",
                });
            }

            if(calc.MtmAdjtAmtLongSaleShortBuy != 0)
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.Mtm_Adjustment_Account,
                    creditAmount = calc.MtmAdjtAmtLongSaleShortBuy,
                    creditNarration = $"MTM Adjustment for short buy {bookingInfo.SecurityName} security"
                });
            }
        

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

            ////TODO: PorL Amount
            //journal.AddDebitEntry(new()
            //{
            //    debitAccountNumber = glMapping.PorLAccount,
            //    debitAmount = AsPositive(total),
            //    debitNarration = $"P or L for shot buy {bookingInfo.SecurityName} security",

            //});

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

        public static decimal AsPositive( decimal amount)
        {
            if (amount < 0)
                return (amount * (-1));
            else
                return amount;
        }
    }
}



/*Top Up

 journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.NewInvestmentAccount,
                debitAmount = st.FaceValue,
                debitNarration = $"Facevalue for additional buy {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CouponRecievableAccount,
                debitAmount =  AsPositive( calc.CouponReceivable),
                debitNarration = $"Coupon receivable {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",

            });
           
            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = calc.BondConsideration,
                creditNarration = $"Consideration for additional buy {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()} "
            });

            if (calc.DiscountPremiumAmount != 0)
            {
                if (calc.DiscountPremiumAmount < 0)
                {
                    journal.AddDebitEntry(new()
                    {
                        debitAccountNumber = glMapping.Discount_PremiumAccount,
                        debitAmount = AsPositive(calc.DiscountPremiumAmount),
                        debitNarration = $"Discount/Premium for {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
                    });
                }
                else
                {
                    journal.AddCreditEntry(new()
                    {
                        creditAccountNumber = glMapping.Discount_PremiumAccount,
                        creditAmount = AsPositive(calc.DiscountPremiumAmount),
                        creditNarration = $"Discount/Premium for {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
                    });
                }
            }*/

/*Additional Purchase
 journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.NewInvestmentAccount,
                debitAmount = st.FaceValue,
                debitNarration = $"Facevalue for additional buy {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CouponRecievableAccount,
                debitAmount =  AsPositive( calc.CouponReceivable),
                debitNarration = $"Coupon receivable {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",

            });
           
            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = calc.BondConsideration,
                creditNarration = $"Consideration for additional buy {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()} "
            });

            if (calc.DiscountPremiumAmount != 0)
            {
                if (calc.DiscountPremiumAmount < 0)
                {
                    journal.AddDebitEntry(new()
                    {
                        debitAccountNumber = glMapping.Discount_PremiumAccount,
                        debitAmount = AsPositive(calc.DiscountPremiumAmount),
                        debitNarration = $"Discount/Premium for {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
                    });
                }
                else
                {
                    journal.AddCreditEntry(new()
                    {
                        creditAccountNumber = glMapping.Discount_PremiumAccount,
                        creditAmount = AsPositive(calc.DiscountPremiumAmount),
                        creditNarration = $"Discount/Premium for {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
                    });
                }
            }*/

/*fvpl additional purchase

            //if (calc.DiscountPremiumAmount < 0)
            //{
            //    journal.AddDebitEntry(new()
            //    {
            //        debitAccountNumber = glMapping.Discount_PremiumAccount,
            //        debitAmount = AsPositive(calc.DiscountPremiumAmount),
            //        debitNarration = $"Premium/Discount {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            //    });
            //}
            //else
            //{
            //    journal.AddCreditEntry(new()
            //    {
            //        creditAccountNumber = glMapping.Discount_PremiumAccount,
            //        creditAmount = AsPositive(calc.DiscountPremiumAmount),
            //        creditNarration = $"Premium/Discount {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            //    });
            //}

            //if (bookingInfo.BookingType == BookingType.CouterParty)
            //{
            //    journal.AddCreditEntry(new()
            //    {
            //        creditAccountNumber = glMapping.CBN_NostroAccount,
            //        creditAmount = calc.BondConsideration,
            //        creditNarration = $"Booking Consideration {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            //    });
            //}
            //else
            //{
            //    journal.AddCreditEntry(new()
            //    {
            //        creditAccountNumber = accountingInfo.portfolio.AccountNumber,
            //        creditAmount = calc.BondConsideration,
            //        creditNarration = $"Booking Consideration {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            //    });
            //}*/

/*FVPL Top Up
JournalPostModel journal = new()
            {
                currencyCode = accountingInfo.product.Currency,
                reconciliationRemarks = $"Additional buy for security {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
            };

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.NewInvestmentAccount,
                debitAmount = st.FaceValue,
                debitNarration = $"Facevalue for additional buy {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CouponRecievableAccount,
                debitAmount =  AsPositive( calc.CouponReceivable),
                debitNarration = $"Coupon receivable {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",

            });
           
            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = calc.BondConsideration,
                creditNarration = $"Consideration for additional buy {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()} "
            });

            if (calc.DiscountPremiumAmount != 0)
            {
                if (calc.DiscountPremiumAmount < 0)
                {
                    journal.AddDebitEntry(new()
                    {
                        debitAccountNumber = glMapping.Discount_PremiumAccount,
                        debitAmount = AsPositive(calc.DiscountPremiumAmount),
                        debitNarration = $"Discount/Premium for {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
                    });
                }
                else
                {
                    journal.AddCreditEntry(new()
                    {
                        creditAccountNumber = glMapping.Discount_PremiumAccount,
                        creditAmount = AsPositive(calc.DiscountPremiumAmount),
                        creditNarration = $"Discount/Premium for {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
                    });
                }
            }
*/