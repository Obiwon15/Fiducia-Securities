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
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.BookingFeature;
using Xunit;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// Behavioural unit tests for the customer sub-account holdings endpoint
    /// (GET v1/CustomerPortfolio/subaccount/{id}/instruments → SecurityBookingService.GetSubAccountInstruments).
    ///
    /// Mirrors PortfolioOverviewCalculationsTests' approach: the real service logic runs
    /// end-to-end, only repository boundaries are mocked. Focused on the one thing this
    /// endpoint adds over GetSubPortfolioDetail: scoping bookings by SubAccountId instead
    /// of SubPortfolioId, and surfacing the SubAccount's own name/account-number header.
    /// </summary>
    public class SubAccountInstrumentsTests
    {
        private readonly Mock<IGenericRepository<SecurityBooking>> _bookingRepo = new();
        private readonly Mock<IGenericRepository<SubAccount>> _subAccountRepo = new();
        private readonly Mock<IGenericRepository<Product>> _productRepo = new();
        private readonly Mock<IGenericRepository<MarkToMarketInstrument>> _mtmRepo = new();
        private readonly Mock<IGenericRepository<SecurityTransaction>> _txnRepo = new();

        private readonly List<SecurityBooking> _bookings = new();
        private readonly List<SubAccount> _subAccounts = new();
        private readonly List<Product> _products = new();
        private readonly List<MarkToMarketInstrument> _mtmRecords = new();
        private readonly List<SecurityTransaction> _transactions = new();

        public SubAccountInstrumentsTests()
        {
            _bookingRepo
                .Setup(r => r.GetAllQueryable(
                    It.IsAny<Expression<Func<SecurityBooking, bool>>>(),
                    It.IsAny<Func<IQueryable<SecurityBooking>, IOrderedQueryable<SecurityBooking>>>(),
                    It.IsAny<Expression<Func<SecurityBooking, object>>[]>()))
                .ReturnsAsync(() => _bookings.AsQueryable());

            _subAccountRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<SubAccount, bool>>>()))
                .ReturnsAsync((Expression<Func<SubAccount, bool>> pred) =>
                    _subAccounts.AsQueryable().FirstOrDefault(pred));

            _productRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<Product, bool>>>()))
                .ReturnsAsync((Expression<Func<Product, bool>> pred) =>
                    _products.Where(pred.Compile()).ToList());

            _mtmRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<MarkToMarketInstrument, bool>>>()))
                .ReturnsAsync((Expression<Func<MarkToMarketInstrument, bool>> pred) =>
                    _mtmRecords.Where(pred.Compile()).ToList());

            _txnRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityTransaction, bool>>>()))
                .ReturnsAsync((Expression<Func<SecurityTransaction, bool>> pred) =>
                    _transactions.Where(pred.Compile()).ToList());
        }

        private SecurityBooking Booking(
            Guid subAccountId,
            Guid productId,
            BookingTransactionType type = BookingTransactionType.Buy,
            decimal faceValue = 0m,
            decimal bookValue = 0m,
            decimal consideration = 0m,
            decimal mtm = 0m,
            decimal accrued = 0m,
            SettlementStatus settlement = SettlementStatus.Settled,
            string securityName = "SEC",
            DateOnly? valueDate = null,
            DateOnly? maturityDate = null)
        {
            var b = new SecurityBooking
            {
                ProductId = productId,
                SubAccountId = subAccountId,
                SecurityName = securityName,
                BookingTransactionType = type,
                FaceValue = faceValue,
                BookValue = bookValue,
                Consideration = consideration,
                Mtm_Adjustment_Amount = mtm,
                AccruedInterest = accrued,
                SettlementStatus = settlement,
                ValueDate = valueDate ?? new DateOnly(2026, 6, 15),
                MaturityDate = maturityDate ?? new DateOnly(2030, 1, 1),
            };
            _bookings.Add(b);
            return b;
        }

        private SecurityBookingService BuildService() => new SecurityBookingService(
            _bookingRepo.Object,   // repo
            null!,                 // repoRequest
            null!,                 // activitylogService
            null!,                 // accountingEntry
            null!,                 // calculator
            _productRepo.Object,   // repoProduct
            null!,                 // bookingRequestService
            _txnRepo.Object,       // repoSecurityTransaction
            null!,                 // repoCouponSchedule
            null!,                 // repoCustomerPortfolio
            null!,                 // bondCalculationService
            null!,                 // discountCalculatorService
            null!,                 // env
            null!,                 // httpContextAccessor
            null!,                 // htppHelper
            null!,                 // loginService
            Mock.Of<ILogger<SecurityBookingService>>(),
            null!,                  // repoSubPortfolio
            _mtmRepo.Object,        // repoMtmInstrument
            null!,                  // repoGLMapping
            _subAccountRepo.Object);// repoSubAccount

        [Fact]
        public async Task Scopes_holdings_to_the_requested_sub_account_only()
        {
            var targetSubAccount = Guid.NewGuid();
            var otherSubAccount = Guid.NewGuid();
            var productId = Guid.NewGuid();

            _subAccounts.Add(new SubAccount { Id = targetSubAccount, Name = "Hope Holdings", AccountNumber = "9900886645", Currency = "NGN" });

            Booking(targetSubAccount, productId, faceValue: 10_000_000m, bookValue: 10_000_000m, consideration: 10_000_000m);
            Booking(otherSubAccount, Guid.NewGuid(), faceValue: 99_000_000m, bookValue: 99_000_000m, consideration: 99_000_000m);

            var service = BuildService();
            var result = await service.GetSubAccountInstruments(targetSubAccount, 1, 10, null, null, null, null!);

            Assert.NotNull(result?.Data);
            Assert.Equal(targetSubAccount, result.Data.SubAccountId);
            Assert.Equal("Hope Holdings", result.Data.SubAccountName);
            Assert.Equal("9900886645", result.Data.DefaultAccountNumber);
            Assert.Equal(1, result.Data.InstrumentsCount);
            Assert.Equal(10_000_000m, result.Data.TotalFaceValue);
        }

        [Fact]
        public async Task Groups_multiple_bookings_of_the_same_product_into_one_instrument_row()
        {
            var subAccountId = Guid.NewGuid();
            var productId = Guid.NewGuid();
            _subAccounts.Add(new SubAccount { Id = subAccountId, Name = "Grace Investments", AccountNumber = "4499150817", Currency = "NGN" });
            _products.Add(new Product { Id = productId, SecurityCode = "INSTR-CODE-001", ProductName = "FGN Bond 2030" });

            Booking(subAccountId, productId, faceValue: 5_000_000m, bookValue: 5_000_000m, consideration: 5_000_000m, settlement: SettlementStatus.Settled);
            Booking(subAccountId, productId, faceValue: 5_000_000m, bookValue: 5_000_000m, consideration: 5_000_000m, settlement: SettlementStatus.UnSettled);

            var service = BuildService();
            var result = await service.GetSubAccountInstruments(subAccountId, 1, 10, null, null, null, null!);

            Assert.Equal(1, result.Data.InstrumentsCount);
            var row = Assert.Single(result.Data.Instruments);
            Assert.Equal("INSTR-CODE-001", row.InstrumentCode);
            Assert.Equal(5_000_000m, row.FaceValue.Settled);
            Assert.Equal(5_000_000m, row.FaceValue.Unsettled);
            Assert.Equal(10_000_000m, row.FaceValue.Total);
        }

        [Fact]
        public async Task Throws_when_sub_account_does_not_exist()
        {
            var service = BuildService();
            await Assert.ThrowsAsync<System.ComponentModel.DataAnnotations.ValidationException>(
                () => service.GetSubAccountInstruments(Guid.NewGuid(), 1, 10, null, null, null, null!));
        }

        [Fact]
        public async Task Empty_sub_account_returns_zeroed_totals_not_an_error()
        {
            var subAccountId = Guid.NewGuid();
            _subAccounts.Add(new SubAccount { Id = subAccountId, Name = "Housing Funds", AccountNumber = "6964847695", Currency = "NGN" });

            var service = BuildService();
            var result = await service.GetSubAccountInstruments(subAccountId, 1, 10, null, null, null, null!);

            Assert.NotNull(result?.Data);
            Assert.Equal(0, result.Data.InstrumentsCount);
            Assert.Equal(0m, result.Data.TotalFaceValue);
            Assert.Empty(result.Data.Instruments);
        }
    }
}
