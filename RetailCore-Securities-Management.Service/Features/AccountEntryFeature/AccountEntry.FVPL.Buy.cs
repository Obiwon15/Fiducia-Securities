using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature;
using RetailCore_Securities_Management.Service.Features.DiscountCalculationFeature.cs;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using System.ComponentModel.DataAnnotations;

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
 

            //var portfolioAccountDetails = await _repoPortfolioCategory.GetBy(c => c.Category == booking.Portfolio_Type_Category && c.Sub_Category ==product.InterestBearingInstrumentType.Value);
            //&& c.Sub_Category == booking.Portfolio_Type_Sub_Category);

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

        public async Task LongBuy(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token)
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
            };


            //debit facevalue
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.NewInvestmentAccount,
                debitAmount = bookingInfo.FaceValue,
                debitNarration = $"Debit of facevalue for {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()} security"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CouponRecievableAccount,
                debitAmount = calc.CouponReceivable,
                debitNarration = $"Coupon recieveable {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",

            });

            if (calc.DiscountPremiumAmount < 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.Discount_PremiumAccount,
                    debitAmount = calc.DiscountPremiumAmount,
                    debitNarration = $"Premium/Discount {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.Discount_PremiumAccount,
                    creditAmount = calc.DiscountPremiumAmount,
                    creditNarration = $"Premium/Discount {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
                });
            }

            if (bookingInfo.BookingType == BookingType.CouterParty)
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.CBN_NostroAccount,
                    creditAmount = calc.BondConsideration,
                    creditNarration = $"Booking Consideration {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = accountingInfo.portfolio.AccountNumber,
                    creditAmount = calc.BondConsideration,
                    creditNarration = $"Booking Consideration {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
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

        //still a long plus buy
        public async Task AdditionalPurchase(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token)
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
                debitAccountNumber = glMapping.NewInvestmentAccount,
                debitAmount = transaction.FaceValue,
                debitNarration = $"Debit of facevalue for {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CouponRecievableAccount,
                debitAmount = calc.CouponReceivable,
                debitNarration = $"Coupon recieveable {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",

            });

            if (calc.DiscountPremiumAmount < 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.Discount_PremiumAccount,
                    debitAmount = AsPositive(calc.DiscountPremiumAmount),
                    debitNarration = $"Premium/Discount {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.Discount_PremiumAccount,
                    creditAmount = AsPositive(calc.DiscountPremiumAmount),
                    creditNarration = $"Premium/Discount {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
                });
            }

            if (bookingInfo.BookingType == BookingType.CouterParty)
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.CBN_NostroAccount,
                    creditAmount = calc.BondConsideration,
                    creditNarration = $"Booking Consideration {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = accountingInfo.portfolio.AccountNumber,
                    creditAmount = calc.BondConsideration,
                    creditNarration = $"Booking Consideration {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}"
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

        public async Task TopUp(Guid bookingId, Guid requestId, AppUser user, DateOnly valueDate, SecurityTransaction st, string token)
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
                reconciliationRemarks = $"Additional buy for security {bookingInfo.SecurityName} {bookingInfo.Portfolio_Type_Category.ToString()}/ {bookingInfo.Portfolio_Type_Sub_Category.ToString()}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
            };


            //debit facevalue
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

            journal.ValidateJournal(user);

            var journalResponse = await _journalPostService.PostJournal(journal, user, token);

            
            if (st != null)
            {
                st.JournalPayload = System.Text.Json.JsonSerializer.Serialize(journal);
                st.JournalResponse = System.Text.Json.JsonSerializer.Serialize(journalResponse);
                st.TransactionId = journalResponse?.value?.transactionId;
                st.CustomerAccountNumber = accountingInfo.portfolio?.AccountNumber;
                st.BankInternalAccount = glMapping.CBN_NostroAccount;
            }
        }

        //line 28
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


            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.NewInvestmentAccount,
                debitAmount = st.FaceValue,
                debitNarration = $"Face value for buy {bookingInfo.SecurityName} security"
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CouponRecievableAccount,
                debitAmount = calc.CouponReceivable,
                debitNarration = $"Coupon receivable for long position  buy {bookingInfo.SecurityName} security",

            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Discount_PremiumAccount,
                creditAmount = calc.DiscountPremiumAmount,
                creditNarration = $"Discount/Premium for long position  buy {bookingInfo.SecurityName} security",
            });


            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = calc.BondConsideration,
                creditNarration = $"Consideration for long position  buy {bookingInfo.SecurityName} security",
            });

            //journal.AddDebitEntry(new()
            //{
            //    debitAccountNumber = glMapping.NewInvestmentAccount,
            //    debitAmount = st.FaceValue,
            //    debitNarration = $"Facevalue for buy {bookingInfo.SecurityName} security"
            //});

            //journal.AddDebitEntry(new()
            //{
            //    debitAccountNumber = glMapping.CouponRecievableAccount,
            //    debitAmount = AsPositive( calc.CouponReceivable),
            //    debitNarration = $"Coupon receiveable for long position  buy {bookingInfo.SecurityName} security",

            //});

            //if (calc.DiscountPremiumAmount < 0)
            //{
            //    journal.AddDebitEntry(new()
            //    {
            //        debitAccountNumber = glMapping.Discount_PremiumAccount,
            //        debitAmount = AsPositive(calc.DiscountPremiumAmount),
            //        debitNarration = $"Discount/Premium for long position  buy {bookingInfo.SecurityName} security",

            //    });
            //}
            //else
            //{
            //    journal.AddCreditEntry(new()
            //    {
            //        creditAccountNumber = glMapping.Discount_PremiumAccount,
            //        creditAmount = AsPositive(calc.DiscountPremiumAmount),
            //        creditNarration = $"Discount/Premium for long position  buy {bookingInfo.SecurityName} security",

            //    });
            //}

            //journal.AddDebitEntry(new()
            //{
            //    debitAccountNumber = glMapping.Mtm_Adjustment_Account,
            //    debitAmount = AsPositive( calc.MtmAdjtAmtLongBuy),
            //    debitNarration = $"MTM Adjustment for long position  buy {bookingInfo.SecurityName} security",

            //});

            //journal.AddCreditEntry(new()
            //{
            //    creditAccountNumber = glMapping.CBN_NostroAccount,
            //    creditAmount = AsPositive( calc.BondConsideration),
            //    creditNarration = $"Consideration for long position  buy {bookingInfo.SecurityName} security",
            //});

            //journal.AddCreditEntry(new()
            //{
            //    creditAccountNumber = glMapping.CBN_NostroAccount,
            //    creditAmount = calc.BondConsideration,
            //    creditNarration = $"Consideration for additional buy"
            //});

            //var total = st.FaceValue + calc.CouponReceivable + calc.DiscountPremiumAmount + calc.MtmAdjtAmtLongBuy + calc.BondConsideration;
            ////TODO: P or L
            //if(total <0)
            //{
            //    journal.AddDebitEntry(new()
            //    {
            //        debitAccountNumber = glMapping.PorLAccount,
            //        debitAmount = AsPositive(total),
            //        debitNarration = $"P or L for additional buy"
            //    });
            //}
            //journal.AddCreditEntry(new()
            //{
            //    creditAccountNumber = glMapping.PorLAccount,
            //    creditAmount = AsPositive(total),
            //    creditNarration = $"P or L for additional buy"
            //});

            journal.ValidateJournal(user);

            var journalResponse = await _journalPostService.PostJournal(journal, user, token);

            
            if (st != null)
            {
                st.JournalPayload = System.Text.Json.JsonSerializer.Serialize(journal);
                st.JournalResponse = System.Text.Json.JsonSerializer.Serialize(journalResponse);
                st.TransactionId = journalResponse?.value?.transactionId;
                st.CustomerAccountNumber = accountingInfo.portfolio?.AccountNumber;
                st.BankInternalAccount = glMapping.CBN_NostroAccount;
            }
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

            
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.NewInvestmentAccount,
                debitAmount = bookingInfo.FaceValue,
                debitNarration = $"Face value for short buy {bookingInfo.SecurityName} security"
            });

            if (calc.DiscountPremiumAmount < 0)
            {
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = glMapping.Discount_PremiumAccount,
                    debitAmount = calc.DiscountPremiumAmount,
                    debitNarration = $"Discount/premium for shot buy {bookingInfo.SecurityName} security",

                });
            }
            else
            {
                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = glMapping.Discount_PremiumAccount,
                    creditAmount = calc.DiscountPremiumAmount,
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



            var total = journal.creditEntries.Sum(c => c.creditAmount) + journal.debitEntries.Sum(c => c.debitAmount);


            //TODO: PorL Amount
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.PorLAccount,
                debitAmount = AsPositive(total),
                debitNarration = $"P or L for shot buy {bookingInfo.SecurityName} security",

            });

            journal.ValidateJournal(user);

            var journalResponse = await _journalPostService.PostJournal(journal, user, token);

            
            if (st != null)
            {
                st.JournalPayload = System.Text.Json.JsonSerializer.Serialize(journal);
                st.JournalResponse = System.Text.Json.JsonSerializer.Serialize(journalResponse);
                st.TransactionId = journalResponse?.value?.transactionId;
                st.CustomerAccountNumber = accountingInfo.portfolio?.AccountNumber;
                st.BankInternalAccount = glMapping.CBN_NostroAccount;
            }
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
