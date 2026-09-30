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
    /// After the refactor the method sources all instrument data from SecurityTransaction
    /// (filtered by SubAccountId as string) instead of SecurityBooking. Tests seed
    /// _transactions accordingly; _bookings is retained in the fixture but left empty
    /// for these tests since it is no longer read by the method under test.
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

        // ── helpers ────────────────────────────────────────────────────────────

        private SecurityTransaction Txn(
            Guid subAccountId,
            string securityCode,
            BookingTransactionType type = BookingTransactionType.Buy,
            decimal faceValue = 0m,
            decimal bookValue = 0m,
            decimal consideration = 0m,
            decimal accrued = 0m,
            SettlementStatus settlement = SettlementStatus.Settled,
            string securityName = "SEC",
            DateOnly? valueDate = null,
            bool isCasaCustomerTrade = false,
            BookingTransactionType? customerTransactionType = null,
            TradeDirection? tradeDirection = null)
        {
            var t = new SecurityTransaction
            {
                SubAccountId            = subAccountId.ToString(),
                SecurityCode            = securityCode,
                SecurityName            = securityName,
                BookingTransactionType  = type,
                FaceValue               = faceValue,
                BookValue               = bookValue,
                Consideration           = consideration,
                AccruedInterest         = accrued,
                SettlementStatus        = settlement,
                ValueDate               = valueDate ?? new DateOnly(2026, 6, 15),
                IsCasaCustomerTrade     = isCasaCustomerTrade,
                CustomerTransactionType = customerTransactionType,
                TradeDirection          = tradeDirection ?? (type == BookingTransactionType.Buy ? TradeDirection.Buy : TradeDirection.Sell),
            };
            _transactions.Add(t);
            return t;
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
            _subAccountRepo.Object, // repoSubAccount
            null!);                 // repoValuationEod

        // ── tests ─────────────────────────────────────────────────────────────

        [Fact]
        public async Task Scopes_holdings_to_the_requested_sub_account_only()
        {
            var targetSubAccount = Guid.NewGuid();
            var otherSubAccount  = Guid.NewGuid();

            _subAccounts.Add(new SubAccount { Id = targetSubAccount, Name = "Hope Holdings", AccountNumber = "9900886645", Currency = "NGN" });

            Txn(targetSubAccount, "INSTR-001", faceValue: 10_000_000m, bookValue: 10_000_000m, consideration: 10_000_000m);
            Txn(otherSubAccount,  "INSTR-002", faceValue: 99_000_000m, bookValue: 99_000_000m, consideration: 99_000_000m);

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
        public async Task Groups_multiple_transactions_of_the_same_instrument_into_one_row()
        {
            var subAccountId = Guid.NewGuid();
            _subAccounts.Add(new SubAccount { Id = subAccountId, Name = "Grace Investments", AccountNumber = "4499150817", Currency = "NGN" });
            _products.Add(new Product { SecurityCode = "INSTR-CODE-001", ProductName = "FGN Bond 2030" });

            Txn(subAccountId, "INSTR-CODE-001", faceValue: 5_000_000m, bookValue: 5_000_000m, consideration: 5_000_000m, settlement: SettlementStatus.Settled);
            Txn(subAccountId, "INSTR-CODE-001", faceValue: 5_000_000m, bookValue: 5_000_000m, consideration: 5_000_000m, settlement: SettlementStatus.UnSettled);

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
        public async Task Duplicate_product_rows_for_the_same_security_code_do_not_throw()
        {
            // SecurityCode is indexed but not unique — a bad data entry (or duplicate upload) can
            // leave two Product rows with the same code. Building the SecurityCode -> Product
            // lookup must not crash with "An item with the same key has already been added."
            var subAccountId = Guid.NewGuid();
            _subAccounts.Add(new SubAccount { Id = subAccountId, Name = "Duplicate Test", AccountNumber = "1111111111", Currency = "NGN" });
            _products.Add(new Product { SecurityCode = "FGN-BONDS-08-06-2029", ProductName = "Stale duplicate", State = ProductState.Inactive, Updated_At = DateTime.UtcNow.AddDays(-30) });
            _products.Add(new Product { SecurityCode = "FGN-BONDS-08-06-2029", ProductName = "Correct active product", State = ProductState.Active, Updated_At = DateTime.UtcNow });

            Txn(subAccountId, "FGN-BONDS-08-06-2029", faceValue: 1_000_000m, bookValue: 1_000_000m, consideration: 1_000_000m);

            var service = BuildService();
            var result = await service.GetSubAccountInstruments(subAccountId, 1, 10, null, null, null, null!);

            var row = Assert.Single(result.Data.Instruments);
            Assert.Equal("Correct active product", row.InstrumentName);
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

        [Fact]
        public async Task CasaTrade_ClassifiesByCustomerSide_NotTreasurySide()
        {
            // A CASA customer trade stores the TREASURY's side on BookingTransactionType/TradeDirection
            // (an FE Buy is the treasury buying FROM the customer). This is the customer's own sub-account
            // view, so a customer Buy — persisted as BookingTransactionType/TradeDirection = Sell, with
            // CustomerTransactionType = Buy — must still increase this sub-account's position, not
            // decrease it. Before the fix this transaction matched sellTxns' OR-condition
            // (BookingTransactionType == Sell) and contributed -10,000,000 to TotalFaceValue instead of
            // +10,000,000.
            var subAccountId = Guid.NewGuid();
            _subAccounts.Add(new SubAccount { Id = subAccountId, Name = "Hope Holdings", AccountNumber = "9900886645", Currency = "NGN" });

            Txn(subAccountId, "INSTR-001",
                type: BookingTransactionType.Sell,               // treasury's side
                faceValue: 10_000_000m, bookValue: 10_000_000m, consideration: 10_000_000m,
                isCasaCustomerTrade: true,
                customerTransactionType: BookingTransactionType.Buy); // customer's side

            var service = BuildService();
            var result = await service.GetSubAccountInstruments(subAccountId, 1, 10, null, null, null, null!);

            Assert.Equal(10_000_000m, result.Data.TotalFaceValue);
        }

        [Fact]
        public async Task NonCasaTrade_StillClassifiesByBookingTransactionTypeAndTradeDirection()
        {
            // CustomerTransactionType deliberately disagrees — it must be ignored for non-CASA trades.
            var subAccountId = Guid.NewGuid();
            _subAccounts.Add(new SubAccount { Id = subAccountId, Name = "Hope Holdings", AccountNumber = "9900886645", Currency = "NGN" });

            Txn(subAccountId, "INSTR-001",
                type: BookingTransactionType.Buy,
                faceValue: 10_000_000m, bookValue: 10_000_000m, consideration: 10_000_000m,
                isCasaCustomerTrade: false,
                customerTransactionType: BookingTransactionType.Sell);

            var service = BuildService();
            var result = await service.GetSubAccountInstruments(subAccountId, 1, 10, null, null, null, null!);

            Assert.Equal(10_000_000m, result.Data.TotalFaceValue);
        }

        // ── Instrument ROWS use the customer's side too (same rule as the header) ─────────────

        private Guid NewSubAccount()
        {
            var id = Guid.NewGuid();
            _subAccounts.Add(new SubAccount { Id = id, Name = "JOHNNY V2", AccountNumber = "0098978716", Currency = "NGN" });
            return id;
        }

        // A CASA customer BUY: the FE entered Sell (treasury side), CustomerTransactionType = Buy.
        private SecurityTransaction CasaCustomerBuy(Guid subAccountId, string code, decimal face, decimal book,
            SettlementStatus settlement = SettlementStatus.Settled)
            => Txn(subAccountId, code, type: BookingTransactionType.Sell, faceValue: face, bookValue: book,
                consideration: book, settlement: settlement,
                isCasaCustomerTrade: true, customerTransactionType: BookingTransactionType.Buy);

        [Fact]
        public async Task CasaCustomerBuy_InstrumentRow_IsPositive_NotTreasurySide()
        {
            // Reported response: Access Bank 2030 row showed face −5,000,000 / book −5,500,000 while the
            // header showed +. The row must be the customer's position: +5,000,000 / +5,500,000.
            var subAccountId = NewSubAccount();
            CasaCustomerBuy(subAccountId, "CORPORATEBOND-09052030-00000104", face: 5_000_000m, book: 5_500_000m);

            var result = await BuildService().GetSubAccountInstruments(subAccountId, 1, 10, null, null, null, null!);

            var row = Assert.Single(result.Data.Instruments);
            Assert.Equal(5_000_000m, row.FaceValue.Settled);
            Assert.Equal(0m, row.FaceValue.Unsettled);
            Assert.Equal(5_000_000m, row.FaceValue.Total);
            Assert.Equal(5_500_000m, row.BookValue.Settled);
            Assert.Equal(5_500_000m, row.BookValue.Total);
            Assert.Equal(5_500_000m, row.MarketValue.Total);
            Assert.Equal(110m, row.WeightedAverageCost);   // was 0 while the row's face was negative
        }

        [Fact]
        public async Task CasaCustomerBuys_HeaderTotals_EqualSumOfInstrumentRows()
        {
            // The two instruments from the reported response.
            var subAccountId = NewSubAccount();
            CasaCustomerBuy(subAccountId, "CORPORATEBOND-09052030-00000104", face: 5_000_000m, book: 5_500_000m);
            CasaCustomerBuy(subAccountId, "FGNBONDS-12312028-00000107", face: 100_000m, book: 100_000m);

            var result = await BuildService().GetSubAccountInstruments(subAccountId, 1, 10, null, null, null, null!);

            Assert.All(result.Data.Instruments, r => Assert.True(r.FaceValue.Total > 0m));
            Assert.Equal(5_100_000m, result.Data.TotalFaceValue);
            Assert.Equal(5_600_000m, result.Data.TotalBookValue);
            Assert.Equal(result.Data.TotalFaceValue, result.Data.Instruments.Sum(r => r.FaceValue.Total));
            Assert.Equal(result.Data.TotalBookValue, result.Data.Instruments.Sum(r => r.BookValue.Total));
            Assert.Equal(result.Data.SettledFaceValue, result.Data.Instruments.Sum(r => r.FaceValue.Settled));
        }

        [Fact]
        public async Task CasaCustomerSell_ReducesTheInstrumentRow()
        {
            // Customer buys 5M then sells 2M. The sell is stored as the treasury's Buy with
            // CustomerTransactionType = Sell, so it must reduce the row to 3M, not add to it.
            var subAccountId = NewSubAccount();
            CasaCustomerBuy(subAccountId, "INSTR-001", face: 5_000_000m, book: 5_000_000m);
            Txn(subAccountId, "INSTR-001", type: BookingTransactionType.Buy, faceValue: 2_000_000m, bookValue: 2_000_000m,
                consideration: 2_000_000m, isCasaCustomerTrade: true, customerTransactionType: BookingTransactionType.Sell);

            var result = await BuildService().GetSubAccountInstruments(subAccountId, 1, 10, null, null, null, null!);

            var row = Assert.Single(result.Data.Instruments);
            Assert.Equal(3_000_000m, row.FaceValue.Total);
            Assert.Equal(3_000_000m, row.BookValue.Total);
            Assert.Equal(3_000_000m, result.Data.TotalFaceValue);
        }

        [Fact]
        public async Task CasaCustomerBuy_Unsettled_ShowsPositiveUnsettledOnTheRow()
        {
            var subAccountId = NewSubAccount();
            CasaCustomerBuy(subAccountId, "INSTR-001", face: 1_000_000m, book: 1_000_000m, settlement: SettlementStatus.UnSettled);

            var result = await BuildService().GetSubAccountInstruments(subAccountId, 1, 10, null, null, null, null!);

            var row = Assert.Single(result.Data.Instruments);
            Assert.Equal(0m, row.FaceValue.Settled);
            Assert.Equal(1_000_000m, row.FaceValue.Unsettled);
            Assert.Equal(1_000_000m, row.FaceValue.Total);
            Assert.Equal(result.Data.UnsettledFaceValue, row.FaceValue.Unsettled);
        }

        [Fact]
        public async Task NonCasaTrade_InstrumentRow_Unchanged_IgnoresCustomerTransactionType()
        {
            var subAccountId = NewSubAccount();
            Txn(subAccountId, "INSTR-001", type: BookingTransactionType.Buy, faceValue: 4_000_000m, bookValue: 4_000_000m,
                consideration: 4_000_000m, isCasaCustomerTrade: false, customerTransactionType: BookingTransactionType.Sell);

            var result = await BuildService().GetSubAccountInstruments(subAccountId, 1, 10, null, null, null, null!);

            var row = Assert.Single(result.Data.Instruments);
            Assert.Equal(4_000_000m, row.FaceValue.Total);
            Assert.Equal(4_000_000m, result.Data.TotalFaceValue);
        }
    }
}
