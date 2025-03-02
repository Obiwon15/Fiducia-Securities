using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using System.ComponentModel.DataAnnotations;

namespace RetailCore_Securities_Management.Service.Features.AccountEntryFeature
{
    public partial class AccountEntry
    {

        private readonly IGenericRepository<PortfolioCategory> _repoPortfolioCategory;
        private readonly IGenericRepository<SecurityBooking> _repoBooking;
        private readonly IGenericRepository<Product> _repoProduct;
        private readonly IJournalPostService _journalPostService;
        public AccountEntry(IGenericRepository<PortfolioCategory> repoPortfolioCategory, IGenericRepository<SecurityBooking> repoBooking, IGenericRepository<Product> repoProduct, IJournalPostService journalPostService)
        {
            _repoPortfolioCategory = repoPortfolioCategory;
            _repoBooking = repoBooking;
            _repoProduct = repoProduct;
            _journalPostService = journalPostService;
        }


        public async Task<(PortfolioCategory glMapping, SecurityBooking booking, Product product)> Initialize(Guid bookingId)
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

            var portfolioAccountDetails = await _repoPortfolioCategory.GetBy(c => c.Category == booking.Portfolio_Type_Category && c.Sub_Category == booking.Portfolio_Type_Sub_Category);
            if (portfolioAccountDetails is null)
            {
                throw new ValidationException($"Portfolio mapping not found for {booking.Portfolio_Type_Category} and {booking.Portfolio_Type_Sub_Category}");
            }

            return (portfolioAccountDetails, booking, product);

        }

        public async Task LongBuy(Guid bookingId, Guid requestId, AppUser user, string token)
        {
            var accountingInfo = await Initialize(bookingId);
            var glMapping = accountingInfo.glMapping;
            var bookingInfo = accountingInfo.booking;

            JournalPostModel journal = new()
            {
                currencyCode = "",
                reconciliationRemarks = $"",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
            };


            //debit facevalue
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.NewInvestmentAccount,
                debitAmount = bookingInfo.FaceValue,
                debitNarration = $""
            });

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = glMapping.CouponRecievableAccount,
                debitAmount = 0,
                debitNarration = $"",

            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.Discount_PremiumAccount,
                creditAmount = 0,
                creditNarration = $""
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = glMapping.CBN_NostroAccount,
                creditAmount = 0,
                creditNarration = $""
            });

            journal.ValidateJournal(user);

            await _journalPostService.PostJournal(journal, user, token);
        }
    }
}
