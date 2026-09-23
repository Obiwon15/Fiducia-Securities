using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using Moq;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature.Model;
using Xunit;
using ValidationException = System.ComponentModel.DataAnnotations.ValidationException;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// Unit tests for the Customer Portfolio overview composition (GetPortfolioOverview) and the
    /// sub-account + instrument scoped trade history (GetSubAccountInstrumentTradeHistory) — the
    /// endpoints backing the "Customer Portfolio" and "Trading History" Figma screens.
    /// </summary>
    public class CustomerPortfolioOverviewAndTradeHistoryTests
    {
        private readonly Mock<IGenericRepository<CustomerPortfolio>> _customerRepo = new();
        private readonly Mock<IGenericRepository<CustomerPortfolioRequest>> _repoRequest = new();
        private readonly Mock<IGenericRepository<SubAccount>> _repoSubAccount = new();
        private readonly Mock<IGenericRepository<SubAccountRequest>> _repoSubAccountRequest = new();
        private readonly Mock<IGenericRepository<SecurityTransaction>> _repoTx = new();
        private readonly Mock<IPortfolioActivityLogService> _log = new();

        private readonly List<CustomerPortfolio> _customers = new();
        private readonly List<SubAccount> _subAccounts = new();
        private readonly List<SubAccountRequest> _subAccountRequests = new();
        private readonly List<SecurityTransaction> _transactions = new();

        private readonly CustomerPortfolioService _service;

        public CustomerPortfolioOverviewAndTradeHistoryTests()
        {
            _service = new CustomerPortfolioService(_customerRepo.Object, _repoRequest.Object, _repoSubAccount.Object,
                _repoSubAccountRequest.Object, _repoTx.Object, _log.Object);

            _customerRepo.Setup(r => r.GetBy(It.IsAny<Expression<Func<CustomerPortfolio, bool>>>()))
                .ReturnsAsync((Expression<Func<CustomerPortfolio, bool>> pred) =>
                    _customers.AsQueryable().FirstOrDefault(pred));

            _customerRepo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>()))
                .ReturnsAsync((Guid id) => _customers.FirstOrDefault(c => c.Id == id));

            _repoSubAccount.Setup(r => r.GetAllQueryable(
                    It.IsAny<Expression<Func<SubAccount, bool>>>(),
                    It.IsAny<Func<IQueryable<SubAccount>, IOrderedQueryable<SubAccount>>>(),
                    It.IsAny<Expression<Func<SubAccount, object>>[]>()))
                .ReturnsAsync((Expression<Func<SubAccount, bool>> pred, object _, object __) =>
                    pred == null ? _subAccounts.AsQueryable() : _subAccounts.AsQueryable().Where(pred));

            _repoSubAccount.Setup(r => r.GetBy(It.IsAny<Expression<Func<SubAccount, bool>>>()))
                .ReturnsAsync((Expression<Func<SubAccount, bool>> pred) =>
                    _subAccounts.AsQueryable().FirstOrDefault(pred));

            _repoSubAccountRequest.Setup(r => r.GetAllQueryable(
                    It.IsAny<Expression<Func<SubAccountRequest, bool>>>(),
                    It.IsAny<Func<IQueryable<SubAccountRequest>, IOrderedQueryable<SubAccountRequest>>>(),
                    It.IsAny<Expression<Func<SubAccountRequest, object>>[]>()))
                .ReturnsAsync((Expression<Func<SubAccountRequest, bool>> pred, object _, object __) =>
                    pred == null ? _subAccountRequests.AsQueryable() : _subAccountRequests.AsQueryable().Where(pred));

            _repoTx.Setup(r => r.GetAllQueryable(
                    It.IsAny<Expression<Func<SecurityTransaction, bool>>>(),
                    It.IsAny<Func<IQueryable<SecurityTransaction>, IOrderedQueryable<SecurityTransaction>>>(),
                    It.IsAny<Expression<Func<SecurityTransaction, object>>[]>()))
                .ReturnsAsync((Expression<Func<SecurityTransaction, bool>> pred, object _, object __) =>
                    pred == null ? _transactions.AsQueryable() : _transactions.AsQueryable().Where(pred));
        }

        // ════════════════════════════════════════════════════════════════════
        // GetPortfolioOverview
        // ════════════════════════════════════════════════════════════════════

        [Fact]
        public async Task Composes_customer_header_total_holdings_and_paginated_subaccounts()
        {
            var customerId = Guid.NewGuid();
            _customers.Add(new CustomerPortfolio
            {
                Id = customerId,
                FirstName = "Musa",
                LastName = "Abdulazeez",
                CustomerId = "1000222456-1",
                AccountNumber = "9900886645"
            });

            var req1 = Guid.NewGuid();
            var req2 = Guid.NewGuid();
            _subAccountRequests.Add(new SubAccountRequest { CustomerPortfolioId = customerId, RequestId = req1, RequestStatus = RequestStatus.Approved });
            _subAccountRequests.Add(new SubAccountRequest { CustomerPortfolioId = customerId, RequestId = req2, RequestStatus = RequestStatus.InReview });

            _subAccounts.Add(new SubAccount { CustomerPortfolioId = customerId, RequestId = req1, Name = "Hope Holdings", AccountNumber = "9370760429", Amount = 25_000_000m });
            _subAccounts.Add(new SubAccount { CustomerPortfolioId = customerId, RequestId = req2, Name = "Pending Sub", AccountNumber = "1111111111", Amount = 999_000_000m });

            var result = await _service.GetPortfolioOverview(customerId, 1, 10, null);

            Assert.NotNull(result?.Data);
            Assert.Equal("Musa Abdulazeez", result.Data.CustomerName);
            Assert.Equal("9900886645", result.Data.DefaultAccountNumber);
            // Only the approved sub-account's Amount counts toward the aggregate total.
            Assert.Equal(25_000_000m, result.Data.TotalPortfolioHoldings);
            // But the table lists ALL sub-accounts regardless of approval status.
            Assert.Equal(2, result.Data.TotalSubAccountCount);
        }

        [Fact]
        public async Task Filters_subaccount_table_by_search()
        {
            var customerId = Guid.NewGuid();
            _customers.Add(new CustomerPortfolio { Id = customerId, FirstName = "A", LastName = "B", CustomerId = "C-1" });

            _subAccounts.Add(new SubAccount { CustomerPortfolioId = customerId, Name = "Grace Investments", Amount = 1m });
            _subAccounts.Add(new SubAccount { CustomerPortfolioId = customerId, Name = "Hope Holdings", Amount = 1m });

            var result = await _service.GetPortfolioOverview(customerId, 1, 10, "hope");

            Assert.Equal(1, result.Data.TotalSubAccountCount);
            Assert.Equal("Hope Holdings", result.Data.SubAccounts.Single().SubPortfolioName);
        }

        [Fact]
        public async Task Throws_when_customer_portfolio_not_found()
        {
            await Assert.ThrowsAsync<ValidationException>(
                () => _service.GetPortfolioOverview(Guid.NewGuid(), 1, 10, null));
        }

        // ════════════════════════════════════════════════════════════════════
        // GetSubAccountInstrumentTradeHistory
        // ════════════════════════════════════════════════════════════════════

        [Fact]
        public async Task Scopes_trade_history_to_subaccount_and_instrument()
        {
            var subAccountId = Guid.NewGuid();
            var otherSubAccountId = Guid.NewGuid();
            _subAccounts.Add(new SubAccount { Id = subAccountId, Name = "Hope Holdings" });

            _transactions.Add(new SecurityTransaction
            {
                SubAccountId = subAccountId.ToString(),
                SecurityCode = "INSTR-CODE-001",
                SecurityName = "FGN Bond 2030",
                BookingTransactionType = BookingTransactionType.Buy,
                Consideration = 10_000_000m,
                TransactionId = "TXN-1"
            });
            // Different instrument, same sub-account — must be excluded.
            _transactions.Add(new SecurityTransaction
            {
                SubAccountId = subAccountId.ToString(),
                SecurityCode = "INSTR-CODE-002",
                Consideration = 5_000_000m
            });
            // Same instrument, different sub-account — must be excluded.
            _transactions.Add(new SecurityTransaction
            {
                SubAccountId = otherSubAccountId.ToString(),
                SecurityCode = "INSTR-CODE-001",
                Consideration = 7_000_000m
            });

            var filter = new SubAccountInstrumentTradeHistoryFilter { Page = 1, Page_Size = 10 };
            var result = await _service.GetSubAccountInstrumentTradeHistory(subAccountId, "INSTR-CODE-001", filter);

            var row = Assert.Single(result.Results);
            Assert.Equal("Buy", row.TradeType);
            Assert.Equal(10_000_000m, row.TradeValue);
            Assert.Equal("FGN Bond 2030", row.SecurityName);
        }

        [Theory]
        // CASA trades: the customer's side (CustomerTransactionType), not the stored treasury side.
        [InlineData(true,  BookingTransactionType.Buy,  TradeDirection.Buy,  BookingTransactionType.Sell, "Sell")]
        [InlineData(true,  BookingTransactionType.Sell, TradeDirection.Sell, BookingTransactionType.Buy,  "Buy")]
        // Non-CASA trades: unchanged — CustomerTransactionType is ignored.
        [InlineData(false, BookingTransactionType.Buy,  TradeDirection.Buy,  BookingTransactionType.Sell, "Buy")]
        [InlineData(false, BookingTransactionType.Sell, TradeDirection.Sell, BookingTransactionType.Buy,  "Sell")]
        public async Task Trade_history_TradeType_uses_customer_side_for_casa_trades_only(
            bool isCasa, BookingTransactionType type, TradeDirection direction,
            BookingTransactionType customerType, string expected)
        {
            var subAccountId = Guid.NewGuid();
            _subAccounts.Add(new SubAccount { Id = subAccountId, Name = "Hope Holdings" });
            _transactions.Add(new SecurityTransaction
            {
                SubAccountId = subAccountId.ToString(),
                SecurityCode = "INSTR-CODE-001",
                IsCasaCustomerTrade = isCasa,
                BookingTransactionType = type,
                TradeDirection = direction,
                CustomerTransactionType = customerType
            });

            var filter = new SubAccountInstrumentTradeHistoryFilter { Page = 1, Page_Size = 10 };
            var result = await _service.GetSubAccountInstrumentTradeHistory(subAccountId, "INSTR-CODE-001", filter);

            Assert.Equal(expected, Assert.Single(result.Results).TradeType);
        }

        [Theory]
        // CASA trades: the customer's side (CustomerTransactionType), not the stored treasury side.
        [InlineData(true,  BookingTransactionType.Buy,  TradeDirection.Buy,  BookingTransactionType.Sell, "Sell")]
        [InlineData(true,  BookingTransactionType.Sell, TradeDirection.Sell, BookingTransactionType.Buy,  "Buy")]
        // Non-CASA trades: unchanged — CustomerTransactionType is ignored.
        [InlineData(false, BookingTransactionType.Buy,  TradeDirection.Buy,  BookingTransactionType.Sell, "Buy")]
        [InlineData(false, BookingTransactionType.Sell, TradeDirection.Sell, BookingTransactionType.Buy,  "Sell")]
        public async Task Portfolio_trade_history_TradeType_uses_customer_side_for_casa_trades_only(
            bool isCasa, BookingTransactionType type, TradeDirection direction,
            BookingTransactionType customerType, string expected)
        {
            var portfolioId = Guid.NewGuid();
            _customers.Add(new CustomerPortfolio { Id = portfolioId, FirstName = "A", LastName = "B", CustomerId = "C-1" });
            _transactions.Add(new SecurityTransaction
            {
                CustomerPortfolioId = portfolioId.ToString(),
                IsCasaCustomerTrade = isCasa,
                BookingTransactionType = type,
                TradeDirection = direction,
                CustomerTransactionType = customerType
            });

            var filter = new CustomerPortfolioTradeHistoryFilter { Page = 1, Page_Size = 10 };
            var result = await _service.GetTradeHistory(portfolioId, filter);

            Assert.Equal(expected, Assert.Single(result.Results).TradeType);
        }

        [Fact]
        public async Task Throws_when_subaccount_not_found()
        {
            var filter = new SubAccountInstrumentTradeHistoryFilter { Page = 1, Page_Size = 10 };
            await Assert.ThrowsAsync<ValidationException>(
                () => _service.GetSubAccountInstrumentTradeHistory(Guid.NewGuid(), "INSTR-CODE-001", filter));
        }
    }
}
