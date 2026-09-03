using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature;
using RetailCore_Securities_Management.Service.Features.DiscountCalculationFeature.cs;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.AccountEntryFeature
{
    public class DiscountAccountEntry : IDiscountAccountEntry   
    {
        private readonly IGenericRepository<PortfolioCategory> _repoPortfolioCategory;
        private readonly IGenericRepository<SecurityBooking> _repoBooking;
        private readonly IGenericRepository<Product> _repoProduct;
        private readonly IJournalPostService _journalPostService;
        private readonly ICustomerPortfolioService _customerPortfolioService;

        public DiscountAccountEntry(
            IGenericRepository<PortfolioCategory> repoPortfolioCategory,
            IGenericRepository<SecurityBooking> repoBooking,
            IGenericRepository<Product> repoProduct,
            IJournalPostService journalPostService,
            ICustomerPortfolioService customerPortfolioService)
        {
            _repoPortfolioCategory = repoPortfolioCategory;
            _repoBooking = repoBooking;
            _repoProduct = repoProduct;
            _journalPostService = journalPostService;
            _customerPortfolioService = customerPortfolioService;
        }

        private async Task<(PortfolioCategory glMapping, SecurityBooking booking, Product product, CustomerPortfolio portfolio)> Initialize(Guid bookingId)
        {
            var booking = await _repoBooking.GetByIdAsync(bookingId)
                ?? throw new ValidationException("Booking record not found");

            var product = await _repoProduct.GetByIdAsync(booking.ProductId)
                ?? throw new ValidationException("Product not found");

            var sanitizedValue = product.InstrumentName.Replace(" ", "_");
            var subCategoryEnum = Enum.Parse<Security_Category>(sanitizedValue);

            var glMapping = await _repoPortfolioCategory.GetBy(c =>
                c.Category == booking.Portfolio_Type_Category &&
                c.Sub_Category == subCategoryEnum &&
                !c.Deleted)
                ?? throw new ValidationException($"Portfolio mapping not found for {booking.Portfolio_Type_Category} and {subCategoryEnum}");

            CustomerPortfolio portfolio = null;

            if (booking.BookingType == BookingType.Customer)
            {
                portfolio = (await _customerPortfolioService.GetDetails(booking.CustomerPortfolioId.Value)).Data;
            }

            return (glMapping, booking, product, portfolio);
        }

        public async Task LongBuy(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token, NewBookingModel model)
        {
            var accountingInfo = await Initialize(bookingId);
            var (glMapping, bookingInfo, productInfo, portfolio) = accountingInfo;

            var journal = new JournalPostModel
            {
                currencyCode = productInfo.Currency,
                reconciliationRemarks = $"Buy for {bookingInfo.SecurityCode}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
            };

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.NewInvestmentAccount,
                debitAmount = model.FaceValue.Value,
                debitNarration = $"FaceValue booking for {bookingInfo.SecurityName}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Discount_PremiumAccount,
                creditAmount = model.DiscountValue.Value,
                creditNarration = $"Discount Value credit for {bookingInfo.SecurityName}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = model.Consideration.Value,
                creditNarration = $"Consideration credit for {bookingInfo.SecurityName}"
            });

            journal.ValidateJournal(user);

            journal.valueDate = transaction.ValueDate;
            journal.isFuture = transaction.IsFutureTransaction;

            var journalResponse = await _journalPostService.PostJournal(journal, user, token);

            transaction.JournalPayload = System.Text.Json.JsonSerializer.Serialize(journal);
            transaction.JournalResponse = System.Text.Json.JsonSerializer.Serialize(journalResponse);
            transaction.TransactionId = journalResponse?.value?.transactionId;
            transaction.CustomerAccountNumber = portfolio?.AccountNumber;
            transaction.BankInternalAccount = glMapping.CBN_NostroAccount;
        }

        public async Task Fvoci_LongBuy(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token, NewBookingModel model)
        {
            var accountingInfo = await Initialize(bookingId);
            var (glMapping, bookingInfo, productInfo, portfolio) = accountingInfo;

            var journal = new JournalPostModel
            {
                currencyCode = productInfo.Currency,
                reconciliationRemarks = $"Buy for {bookingInfo.SecurityCode}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
            };

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.FaceValueAccount,
                debitAmount = model.FaceValue.Value,
                debitNarration = $"FaceValue booking for {bookingInfo.SecurityName}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Discount_PremiumAccount,
                creditAmount = model.DiscountValue.Value,
                creditNarration = $"Discount Value debit for {bookingInfo.SecurityName}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = model.Consideration.Value,
                creditNarration = $"Consideration for {bookingInfo.SecurityName}"
            });

            journal.ValidateJournal(user);

            journal.valueDate = transaction.ValueDate;
            journal.isFuture = transaction.IsFutureTransaction;

            var journalResponse = await _journalPostService.PostJournal(journal, user, token);
            
            transaction.JournalPayload = System.Text.Json.JsonSerializer.Serialize(journal);
            transaction.JournalResponse = System.Text.Json.JsonSerializer.Serialize(journalResponse);
            transaction.TransactionId = journalResponse?.value?.transactionId;
            transaction.CustomerAccountNumber = portfolio?.AccountNumber;
            transaction.BankInternalAccount = glMapping.CBN_NostroAccount;
        }

        public async Task Amortised_Buy(Guid bookingId, Guid requestId, AppUser user, SecurityTransaction transaction, string token, NewBookingModel model)
        {
            var accountingInfo = await Initialize(bookingId);
            var (glMapping, bookingInfo, productInfo, portfolio) = accountingInfo;

            var journal = new JournalPostModel
            {
                currencyCode = productInfo.Currency,
                reconciliationRemarks = $"Buy for {bookingInfo.SecurityCode}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES
            };

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.FaceValueAccount,
                debitAmount = model.FaceValue.Value,
                debitNarration = $"FaceValue booking for {bookingInfo.SecurityName}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Discount_PremiumAccount,
                creditAmount = model.DiscountValue.Value,
                creditNarration = $"Discount Value debit for {bookingInfo.SecurityName}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = model.Consideration.Value,
                creditNarration = $"Consideration for {bookingInfo.SecurityName}"
            });

            journal.ValidateJournal(user);

            journal.valueDate = transaction.ValueDate;
            journal.isFuture = transaction.IsFutureTransaction;

            var journalResponse = await _journalPostService.PostJournal(journal, user, token);

            transaction.JournalPayload = System.Text.Json.JsonSerializer.Serialize(journal);
            transaction.JournalResponse = System.Text.Json.JsonSerializer.Serialize(journalResponse);
            transaction.TransactionId = journalResponse?.value?.transactionId;
            transaction.CustomerAccountNumber = portfolio?.AccountNumber;
            transaction.BankInternalAccount = glMapping.CBN_NostroAccount;
        }
    }
}
