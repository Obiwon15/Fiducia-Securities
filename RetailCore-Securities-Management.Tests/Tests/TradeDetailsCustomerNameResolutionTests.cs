using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Moq;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.BookingFeature;
using Xunit;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// Unit tests for GetTradeDetails' Portfolio/Sub-Portfolio label resolution
    /// (GET v1/CustomerPortfolio/trade/{transactionId} and GET v1/booking/trade/{transactionId} both
    /// call this same method). A trade booked under a customer SubAccount carries no SubPortfolioId,
    /// so without an override its Portfolio/SubPortfolio fields would render the bank-category label
    /// (FVPL/FVOCI/HTM) and an empty string instead of the customer's portfolio/sub-account name.
    /// </summary>
    public class TradeDetailsCustomerNameResolutionTests
    {
        private readonly Mock<IGenericRepository<SecurityTransaction>> _txnRepo = new();
        private readonly Mock<IGenericRepository<SecurityBooking>> _bookingRepo = new();
        private readonly Mock<IGenericRepository<Product>> _productRepo = new();
        private readonly Mock<IGenericRepository<SubPortfolio>> _subPortfolioRepo = new();
        private readonly Mock<IGenericRepository<PortfolioCategory>> _glMappingRepo = new();
        private readonly Mock<IGenericRepository<CustomerPortfolio>> _customerPortfolioRepo = new();
        private readonly Mock<IGenericRepository<SubAccount>> _subAccountRepo = new();
        private readonly Mock<ISecurityActivityLogService> _activityLogService = new();

        private readonly List<SecurityTransaction> _transactions = new();
        private readonly List<SecurityBooking> _bookings = new();
        private readonly List<CustomerPortfolio> _customerPortfolios = new();
        private readonly List<SubAccount> _subAccounts = new();

        public TradeDetailsCustomerNameResolutionTests()
        {
            _txnRepo.Setup(r => r.GetBy(It.IsAny<Expression<Func<SecurityTransaction, bool>>>()))
                .ReturnsAsync((Expression<Func<SecurityTransaction, bool>> pred) =>
                    _transactions.AsQueryable().FirstOrDefault(pred));
            _txnRepo.Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityTransaction, bool>>>()))
                .ReturnsAsync((Expression<Func<SecurityTransaction, bool>> pred) =>
                    _transactions.Where(pred.Compile()).ToList());

            _bookingRepo.Setup(r => r.GetBy(It.IsAny<Expression<Func<SecurityBooking, bool>>>()))
                .ReturnsAsync((Expression<Func<SecurityBooking, bool>> pred) =>
                    _bookings.AsQueryable().FirstOrDefault(pred));

            _productRepo.Setup(r => r.GetAsync(It.IsAny<Expression<Func<Product, bool>>>()))
                .ReturnsAsync(new List<Product>());

            _subPortfolioRepo.Setup(r => r.GetAsync(It.IsAny<Expression<Func<SubPortfolio, bool>>>()))
                .ReturnsAsync(new List<SubPortfolio>());

            _glMappingRepo.Setup(r => r.GetAsync(It.IsAny<Expression<Func<PortfolioCategory, bool>>>()))
                .ReturnsAsync(new List<PortfolioCategory>());

            _customerPortfolioRepo.Setup(r => r.GetBy(It.IsAny<Expression<Func<CustomerPortfolio, bool>>>()))
                .ReturnsAsync((Expression<Func<CustomerPortfolio, bool>> pred) =>
                    _customerPortfolios.AsQueryable().FirstOrDefault(pred));

            _subAccountRepo.Setup(r => r.GetBy(It.IsAny<Expression<Func<SubAccount, bool>>>()))
                .ReturnsAsync((Expression<Func<SubAccount, bool>> pred) =>
                    _subAccounts.AsQueryable().FirstOrDefault(pred));

            _activityLogService.Setup(s => s.GetLogBySecurityBookingId(It.IsAny<Guid>()))
                .ReturnsAsync(new PagedResponse<IReadOnlyList<SecurityActivityLog>>("ok", new List<SecurityActivityLog>(), 0, 1, 10));
        }

        private SecurityBookingService BuildService() => new SecurityBookingService(
            _bookingRepo.Object,    // repo
            null!,                  // repoRequest
            _activityLogService.Object, // activitylogService
            null!,                  // accountingEntry
            null!,                  // calculator
            _productRepo.Object,    // repoProduct
            null!,                  // bookingRequestService
            _txnRepo.Object,        // repoSecurityTransaction
            null!,                  // repoCouponSchedule
            _customerPortfolioRepo.Object, // repoCustomerPortfolio
            null!,                  // bondCalculationService
            null!,                  // discountCalculatorService
            null!,                  // env
            null!,                  // httpContextAccessor
            null!,                  // htppHelper
            null!,                  // loginService
            Mock.Of<ILogger<SecurityBookingService>>(),
            _subPortfolioRepo.Object,   // repoSubPortfolio
            null!,                      // repoMtmInstrument
            _glMappingRepo.Object,      // repoGLMapping
            _subAccountRepo.Object,     // repoSubAccount
            null!);                     // repoValuationEod

        [Fact]
        public async Task Resolves_customer_portfolio_and_subaccount_names_for_a_customer_trade()
        {
            var txId = Guid.NewGuid();
            var bookingId = Guid.NewGuid();
            var customerPortfolioId = Guid.NewGuid();
            var subAccountId = Guid.NewGuid();

            _customerPortfolios.Add(new CustomerPortfolio { Id = customerPortfolioId, AccountName = "Musa Abdulazeez" });
            _subAccounts.Add(new SubAccount { Id = subAccountId, Name = "Hope Holdings" });

            _bookings.Add(new SecurityBooking
            {
                Id = bookingId,
                CustomerPortfolioId = customerPortfolioId,
                SubAccountId = subAccountId,
                SubPortfolioId = null,
                Portfolio_Type_Category = Portfolio_Type_Category.FVPL
            });

            _transactions.Add(new SecurityTransaction
            {
                Id = txId,
                SecurityBookingId = bookingId,
                BookingTransactionType = BookingTransactionType.Buy
            });

            var service = BuildService();
            var result = await service.GetTradeDetails(txId, null!);

            Assert.NotNull(result?.Data);
            Assert.Equal("Musa Abdulazeez", result.Data.Portfolio);
            Assert.Equal("Hope Holdings", result.Data.SubPortfolio);
        }

        [Fact]
        public async Task Falls_back_to_category_label_when_not_a_customer_trade()
        {
            var txId = Guid.NewGuid();
            var bookingId = Guid.NewGuid();

            _bookings.Add(new SecurityBooking
            {
                Id = bookingId,
                CustomerPortfolioId = null,
                SubAccountId = null,
                SubPortfolioId = null,
                Portfolio_Type_Category = Portfolio_Type_Category.FVOCI
            });

            _transactions.Add(new SecurityTransaction
            {
                Id = txId,
                SecurityBookingId = bookingId,
                BookingTransactionType = BookingTransactionType.Buy
            });

            var service = BuildService();
            var result = await service.GetTradeDetails(txId, null!);

            Assert.Equal("FVOCI", result.Data.Portfolio);
            Assert.Equal(string.Empty, result.Data.SubPortfolio);
        }

        // ── TradeType: CASA trades show the customer's side (CustomerTransactionType) ──

        private async Task<string> TradeTypeOf(SecurityTransaction tx)
        {
            var bookingId = Guid.NewGuid();
            _bookings.Add(new SecurityBooking { Id = bookingId, Portfolio_Type_Category = Portfolio_Type_Category.FVPL });
            tx.Id = Guid.NewGuid();
            tx.SecurityBookingId = bookingId;
            _transactions.Add(tx);

            var result = await BuildService().GetTradeDetails(tx.Id, null!);
            return result.Data.TradeType;
        }

        [Theory]
        [InlineData(BookingTransactionType.Buy, TradeDirection.Buy, BookingTransactionType.Sell, "Sell")]   // FE Buy: treasury Buy, customer Sell
        [InlineData(BookingTransactionType.Sell, TradeDirection.Sell, BookingTransactionType.Buy, "Buy")]   // FE Sell: treasury Sell, customer Buy
        public async Task CasaTrade_TradeType_IsCustomerSide(
            BookingTransactionType feType, TradeDirection direction, BookingTransactionType customerType, string expected)
        {
            var tradeType = await TradeTypeOf(new SecurityTransaction
            {
                IsCasaCustomerTrade = true,
                BookingTransactionType = feType,
                TradeDirection = direction,
                CustomerTransactionType = customerType
            });

            Assert.Equal(expected, tradeType);
        }

        [Theory]
        [InlineData(BookingTransactionType.Buy, TradeDirection.Buy, "Buy")]
        [InlineData(BookingTransactionType.Sell, TradeDirection.Sell, "Sell")]
        public async Task NonCasaTrade_TradeType_Unchanged(
            BookingTransactionType type, TradeDirection direction, string expected)
        {
            // CustomerTransactionType deliberately disagrees — it must be ignored for non-CASA trades.
            var tradeType = await TradeTypeOf(new SecurityTransaction
            {
                IsCasaCustomerTrade = false,
                BookingTransactionType = type,
                TradeDirection = direction,
                CustomerTransactionType = type == BookingTransactionType.Buy ? BookingTransactionType.Sell : BookingTransactionType.Buy
            });

            Assert.Equal(expected, tradeType);
        }
    }
}
