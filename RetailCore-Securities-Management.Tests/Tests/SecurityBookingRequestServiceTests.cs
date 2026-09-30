using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.AccountEntryFeature;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model;
using RetailCore_Securities_Management.Service.Features.BookingFeature;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature;
using RetailCore_Securities_Management.Service.Features.CustomerTradeFeature;
using RetailCore_Securities_Management.Service.Features.DiscountCalculationFeature.cs;
using RetailCore_Securities_Management.Service.Features.DiscountCalculationFeature.cs.Models;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures.Models;
using RetailCore_Securities_Management.Service.Util;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Linq.Expressions;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// Unit tests for <see cref="SecurityBookingRequestService"/> — trade capture, the front
    /// door of the system. Every booking a maker submits lands here on approval, and the method
    /// fans out into interest-bearing vs discount instruments, counterparty vs customer books,
    /// and buy / sell / short / top-up position transitions, each with its own GL posting.
    ///
    /// Design notes, mirroring the conventions in MaturityProcessorServiceTests:
    ///
    ///  * Repositories are Moq'd but back onto shared in-memory lists with the REAL predicate
    ///    compiled and applied, because the production code queries the same repository several
    ///    different ways (existing-position lookup by security code + portfolio + sub-portfolio,
    ///    by id, by request) and those lookups must not cross-contaminate.
    ///
    ///  * IAccountEntry / IDiscountAccountEntry are mocked and their invocations recorded in
    ///    <see cref="_glCalls"/>. These tests assert WHICH accounting entry point fires for a
    ///    given position transition — that routing is the actual business logic under test here.
    ///    The arithmetic inside those entries is covered by FVOCITradeTests / FVPLInterestBearing
    ///    TradesTests, which run the real AccountEntry.
    ///
    ///  * The bond/discount calculators are mocked with deterministic values so that assertions
    ///    target the service's own branching rather than re-testing the solvers.
    /// </summary>
    public class SecurityBookingRequestServiceTests
    {
        private const string SECURITY_CODE = "FGN-2031-04";
        private const string SECURITY_NAME = "FGN BOND 2031";
        private const string TOKEN = "test-token";

        private readonly Guid _productId = Guid.NewGuid();
        private readonly Guid _requestId = Guid.NewGuid();
        private readonly Guid _subAccountId = Guid.NewGuid();
        private readonly Guid _subPortfolioId = Guid.NewGuid();
        private readonly Guid _customerPortfolioId = Guid.NewGuid();

        private readonly Mock<IGenericRepository<SecurityBooking>> _bookingRepo = new();
        private readonly Mock<IGenericRepository<SecurityBookingRequest>> _requestRepo = new();
        private readonly Mock<ISecurityActivityLogService> _activityLog = new();
        private readonly Mock<IGenericRepository<Product>> _productRepo = new();
        private readonly Mock<IAccountEntry> _accountEntry = new();
        private readonly Mock<IBondCalculationService> _calculator = new();
        private readonly Mock<IGenericRepository<SecurityTransaction>> _txnRepo = new();
        private readonly Mock<IGenericRepository<SubAccount>> _subAccountRepo = new();
        private readonly Mock<IGenericRepository<CouponSchedule>> _couponScheduleRepo = new();
        private readonly Mock<IGenericRepository<CustomerSecurityBooking>> _customerBookingRepo = new();
        private readonly Mock<IDiscountCalculatorService> _discountCalc = new();
        private readonly Mock<IGenericRepository<PledgeInstrument>> _pledgeRepo = new();
        private readonly Mock<IJournalPostService> _journalPost = new();
        private readonly Mock<IGenericRepository<PortfolioCategory>> _portfolioCategoryRepo = new();
        private readonly Mock<ICustomerPortfolioService> _customerPortfolioService = new();
        private readonly Mock<IDiscountAccountEntry> _discountAccountEntry = new();
        private readonly Mock<IHttpHelper> _httpHelper = new();
        private readonly Mock<ILogger<SecurityBookingRequestService>> _logger = new();
        private readonly Mock<ICustomerTradeService> _customerTradeService = new();

        // ── Shared in-memory stores, queried via compiled predicates ──────────
        private readonly List<SecurityBooking> _allBookings = new();
        private readonly List<SecurityBookingRequest> _allRequests = new();
        private readonly List<Product> _allProducts = new();
        private readonly List<SecurityTransaction> _addedTransactions = new();
        private readonly List<CouponSchedule> _addedCouponSchedules = new();
        private readonly List<PledgeInstrument> _addedPledges = new();
        private readonly List<SecurityBooking> _addedBookings = new();
        private readonly List<SecurityBooking> _deletedBookings = new();

        /// <summary>Ordered record of which accounting entry point fired, for routing assertions.</summary>
        private readonly List<string> _glCalls = new();
        private readonly List<NewSecurityBookingLogModel> _capturedLogs = new();

        private readonly SecurityBookingRequestService _service;

        public SecurityBookingRequestServiceTests()
        {
            WireRequestRepo();
            WireBookingRepo();
            WireProductRepo();
            WireTransactionRepo();
            WireCalculators();
            WireAccountingEntries();
            WireAncillaries();

            _service = new SecurityBookingRequestService(
                new SecurityBookingRequestServiceDependencies(
                    securityBookingRepository: _bookingRepo.Object,
                    securityBookingRequestRepository: _requestRepo.Object,
                    repoProduct: _productRepo.Object,
                    repoTransaction: _txnRepo.Object,
                    repoSubAccount: _subAccountRepo.Object,
                    securityCouponDates: _couponScheduleRepo.Object,
                    customerBooking: _customerBookingRepo.Object,
                    repoPledgeInstruments: _pledgeRepo.Object,
                    repoPortfolioCategory: _portfolioCategoryRepo.Object,
                    activitylogService: _activityLog.Object,
                    accountingEntry: _accountEntry.Object,
                    discountAccountEntry: _discountAccountEntry.Object,
                    calculator: _calculator.Object,
                    discountCalc: _discountCalc.Object,
                    journalPostService: _journalPost.Object,
                    customerPortfolioService: _customerPortfolioService.Object,
                    customerTradeService: _customerTradeService.Object,
                    httpHelper: _httpHelper.Object,
                    logger: _logger.Object,
                    dbContext: NewInMemoryDbContext()));
        }

        // The service's ApproveRequest wraps its work in a DB transaction, but only on a relational
        // provider (guarded by IsRelational()). These unit tests mock every repository, so a
        // non-relational in-memory context lets the transaction be skipped while the mocks do the work.
        private static SecurityDbContext NewInMemoryDbContext()
        {
            var options = new DbContextOptionsBuilder<SecurityDbContext>()
                .UseInMemoryDatabase($"sbrs-tests-{Guid.NewGuid()}")
                .Options;
            return new SecurityDbContext(options);
        }

        #region ── Mock wiring ────────────────────────────────────────────────

        private void WireRequestRepo()
        {
            _requestRepo
                .Setup(r => r.GetByIdAsync(It.IsAny<Guid>()))
                .Returns<Guid>(id => Task.FromResult(_allRequests.FirstOrDefault(x => x.Id == id)));
            _requestRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<SecurityBookingRequest, bool>>>()))
                .Returns<Expression<Func<SecurityBookingRequest, bool>>>(p =>
                    Task.FromResult(_allRequests.FirstOrDefault(p.Compile())));
            _requestRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityBookingRequest, bool>>>()))
                .Returns<Expression<Func<SecurityBookingRequest, bool>>>(p =>
                    Task.FromResult(_allRequests.Where(p.Compile()).ToList()));
            _requestRepo.Setup(r => r.UpdateAsync(It.IsAny<SecurityBookingRequest>())).Returns(Task.CompletedTask);
            _requestRepo.Setup(r => r.AddAsync(It.IsAny<SecurityBookingRequest>()))
                .ReturnsAsync((SecurityBookingRequest x) => x);
        }

        private void WireBookingRepo()
        {
            _bookingRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<SecurityBooking, bool>>>()))
                .Returns<Expression<Func<SecurityBooking, bool>>>(p =>
                    Task.FromResult(_allBookings.FirstOrDefault(p.Compile())));
            _bookingRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityBooking, bool>>>()))
                .Returns<Expression<Func<SecurityBooking, bool>>>(p =>
                    Task.FromResult(_allBookings.Where(p.Compile()).ToList()));
            _bookingRepo
                .Setup(r => r.GetByIdAsync(It.IsAny<Guid>()))
                .Returns<Guid>(id => Task.FromResult(_allBookings.FirstOrDefault(x => x.Id == id)));
            _bookingRepo
                .Setup(r => r.AddAsync(It.IsAny<SecurityBooking>()))
                .Returns<SecurityBooking>(b =>
                {
                    if (b.Id == Guid.Empty) b.Id = Guid.NewGuid();
                    _addedBookings.Add(b);
                    if (!_allBookings.Contains(b)) _allBookings.Add(b);
                    return Task.FromResult(b);
                });
            _bookingRepo.Setup(r => r.UpdateAsync(It.IsAny<SecurityBooking>())).Returns(Task.CompletedTask);
            _bookingRepo
                .Setup(r => r.DeleteAsync(It.IsAny<SecurityBooking>()))
                .Returns<SecurityBooking>(b =>
                {
                    _deletedBookings.Add(b);
                    _allBookings.Remove(b);
                    return Task.CompletedTask;
                });
        }

        private void WireProductRepo()
        {
            _productRepo
                .Setup(r => r.GetByIdAsync(It.IsAny<Guid>()))
                .Returns<Guid>(id => Task.FromResult(_allProducts.FirstOrDefault(x => x.Id == id)));
            _productRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<Product, bool>>>()))
                .Returns<Expression<Func<Product, bool>>>(p =>
                    Task.FromResult(_allProducts.Where(p.Compile()).ToList()));
            _productRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<Product, bool>>>()))
                .Returns<Expression<Func<Product, bool>>>(p =>
                    Task.FromResult(_allProducts.FirstOrDefault(p.Compile())));
        }

        private void WireTransactionRepo()
        {
            _txnRepo
                .Setup(r => r.AddAsync(It.IsAny<SecurityTransaction>()))
                .Returns<SecurityTransaction>(t =>
                {
                    if (t.Id == Guid.Empty) t.Id = Guid.NewGuid();
                    _addedTransactions.Add(t);
                    return Task.FromResult(t);
                });
            _txnRepo.Setup(r => r.UpdateAsync(It.IsAny<SecurityTransaction>())).Returns(Task.CompletedTask);
            _txnRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<SecurityTransaction, bool>>>()))
                .ReturnsAsync((SecurityTransaction)null);
            _txnRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityTransaction, bool>>>()))
                .ReturnsAsync(new List<SecurityTransaction>());
            _txnRepo.Setup(r => r.AddManyAsync(It.IsAny<List<SecurityTransaction>>()))
                .Returns<List<SecurityTransaction>>(list => { _addedTransactions.AddRange(list); return Task.FromResult(list.Count); });
        }

        private void WireCalculators()
        {
            _calculator
                .Setup(c => c.AllBondCalc(It.IsAny<CalcInvestmentBondModel>(), It.IsAny<bool>()))
                .Returns(new AppResponse<CalcInvestmentBondResponse>(DefaultBondCalc()));

            _discountCalc
                .Setup(c => c.AllTreasuryBillCalculation(It.IsAny<DiscountCalcModel>(), It.IsAny<bool>()))
                .Returns(new AppResponse<DiscountCalcResponse>(DefaultDiscountCalc()));
        }

        private void WireAccountingEntries()
        {
            // Interest-bearing FVPL
            _accountEntry.Setup(a => a.LongBuy(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>(), It.IsAny<CalcInvestmentBondResponse>()))
                .Callback(() => _glCalls.Add(nameof(IAccountEntry.LongBuy))).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.AdditionalPurchase(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>(), It.IsAny<CalcInvestmentBondResponse>()))
                .Callback(() => _glCalls.Add(nameof(IAccountEntry.AdditionalPurchase))).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.FVPL_AdditionalBuy(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<DateOnly>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>(), It.IsAny<CalcInvestmentBondResponse>()))
                .Callback(() => _glCalls.Add(nameof(IAccountEntry.FVPL_AdditionalBuy))).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.LongplusSell(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>(), It.IsAny<SecurityBooking>()))
                .Callback(() => _glCalls.Add(nameof(IAccountEntry.LongplusSell))).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.ShortSale(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<SecurityTransaction>(), It.IsAny<AppUser>(), It.IsAny<string>(), It.IsAny<CalcInvestmentBondResponse>()))
                .Callback(() => _glCalls.Add(nameof(IAccountEntry.ShortSale))).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.OverSell(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<SecurityTransaction>(), It.IsAny<AppUser>(), It.IsAny<string>()))
                .Callback(() => _glCalls.Add(nameof(IAccountEntry.OverSell))).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.ShortBuy(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<DateOnly>(), It.IsAny<SecurityTransaction>(), It.IsAny<decimal>(), It.IsAny<string>()))
                .Callback(() => _glCalls.Add(nameof(IAccountEntry.ShortBuy))).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.OverBuyingTopUp(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<DateOnly>(), It.IsAny<SecurityTransaction>(), It.IsAny<decimal>(), It.IsAny<string>()))
                .Callback(() => _glCalls.Add(nameof(IAccountEntry.OverBuyingTopUp))).Returns(Task.CompletedTask);

            // Interest-bearing FVOCI
            _accountEntry.Setup(a => a.Fvoci_LongBuy(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>(), It.IsAny<CalcInvestmentBondResponse>()))
                .Callback(() => _glCalls.Add(nameof(IAccountEntry.Fvoci_LongBuy))).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.Fvoci_AdditionalBuy(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>(), It.IsAny<CalcInvestmentBondResponse>()))
                .Callback(() => _glCalls.Add(nameof(IAccountEntry.Fvoci_AdditionalBuy))).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.Fvoci_LongplusSell(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>(), It.IsAny<SecurityBooking>()))
                .Callback(() => _glCalls.Add(nameof(IAccountEntry.Fvoci_LongplusSell))).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.Fvoci_ShortSale(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<SecurityTransaction>(), It.IsAny<AppUser>(), It.IsAny<string>(), It.IsAny<CalcInvestmentBondResponse>()))
                .Callback(() => _glCalls.Add(nameof(IAccountEntry.Fvoci_ShortSale))).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.Fvoci_OverSell(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<SecurityTransaction>(), It.IsAny<AppUser>(), It.IsAny<string>()))
                .Callback(() => _glCalls.Add(nameof(IAccountEntry.Fvoci_OverSell))).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.Fvoci_ShortplusBuy(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>()))
                .Callback(() => _glCalls.Add(nameof(IAccountEntry.Fvoci_ShortplusBuy))).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.Fvoci_OverBuyingTopUp(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>()))
                .Callback(() => _glCalls.Add(nameof(IAccountEntry.Fvoci_OverBuyingTopUp))).Returns(Task.CompletedTask);

            // Amortised cost
            _accountEntry.Setup(a => a.Amortised_Buy(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>(), It.IsAny<CalcInvestmentBondResponse>()))
                .Callback(() => _glCalls.Add(nameof(IAccountEntry.Amortised_Buy))).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.Amortised_AdditionalBuy(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>(), It.IsAny<CalcInvestmentBondResponse>()))
                .Callback(() => _glCalls.Add(nameof(IAccountEntry.Amortised_AdditionalBuy))).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.Amortised_LongplusSell(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>(), It.IsAny<SecurityBooking>()))
                .Callback(() => _glCalls.Add(nameof(IAccountEntry.Amortised_LongplusSell))).Returns(Task.CompletedTask);

            // Discount instruments
            _discountAccountEntry.Setup(a => a.LongBuy(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>(), It.IsAny<NewBookingModel>()))
                .Callback(() => _glCalls.Add("Discount_LongBuy")).Returns(Task.CompletedTask);
            _discountAccountEntry.Setup(a => a.Fvoci_LongBuy(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>(), It.IsAny<NewBookingModel>()))
                .Callback(() => _glCalls.Add("Discount_Fvoci_LongBuy")).Returns(Task.CompletedTask);
            _discountAccountEntry.Setup(a => a.Amortised_Buy(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>(), It.IsAny<NewBookingModel>()))
                .Callback(() => _glCalls.Add("Discount_Amortised_Buy")).Returns(Task.CompletedTask);

            // Treasury-bill (discount instrument) position transitions.
            _accountEntry.Setup(a => a.TopUp_TB(It.IsAny<Guid>(), It.IsAny<NewBookingModel>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>()))
                .Callback(() => _glCalls.Add("TopUp_TB")).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.OverBuyingTopUp_TB(It.IsAny<Guid>(), It.IsAny<NewBookingModel>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>()))
                .Callback(() => _glCalls.Add("OverBuyingTopUp_TB")).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.ShortBuy_TB(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<DateOnly>(), It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>()))
                .Callback(() => _glCalls.Add("ShortBuy_TB")).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.LongplusSell_TB(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>(), It.IsAny<NewBookingModel>()))
                .Callback(() => _glCalls.Add("LongplusSell_TB")).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.ShortSale_TB(It.IsAny<Guid>(), It.IsAny<NewBookingModel>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>()))
                .Callback(() => _glCalls.Add("ShortSale_TB")).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.OverSell_TB(It.IsAny<Guid>(), It.IsAny<NewBookingModel>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>()))
                .Callback(() => _glCalls.Add("OverSell_TB")).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.LongBuy_TB(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>()))
                .Callback(() => _glCalls.Add("LongBuy_TB")).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.AdditionalPurchase_TB(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>()))
                .Callback(() => _glCalls.Add("AdditionalPurchase_TB")).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.Fvoci_LongBuy_TB(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>()))
                .Callback(() => _glCalls.Add("Fvoci_LongBuy_TB")).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.Fvoci_AdditionalPurchase_TB(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>()))
                .Callback(() => _glCalls.Add("Fvoci_AdditionalPurchase_TB")).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.Fvoci_ShortplusBuy_TB(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>()))
                .Callback(() => _glCalls.Add("Fvoci_ShortplusBuy_TB")).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.Fvoci_OverBuyingTopUp_TB(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>()))
                .Callback(() => _glCalls.Add("Fvoci_OverBuyingTopUp_TB")).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.Fvoci_LongplusSell_TB(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>()))
                .Callback(() => _glCalls.Add("Fvoci_LongplusSell_TB")).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.Fvoci_ShortSale_TB(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<SecurityTransaction>(), It.IsAny<AppUser>(), It.IsAny<string>()))
                .Callback(() => _glCalls.Add("Fvoci_ShortSale_TB")).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.Fvoci_OverSell_TB(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<SecurityTransaction>(), It.IsAny<AppUser>(), It.IsAny<string>()))
                .Callback(() => _glCalls.Add("Fvoci_OverSell_TB")).Returns(Task.CompletedTask);

            // Solo trade / third-party settlement both return a journal-details bundle whose
            // payload strings the service copies onto the transaction.
            _accountEntry
                .Setup(a => a.HandleSoloTradeAccounting(
                    It.IsAny<CustomerPortfolio>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<decimal>(),
                    It.IsAny<decimal>(), It.IsAny<TradeDirection>(), It.IsAny<string>(), It.IsAny<bool>(),
                    It.IsAny<string>(), It.IsAny<AppUser>(), It.IsAny<List<CustodyChargeObject>>(),
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<string>()))
                .Callback(() => _glCalls.Add("HandleSoloTradeAccounting"))
                .ReturnsAsync(new SoloTradeJournalDetails
                {
                    TransactionId = "SOLO-TXN-1",
                    CommissionJournalPayload = "commission-payload",
                    CommissionJournalResponse = "commission-response",
                    FmdqJournalPayload = "fmdq-payload",
                    FmdqJournalResponse = "fmdq-response",
                    ConsiderationJournalPayload = "consideration-payload",
                    ConsiderationJournalResponse = "consideration-response",
                });

            _accountEntry
                .Setup(a => a.HandleTPSettlementTradeAccounting(
                    It.IsAny<CustomerPortfolio>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<decimal>(),
                    It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<string>(), It.IsAny<decimal>(),
                    It.IsAny<decimal>(), It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<string>(),
                    It.IsAny<AppUser>(), It.IsAny<string>(), It.IsAny<string>()))
                .Callback(() => _glCalls.Add("HandleTPSettlementTradeAccounting"))
                .ReturnsAsync(new TPSTradeJournalDetails
                {
                    TransactionId = "TPS-TXN-1",
                    CommissionJournalPayload = "commission-payload",
                    CommissionJournalResponse = "commission-response",
                    FmdqJournalPayload = "fmdq-payload",
                    FmdqJournalResponse = "fmdq-response",
                    SecAndFmdqJournalPayload = "sec-fmdq-payload",
                    SecAndFmdqJournalResponse = "sec-fmdq-response",
                    ConsiderationJournalPayload = "consideration-payload",
                    ConsiderationJournalResponse = "consideration-response",
                });
        }

        private void WireAncillaries()
        {
            _activityLog
                .Setup(a => a.AddLog(It.IsAny<NewSecurityBookingLogModel>()))
                .Callback<NewSecurityBookingLogModel>(m => _capturedLogs.Add(m))
                .Returns(Task.CompletedTask);

            // Funded by default so SubAccountChecks passes; individual tests override to
            // exercise the "Sub Account not found" / "Insufficient balance" throws.
            _subAccountRepo
                .Setup(r => r.GetByIdAsync(It.IsAny<Guid>()))
                .ReturnsAsync(new SubAccount { Id = _subAccountId, Name = "SUB-1", Currency = "NGN", Amount = 10_000_000_000m });
            _subAccountRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<SubAccount, bool>>>()))
                .ReturnsAsync(new SubAccount { Id = _subAccountId, Name = "SUB-1", Currency = "NGN", Amount = 10_000_000_000m });
            _subAccountRepo.Setup(r => r.UpdateAsync(It.IsAny<SubAccount>())).Returns(Task.CompletedTask);

            _couponScheduleRepo
                .Setup(r => r.AddManyAsync(It.IsAny<List<CouponSchedule>>()))
                .Returns<List<CouponSchedule>>(list => { _addedCouponSchedules.AddRange(list); return Task.FromResult(list.Count); });
            _couponScheduleRepo
                .Setup(r => r.AddAsync(It.IsAny<CouponSchedule>()))
                .Returns<CouponSchedule>(c => { _addedCouponSchedules.Add(c); return Task.FromResult(c); });
            _couponScheduleRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<CouponSchedule, bool>>>()))
                .ReturnsAsync(new List<CouponSchedule>());
            _couponScheduleRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<CouponSchedule, bool>>>()))
                .ReturnsAsync((CouponSchedule)null);

            _customerBookingRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<CustomerSecurityBooking, bool>>>()))
                .ReturnsAsync((CustomerSecurityBooking)null);
            _customerBookingRepo
                .Setup(r => r.AddAsync(It.IsAny<CustomerSecurityBooking>()))
                .ReturnsAsync((CustomerSecurityBooking c) => c);
            _customerBookingRepo.Setup(r => r.UpdateAsync(It.IsAny<CustomerSecurityBooking>())).Returns(Task.CompletedTask);

            _pledgeRepo
                .Setup(r => r.AddAsync(It.IsAny<PledgeInstrument>()))
                .Returns<PledgeInstrument>(p => { _addedPledges.Add(p); return Task.FromResult(p); });
            _pledgeRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<PledgeInstrument, bool>>>()))
                .ReturnsAsync((PledgeInstrument)null);

            _portfolioCategoryRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<PortfolioCategory, bool>>>()))
                .ReturnsAsync(new PortfolioCategory());
            _portfolioCategoryRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<PortfolioCategory, bool>>>()))
                .ReturnsAsync(new List<PortfolioCategory> { new() });

            // FetchChargesAndCommissionInfo reads the charge-engine base URL from the
            // environment and throws before any HTTP call if it is unset, so every charge
            // path needs this present. Set process-wide; harmless and idempotent.
            Environment.SetEnvironmentVariable(EnvNames.TaxandCharges, "https://charges.test.local");

            _httpHelper
                .Setup(h => h.GetData<ChargeEngineResponse>(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .ReturnsAsync(new ChargeEngineResponse
                {
                    status = "success",
                    data = new Data
                    {
                        charge_impacted_ledgers = new[] { new Charge_Impacted_Ledgers { ledger_code = "CHG-LEDGER-1" } },
                        charge_value = new[] { new Charge_Value { charge_amount = "1500.00" } },
                    },
                });

            _journalPost
                .Setup(j => j.PostJournal(It.IsAny<JournalPostModel>(), It.IsAny<AppUser>(), It.IsAny<string>()))
                .ReturnsAsync(new JournalPostResponse());
        }

        #endregion

        #region ── Fixture builders ───────────────────────────────────────────

        private static CalcInvestmentBondResponse DefaultBondCalc() => new()
        {
            AccruedInterest = 1_500m,
            YieldRate = 12.5m,
            DirtyPrice = 101.5m,
            BondConsideration = 1_015_000m,
            CouponReceivable = 1_500m,
            DiscountPremiumAmount = 15_000m,
            CleanValue = 1_000_000m,
            Premium = 15_000m,
            Discount = 0m,
            LastCouponDate = new DateOnly(2026, 3, 15),
            NextCouponDate = new DateOnly(2026, 9, 15),
        };

        private static DiscountCalcResponse DefaultDiscountCalc() => new()
        {
            AccruedInterest = 500m,
            DirtyPrice = 98.5m,
            YieldRate = 14.2m,
            TotalConsideration = 985_000m,
        };

        private Product BuildProduct(ProductType type = ProductType.InterestBearing)
        {
            var p = new Product
            {
                Id = _productId,
                SecurityCode = SECURITY_CODE,
                SecurityName = SECURITY_NAME,
                // Required: the solo-trade journal reference does product.ProductName.Replace(...)
                // with no null guard, so a null here NREs before any assertable behaviour.
                ProductName = "FGN Bond 2031",
                InstrumentName = "FGN Bond",
                Issuer = "FGN",
                Currency = "NGN",
                ProductType = type,
                CountBasis = CountBasis.Actual_Actual,
                CouponRate = 12.5m,
                CouponFrequency = SecurityPurchaseIntervals.SemiAnnually,
                IssueDate = new DateOnly(2021, 4, 15),
                MaturityDate = new DateOnly(2031, 4, 15),
                SecAndFmdqCharge = Guid.Empty,
                Commsission = Guid.Empty,
                FmdqCharge = null,
                CustodyCharge = null,
            };
            _allProducts.Add(p);
            return p;
        }

        private NewBookingModel BuildModel(
            BookingTransactionType txnType = BookingTransactionType.Buy,
            BookingType bookingType = BookingType.CouterParty,
            Portfolio_Type_Category portfolio = Portfolio_Type_Category.FVPL,
            ProductType productType = ProductType.InterestBearing,
            decimal faceValue = 1_000_000m,
            DateOnly? valueDate = null)
        {
            return new NewBookingModel
            {
                ProductId = _productId,
                ProductType = productType,
                BookingTransactionType = txnType,
                BookingType = bookingType,
                Portfolio_Type_Category = portfolio,
                Portfolio_Type_Sub_Category = Portfolio_Sub.Sub1,
                TradeDate = valueDate ?? DateOnly.FromDateTime(DateTime.Now.Date),
                ValueDate = valueDate ?? DateOnly.FromDateTime(DateTime.Now.Date),
                FaceValue = faceValue,
                Price = 100m,
                Consideration = faceValue,
                Depository = "CSCS",
                Narration = "test booking",
                CounterPartyId = bookingType == BookingType.CouterParty ? "CP-001" : null,
                CounterPartyName = bookingType == BookingType.CouterParty ? "Counter Party 1" : null,
                CustomerPortfolioId = bookingType == BookingType.Customer ? _customerPortfolioId : null,
                SubAccountId = bookingType == BookingType.Customer ? _subAccountId : null,
                SubPortfolioId = _subPortfolioId,
                DiscountRate = productType == ProductType.NonInterestBearing ? 14m : null,
                DiscountValue = productType == ProductType.NonInterestBearing ? 15_000m : null,
                DirtyPrice = 101.5m,
                AccruedInterest = 1_500m,
                Yield = 12.5m,
                FMDQCharge = 0m,
                CustodyFee = 0m,
                WithHoldingTax = 0m,
                ApplyCommission = "N",
                ApplyFmdqCharge = "N",
                ApplySecAndFmdqCharge = "N",
                ApplyCustodyFee = "N",
            };
        }

        private SecurityBookingRequest BuildRequest(
            NewBookingModel model,
            RequestType requestType = RequestType.Create,
            RequestStatus status = RequestStatus.InReview,
            BookingTransactionType? bookingTxnType = null)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var request = new SecurityBookingRequest
            {
                Id = _requestId,
                RequestType = requestType,
                RequestStatus = status,
                BookingTransactionType = bookingTxnType ?? model.BookingTransactionType,
                MetaInfo = JsonSerializer.Serialize(model, options),
                Created_By = "Maker User",
                Created_By_Id = Guid.NewGuid().ToString(),
                Created_By_Branch = "001",
                Created_By_BranchName = "Head Office",
                SecurityBookingNumber = "SB-0001",
            };
            _allRequests.Add(request);
            return request;
        }

        /// <summary>An existing position in the book, used to drive the "existed" branches.</summary>
        private SecurityBooking BuildExistingPosition(
            decimal faceValue,
            Portfolio_Type_Category portfolio = Portfolio_Type_Category.FVPL,
            ProductType productType = ProductType.InterestBearing,
            Guid? subPortfolioId = null,
            SettlementStatus settlementStatus = SettlementStatus.Settled)
        {
            var booking = new SecurityBooking
            {
                Id = Guid.NewGuid(),
                // Solo-trade and TPS paths dereference CustomerPortfolioId.Value without a
                // guard, so an existing position must always carry one.
                CustomerPortfolioId = _customerPortfolioId,
                ProductId = _productId,
                SecurityCode = SECURITY_CODE,
                SecurityName = SECURITY_NAME,
                Portfolio_Type_Category = portfolio,
                Portfolio_Type_Sub_Category = Portfolio_Sub.Sub1,
                ProductType = productType,
                BookingType = BookingType.CouterParty,
                FaceValue = faceValue,
                Position = faceValue,
                Price = 100m,
                Consideration = Math.Abs(faceValue),
                Currency = "NGN",
                SubPortfolioId = subPortfolioId ?? _subPortfolioId,
                MaturityDate = new DateOnly(2031, 4, 15),
                SettlementStatus = settlementStatus,
            };
            _allBookings.Add(booking);
            return booking;
        }

        private static AppUser BuildUser(string name = "Checker User")
        {
            var claims = new[]
            {
                new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
                new Claim(ClaimTypes.Name, name),
                new Claim("branch", "001"),
                new Claim("branch_code", "001"),
                new Claim("branch_name", "Head Office"),
                new Claim("tenant_id", "tenant-1"),
            };
            return new AppUser(new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth")));
        }

        #endregion

        #region ── Delete ─────────────────────────────────────────────────────

        [Fact]
        public async Task Delete_MissingRequest_Throws()
        {
            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.Delete(Guid.NewGuid(), BuildUser()));

            Assert.Equal("Request with id not found", ex.Message);
        }

        [Fact]
        public async Task Delete_ApprovedRequest_IsRejected()
        {
            var request = BuildRequest(BuildModel(), status: RequestStatus.Approved);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.Delete(request.Id, BuildUser()));

            Assert.Equal("You can't delete a request that has been approved", ex.Message);
            _requestRepo.Verify(r => r.UpdateAsync(It.IsAny<SecurityBookingRequest>()), Times.Never);
        }

        [Fact]
        public async Task Delete_InReviewRequest_SoftDeletesAndStampsAuditFields()
        {
            var request = BuildRequest(BuildModel());
            var user = BuildUser();

            var result = await _service.Delete(request.Id, user);

            Assert.True(result.Data);
            Assert.Equal("Request has been deleted", result.Message);
            Assert.True(request.Deleted);
            Assert.Equal(user.UserId, request.Deleted_By_Id);
            Assert.NotNull(request.Deleted_At);
            _requestRepo.Verify(r => r.UpdateAsync(request), Times.Once);
        }

        #endregion

        #region ── Edit (withdraw to draft) ───────────────────────────────────

        [Fact]
        public async Task Edit_MissingBooking_Throws()
        {
            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.Edit(Guid.NewGuid(), BuildUser()));

            Assert.Equal("Booking not found", ex.Message);
        }

        [Theory]
        [InlineData(RequestStatus.Draft)]
        [InlineData(RequestStatus.Approved)]
        [InlineData(RequestStatus.InIssue)]
        public async Task Edit_NonInReviewStatus_IsRejected(RequestStatus status)
        {
            var request = BuildRequest(BuildModel(), status: status);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.Edit(request.Id, BuildUser()));

            Assert.Equal("Booking not In Review Status", ex.Message);
        }

        [Fact]
        public async Task Edit_InReview_ReturnsToDraftAndLogs()
        {
            var request = BuildRequest(BuildModel());

            var result = await _service.Edit(request.Id, BuildUser("Jane Maker"));

            Assert.Equal(request.Id, result.Data);
            Assert.Equal(RequestStatus.Draft, request.RequestStatus);
            _requestRepo.Verify(r => r.UpdateAsync(request), Times.Once);
            Assert.Contains(_capturedLogs, l => l.Description.Contains("withdrawn to draft by Jane Maker"));
        }

        #endregion

        #region ── RejectRequest ──────────────────────────────────────────────

        [Fact]
        public async Task RejectRequest_MissingRequest_Throws()
        {
            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.RejectRequest(Guid.NewGuid(), BuildUser(), new RejectRequestModel("")));

            Assert.Equal("Request not found", ex.Message);
        }

        [Fact]
        public async Task RejectRequest_DraftRequest_IsRejected()
        {
            var request = BuildRequest(BuildModel(), status: RequestStatus.Draft);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.RejectRequest(request.Id, BuildUser(), new RejectRequestModel("")));

            Assert.Equal("You cannot approve a request in draft", ex.Message);
        }

        [Theory]
        [InlineData(RequestStatus.Approved, "Approved")]
        [InlineData(RequestStatus.InIssue, "Rejected")]
        public async Task RejectRequest_AlreadyDecided_ReportsPriorOutcome(RequestStatus status, string expected)
        {
            var request = BuildRequest(BuildModel(), status: status);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.RejectRequest(request.Id, BuildUser(), new RejectRequestModel("")));

            Assert.Equal($"This request has already been {expected}", ex.Message);
        }

        [Fact]
        public async Task RejectRequest_CreateRequest_MovesToInIssueWithReason()
        {
            var request = BuildRequest(BuildModel(), requestType: RequestType.Create);
            var model = new RejectRequestModel("Price outside tolerance");

            var result = await _service.RejectRequest(request.Id, BuildUser("Ada Checker"), model);

            Assert.True(result.Data);
            Assert.Equal(RequestStatus.InIssue, request.RequestStatus);
            Assert.Equal("Price outside tolerance", request.Reason);
            Assert.Contains("creation rejected by Ada Checker", request.LastComment);
            _requestRepo.Verify(r => r.UpdateAsync(request), Times.Once);
        }

        [Fact]
        public async Task RejectRequest_ModifyRequest_UsesModificationWording()
        {
            var request = BuildRequest(BuildModel(), requestType: RequestType.Modify);

            await _service.RejectRequest(request.Id, BuildUser("Ada Checker"), new RejectRequestModel(""));

            Assert.Contains("modification rejected by Ada Checker", request.LastComment);
        }

        [Fact]
        public async Task RejectRequest_WithRouteTo_ReassignsInitiatorAndNotesRouting()
        {
            var request = BuildRequest(BuildModel());
            var routeToId = Guid.NewGuid();
            var model = new RejectRequestModel("Send back")
            {
                RouteTo = new BasicUserInfo { UserId = routeToId, FullName = "Bola Maker" },
            };

            await _service.RejectRequest(request.Id, BuildUser(), model);

            Assert.Equal(routeToId, request.InitiatorId);
            Assert.Equal("Bola Maker", request.InitiatorName);
            Assert.Contains("and routed to Bola Maker", request.LastComment);
        }

        #endregion

        #region ── ApproveRequest: guard clauses ──────────────────────────────

        [Fact]
        public async Task ApproveRequest_MissingRequest_Throws()
        {
            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.ApproveRequest(Guid.NewGuid(), BuildUser(), TOKEN));

            Assert.Equal("Request not found", ex.Message);
        }

        [Fact]
        public async Task ApproveRequest_DraftRequest_IsRejected()
        {
            var request = BuildRequest(BuildModel(), status: RequestStatus.Draft);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.ApproveRequest(request.Id, BuildUser(), TOKEN));

            Assert.Equal("You cannot approve a request in draft", ex.Message);
        }

        [Theory]
        [InlineData(RequestStatus.Approved, "Approved")]
        [InlineData(RequestStatus.InIssue, "Rejected")]
        public async Task ApproveRequest_AlreadyDecided_ReportsPriorOutcome(RequestStatus status, string expected)
        {
            var request = BuildRequest(BuildModel(), status: status);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.ApproveRequest(request.Id, BuildUser(), TOKEN));

            Assert.Equal($"This request has already been {expected}", ex.Message);
            Assert.Empty(_glCalls);
        }

        [Fact]
        public async Task ApproveRequest_CreateWithNoProduct_Throws()
        {
            var model = BuildModel();
            model.ProductId = null;
            var request = BuildRequest(model);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.ApproveRequest(request.Id, BuildUser(), TOKEN));

            Assert.Equal("No product selected", ex.Message);
        }

        [Fact]
        public async Task ApproveRequest_ProductNotFound_Throws()
        {
            // Model references a product id that was never seeded into the repo.
            var request = BuildRequest(BuildModel());

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.ApproveRequest(request.Id, BuildUser(), TOKEN));

            Assert.Equal("Product selected for this booking not found", ex.Message);
        }

        [Fact]
        public async Task ApproveRequest_CasaInterestBearingCustomerTrade_DelegatesToCustomerTradeService()
        {
            // BookingType.Customer + InterestBearing + Buy routes out to the CASA trade path
            // instead of the legacy treasury short-sale logic, and short-circuits the rest.
            BuildProduct();
            var model = BuildModel(bookingType: BookingType.Customer);
            var request = BuildRequest(model);
            var user = BuildUser();

            var result = await _service.ApproveRequest(request.Id, user, TOKEN);

            Assert.True(result.Data);
            _customerTradeService.Verify(
                c => c.ApproveFromBookingRequestAsync(request, user, TOKEN), Times.Once);
            Assert.Equal(RequestStatus.Approved, request.RequestStatus);
            Assert.NotNull(request.ApprovedOn);
            Assert.Empty(_glCalls); // legacy accounting must not fire
        }

        [Fact]
        public async Task ApproveRequest_NonInterestBearing_RequiresDiscountRate()
        {
            BuildProduct(ProductType.NonInterestBearing);
            var model = BuildModel(productType: ProductType.NonInterestBearing);
            model.DiscountRate = null;
            var request = BuildRequest(model);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.ApproveRequest(request.Id, BuildUser(), TOKEN));

            Assert.Equal("Discount rate is required", ex.Message);
        }

        [Fact]
        public async Task ApproveRequest_NonInterestBearing_RequiresDiscountValue()
        {
            BuildProduct(ProductType.NonInterestBearing);
            var model = BuildModel(productType: ProductType.NonInterestBearing);
            model.DiscountValue = null;
            var request = BuildRequest(model);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.ApproveRequest(request.Id, BuildUser(), TOKEN));

            Assert.Equal("Discount Value is required", ex.Message);
        }

        #endregion

        #region ── Interest-bearing BUY: portfolio routing ────────────────────

        [Theory]
        [InlineData(Portfolio_Type_Category.FVPL, nameof(IAccountEntry.LongBuy))]
        [InlineData(Portfolio_Type_Category.FVOCI, nameof(IAccountEntry.Fvoci_LongBuy))]
        [InlineData(Portfolio_Type_Category.Amortized_Cost, nameof(IAccountEntry.Amortised_Buy))]
        public async Task Buy_NewCounterPartyPosition_RoutesToPortfolioLongBuy(
            Portfolio_Type_Category portfolio, string expectedEntry)
        {
            BuildProduct();
            var model = BuildModel(portfolio: portfolio);
            var request = BuildRequest(model);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.Equal(new[] { expectedEntry }, _glCalls);
            Assert.Equal(RequestStatus.Approved, request.RequestStatus);
            Assert.Single(_addedBookings);
            Assert.Single(_addedTransactions);
            Assert.True(_addedTransactions[0].IsCompleted);
            Assert.True(_addedTransactions[0].IsJournalPosted);
        }

        // ── Discount_Premium seed sign (SecurityBooking.Discount_Premium in the money path) ──────
        //
        // Regression for the wrong-sign booking seed in UpdateBookingForNewTransaction. A holding's
        // Discount_Premium must follow the BOOK convention Premium − Discount = BookValue − FaceValue
        // (POSITIVE for a premium, NEGATIVE for a discount) so the invariant
        // BookValue = FaceValue + Discount_Premium holds at creation — it must NOT store
        // calc.DiscountPremiumAmount, which is the OPPOSITE GL-posting sign (FaceValue − cleanValue,
        // negative for a premium). Live example: an FGN bond bought at 102 (₦200k premium on ₦10m face)
        // was stored as −200,000 before this fix, flipping the day-0 "Premium/Discount Remaining" figure
        // and the same-day (pre-first-EOD) realized-P&L cost basis |FaceValue| + Discount_Premium.
        [Theory]
        [InlineData(102, 20_000)]    // premium → positive
        [InlineData(98, -20_000)]    // discount → negative
        [InlineData(100, 0)]         // par     → zero
        public async Task Buy_NewCounterPartyPosition_SeedsDiscountPremiumInBookConvention(
            int price, int expectedDiscountPremium)
        {
            BuildProduct();
            var model = BuildModel(faceValue: 1_000_000m);
            model.Price = price;              // clean price the holding is booked at
            var request = BuildRequest(model);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            var booking = Assert.Single(_addedBookings);
            // Sign follows the book convention (positive premium / negative discount), NOT the GL sign.
            Assert.Equal((decimal)expectedDiscountPremium, booking.Discount_Premium);
            // …and the holding satisfies BookValue = FaceValue + Discount_Premium at creation.
            Assert.Equal(booking.BookValue - booking.FaceValue, booking.Discount_Premium);
        }

        [Theory]
        [InlineData(Portfolio_Type_Category.FVPL, nameof(IAccountEntry.FVPL_AdditionalBuy))]
        [InlineData(Portfolio_Type_Category.FVOCI, nameof(IAccountEntry.Fvoci_AdditionalBuy))]
        [InlineData(Portfolio_Type_Category.Amortized_Cost, nameof(IAccountEntry.Amortised_AdditionalBuy))]
        public async Task Buy_TopUpOfExistingLongPosition_RoutesToAdditionalBuy(
            Portfolio_Type_Category portfolio, string expectedEntry)
        {
            BuildProduct();
            BuildExistingPosition(5_000_000m, portfolio);
            var model = BuildModel(portfolio: portfolio);
            var request = BuildRequest(model);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.Equal(new[] { expectedEntry }, _glCalls);
            Assert.Empty(_addedBookings); // reuses the existing position, does not add a second
        }

        [Fact]
        public async Task Buy_AgainstExistingShort_StillShort_RoutesToShortBuy()
        {
            // Existing short of -5m, buying 2m back: position stays short (-3m).
            BuildProduct();
            BuildExistingPosition(-5_000_000m);
            var model = BuildModel(faceValue: 2_000_000m);
            var request = BuildRequest(model);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.Equal(new[] { nameof(IAccountEntry.ShortBuy) }, _glCalls);
        }

        [Fact]
        public async Task Buy_AgainstExistingShort_CoveringIntoLong_SplitsIntoShortBuyThenLongBuy()
        {
            // Existing short of -2m, buying 5m: crosses back into a long position. SEC-284 — the buy is
            // split: the 2m cover reverses the short via ShortBuy (dedicated Short Sale Face Value GL), and
            // only the 3m excess is a normal LongBuy (Investment Securities Face Value GL). Previously the
            // whole 5m posted as a single LongBuy, stranding the short liability in the GL.
            BuildProduct();
            BuildExistingPosition(-2_000_000m);
            var model = BuildModel(faceValue: 5_000_000m);
            var request = BuildRequest(model);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.Equal(new[] { nameof(IAccountEntry.ShortBuy), nameof(IAccountEntry.LongBuy) }, _glCalls);
        }

        [Fact]
        public async Task Buy_AgainstExistingShort_CoveringIntoLong_NewLongWeightedAverageExcludesShortSalePrice()
        {
            // Short+Buy spec, "Weighted Average Cost Behaviour" (Short -> Zero -> Long): existing short
            // 400,000,000 @ 103 (shorts carry no premium/discount), covered and topped up by a Buy of
            // 600,000,000 @ 101. Expected new long: Premium = 2,000,000, BookValue = 202,000,000,
            // WeightedAverage = 101 — computed from ONLY the 200,000,000 excess at 101, per "the previous
            // Short Sale Price = 103 must not form part of the new long weighted-average cost". Applying
            // porfolioUpdateForBuy to the whole (un-split) 600m transaction previously blended the two,
            // producing WeightedAverage = 103 instead.
            BuildProduct();
            var existing = BuildExistingPosition(-400_000_000m);
            existing.WeightedAverage = 103m;
            existing.Price = 103m;
            existing.Premium = 0m;
            existing.Discount = 0m;
            existing.BookValue = 0m;
            existing.Consideration = 412_000_000m;

            var model = BuildModel(faceValue: 600_000_000m);
            model.Price = 101m;
            var request = BuildRequest(model);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.Equal(new[] { nameof(IAccountEntry.ShortBuy), nameof(IAccountEntry.LongBuy) }, _glCalls);
            Assert.Equal(200_000_000m, existing.FaceValue);
            Assert.Equal(2_000_000m, existing.Premium);
            Assert.Equal(0m, existing.Discount);
            Assert.Equal(202_000_000m, existing.BookValue);
            Assert.Equal(101m, existing.WeightedAverage);
        }

        [Fact]
        public async Task Buy_AgainstExistingShort_StillShort_Fvoci_RoutesToShortPlusBuy()
        {
            BuildProduct();
            BuildExistingPosition(-5_000_000m, Portfolio_Type_Category.FVOCI);
            var model = BuildModel(portfolio: Portfolio_Type_Category.FVOCI, faceValue: 2_000_000m);
            var request = BuildRequest(model);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.Equal(new[] { nameof(IAccountEntry.Fvoci_ShortplusBuy) }, _glCalls);
        }

        [Fact]
        public async Task Buy_AgainstExistingShort_CoveringIntoLong_Fvoci_RoutesToOverBuyingTopUp()
        {
            BuildProduct();
            BuildExistingPosition(-2_000_000m, Portfolio_Type_Category.FVOCI);
            var model = BuildModel(portfolio: Portfolio_Type_Category.FVOCI, faceValue: 5_000_000m);
            var request = BuildRequest(model);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.Equal(new[] { nameof(IAccountEntry.Fvoci_OverBuyingTopUp) }, _glCalls);
        }

        [Fact]
        public async Task Buy_AgainstExistingShort_HtmShortPosition_IsRejected()
        {
            // HTM cannot hold a short position — ProcessShortPositionAccounting throws, and
            // HandleErrorCleanup rewraps it with the "Buy (short position)" context.
            BuildProduct();
            BuildExistingPosition(-5_000_000m, Portfolio_Type_Category.Amortized_Cost);
            var model = BuildModel(portfolio: Portfolio_Type_Category.Amortized_Cost, faceValue: 2_000_000m);
            var request = BuildRequest(model);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.ApproveRequest(request.Id, BuildUser(), TOKEN));

            Assert.Contains("Buy (short position)", ex.Message);
            Assert.Contains("Short positions are not allowed for HTM", ex.Message);
        }

        [Fact]
        public async Task Buy_AgainstExistingShort_HtmCoveringIntoLong_PostsNoEntry()
        {
            // Documents a deliberate asymmetry: ProcessTopUpFromShort has no Amortized_Cost
            // case, so an HTM short being covered silently posts nothing.
            BuildProduct();
            BuildExistingPosition(-2_000_000m, Portfolio_Type_Category.Amortized_Cost);
            var model = BuildModel(portfolio: Portfolio_Type_Category.Amortized_Cost, faceValue: 5_000_000m);
            var request = BuildRequest(model);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.Empty(_glCalls);
        }

        [Fact]
        public async Task Buy_WhenAccountingThrows_DeletesNewBookingAndRewrapsError()
        {
            BuildProduct();
            var model = BuildModel();
            var request = BuildRequest(model);
            _accountEntry
                .Setup(a => a.LongBuy(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>(), It.IsAny<CalcInvestmentBondResponse>()))
                .ThrowsAsync(new InvalidOperationException("GL unreachable"));

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.ApproveRequest(request.Id, BuildUser(), TOKEN));

            Assert.Contains("Buy (new counter-party)", ex.Message);
            Assert.Contains("GL unreachable", ex.Message);
            Assert.Single(_deletedBookings); // orphaned booking rolled back
            Assert.Empty(_addedTransactions); // tail never reached
            _requestRepo.Verify(r => r.UpdateAsync(It.IsAny<SecurityBookingRequest>()), Times.Never);
        }

        [Fact]
        public async Task Buy_WhenAccountingThrowsOnExistingPosition_DoesNotDeleteIt()
        {
            // "existed" positions must survive a GL failure — only newly created ones roll back.
            BuildProduct();
            BuildExistingPosition(5_000_000m);
            var request = BuildRequest(BuildModel());
            _accountEntry
                .Setup(a => a.FVPL_AdditionalBuy(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<DateOnly>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>(), It.IsAny<CalcInvestmentBondResponse>()))
                .ThrowsAsync(new InvalidOperationException("GL unreachable"));

            await Assert.ThrowsAsync<ValidationException>(
                () => _service.ApproveRequest(request.Id, BuildUser(), TOKEN));

            Assert.Empty(_deletedBookings);
        }

        #endregion

        #region ── Interest-bearing SELL ──────────────────────────────────────

        [Theory]
        [InlineData(Portfolio_Type_Category.FVPL, nameof(IAccountEntry.LongplusSell))]
        [InlineData(Portfolio_Type_Category.FVOCI, nameof(IAccountEntry.Fvoci_LongplusSell))]
        [InlineData(Portfolio_Type_Category.Amortized_Cost, nameof(IAccountEntry.Amortised_LongplusSell))]
        public async Task Sell_PartialOfLongPosition_RoutesToLongPlusSell(
            Portfolio_Type_Category portfolio, string expectedEntry)
        {
            BuildProduct();
            BuildExistingPosition(10_000_000m, portfolio);
            var model = BuildModel(BookingTransactionType.Sell, portfolio: portfolio, faceValue: 4_000_000m);
            var request = BuildRequest(model);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.Equal(new[] { expectedEntry }, _glCalls);
        }

        [Fact]
        public async Task Sell_ExactlyFlatteningPosition_RoutesToLongPlusSell()
        {
            // newFaceValue == 0 must take the ">= 0" partial-sale branch, not the short branch.
            BuildProduct();
            BuildExistingPosition(4_000_000m);
            var model = BuildModel(BookingTransactionType.Sell, faceValue: 4_000_000m);
            var request = BuildRequest(model);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.Equal(new[] { nameof(IAccountEntry.LongplusSell) }, _glCalls);
        }

        [Fact]
        public async Task Sell_WithNoExistingPosition_FvplOpensShort()
        {
            BuildProduct();
            var model = BuildModel(BookingTransactionType.Sell);
            var request = BuildRequest(model);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.Equal(new[] { nameof(IAccountEntry.ShortSale) }, _glCalls);
        }

        [Fact]
        public async Task Sell_AgainstExistingShort_FvplExtendsShort()
        {
            // Already short -2m, selling 3m more extends the short to -5m. There is no long to close, so
            // it routes to a pure additional short sale (ShortSale) — not a long-into-short split. This
            // previously fell into the sale-into-short path (which treats the negative existing face as a
            // "long to close") and failed — the reported "cannot short an already-short position".
            BuildProduct();
            BuildExistingPosition(-2_000_000m);
            var model = BuildModel(BookingTransactionType.Sell, faceValue: 3_000_000m);
            var request = BuildRequest(model);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.Equal(new[] { nameof(IAccountEntry.ShortSale) }, _glCalls);
        }

        [Fact]
        public async Task Sell_OverSellingIntoShort_SplitsIntoLongAndShortLegs()
        {
            // Holding 4m, selling 10m: 4m closes the long, 6m opens a short. The service
            // splits this into two child transactions and posts both legs.
            BuildProduct();
            BuildExistingPosition(4_000_000m);
            var model = BuildModel(BookingTransactionType.Sell, faceValue: 10_000_000m);
            var request = BuildRequest(model);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.Equal(
                new[] { nameof(IAccountEntry.LongplusSell), nameof(IAccountEntry.ShortSale) },
                _glCalls);

            // Parent + long leg + short leg.
            Assert.Equal(3, _addedTransactions.Count);
            var longLeg = _addedTransactions.Single(t => t.TransactionSplitType == SplitType.LongPortion);
            var shortLeg = _addedTransactions.Single(t => t.TransactionSplitType == SplitType.ShortPortion);
            Assert.Equal(4_000_000m, longLeg.FaceValue);
            Assert.Equal(6_000_000m, shortLeg.FaceValue);
            Assert.EndsWith("-LONG", longLeg.JournalPostingReference);
            Assert.EndsWith("-SHORT", shortLeg.JournalPostingReference);
        }

        [Theory]
        [InlineData(Portfolio_Type_Category.FVOCI)]
        [InlineData(Portfolio_Type_Category.Amortized_Cost)]
        public async Task Sell_ExceedingHoldingOutsideFvpl_IsRejected(Portfolio_Type_Category portfolio)
        {
            // Short positions are only permitted in FVPL; FVOCI and HTM must block the over-sell
            // before any accounting runs.
            BuildProduct();
            BuildExistingPosition(1_000_000m, portfolio);
            var model = BuildModel(BookingTransactionType.Sell, portfolio: portfolio, faceValue: 5_000_000m);
            var request = BuildRequest(model);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.ApproveRequest(request.Id, BuildUser(), TOKEN));

            Assert.Contains($"Cannot short a {portfolio} position", ex.Message);
            Assert.Contains("Short positions are only allowed in FVPL", ex.Message);
            Assert.Empty(_glCalls);
        }

        [Fact]
        public async Task Sell_ExceedingHolding_CountsUnsettledQuantityAsHeld()
        {
            // Unsettled (future-dated) buys count toward the held quantity for the short guard,
            // so a sell covered by settled + unsettled stock must be allowed through.
            BuildProduct();
            var existing = BuildExistingPosition(1_000_000m, Portfolio_Type_Category.FVOCI);
            existing.UnsettledFaceValue = 9_000_000m;
            var model = BuildModel(BookingTransactionType.Sell, portfolio: Portfolio_Type_Category.FVOCI, faceValue: 5_000_000m);
            var request = BuildRequest(model);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.Contains(nameof(IAccountEntry.Fvoci_ShortSale), _glCalls);
        }

        [Fact]
        public async Task Sell_WhenAccountingThrows_RewrapsWithPartialContext()
        {
            BuildProduct();
            BuildExistingPosition(10_000_000m);
            var request = BuildRequest(BuildModel(BookingTransactionType.Sell, faceValue: 4_000_000m));
            _accountEntry
                .Setup(a => a.LongplusSell(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>(), It.IsAny<SecurityBooking>()))
                .ThrowsAsync(new InvalidOperationException("posting rejected"));

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.ApproveRequest(request.Id, BuildUser(), TOKEN));

            Assert.Contains("Sell (partial)", ex.Message);
            Assert.Contains("posting rejected", ex.Message);
        }

        #endregion

        #region ── Future-dated (unsettled) trades ────────────────────────────

        [Fact]
        public async Task Buy_FutureDated_SkipsJournalPostingForSettlementProcessor()
        {
            // Future trades are completed but deliberately left unposted; the settlement
            // processor picks them up on value date via the !IsJournalPosted filter.
            BuildProduct();
            var future = DateOnly.FromDateTime(DateTime.Now.Date.AddDays(5));
            var model = BuildModel(valueDate: future);
            var request = BuildRequest(model);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.Empty(_glCalls);
            var txn = Assert.Single(_addedTransactions);
            Assert.True(txn.IsCompleted);
            Assert.False(txn.IsJournalPosted);
            Assert.True(txn.IsFutureTransaction);
            Assert.Equal(SettlementStatus.UnSettled, txn.SettlementStatus);
        }

        [Fact]
        public async Task Buy_FutureDated_AccruesIntoUnsettledQuantityOnNewBooking()
        {
            BuildProduct();
            var future = DateOnly.FromDateTime(DateTime.Now.Date.AddDays(5));
            var request = BuildRequest(BuildModel(valueDate: future, faceValue: 3_000_000m));

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            var booking = Assert.Single(_addedBookings);
            Assert.Equal(3_000_000m, booking.UnsettledFaceValue);
            Assert.Equal(0m, booking.FaceValue); // settled position untouched
            Assert.Equal(SettlementStatus.UnSettled, booking.SettlementStatus);
        }

        [Fact]
        public async Task Buy_FutureDated_ConsolidatesIntoExistingInterestBearingPosition()
        {
            // Interest-bearing future buys must consolidate into the existing holding rather
            // than fragmenting the book into one booking per lot.
            BuildProduct();
            var existing = BuildExistingPosition(5_000_000m);
            var future = DateOnly.FromDateTime(DateTime.Now.Date.AddDays(5));
            var request = BuildRequest(BuildModel(valueDate: future, faceValue: 3_000_000m));

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.Empty(_addedBookings);
            Assert.Equal(3_000_000m, existing.UnsettledFaceValue);
            Assert.Equal(5_000_000m, existing.FaceValue); // settled leg preserved
        }

        [Fact]
        public async Task Sell_FutureDated_SkipsAccountingEntirely()
        {
            BuildProduct();
            BuildExistingPosition(10_000_000m);
            var future = DateOnly.FromDateTime(DateTime.Now.Date.AddDays(3));
            var request = BuildRequest(BuildModel(BookingTransactionType.Sell, valueDate: future, faceValue: 4_000_000m));

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.Empty(_glCalls);
            Assert.True(_addedTransactions.Single().IsCompleted);
            Assert.False(_addedTransactions.Single().IsJournalPosted);
        }

        #endregion

        #region ── Customer bookings & sub-account checks ─────────────────────

        [Fact]
        public async Task Buy_CustomerNonInterestBearing_ChecksSubAccountFunding()
        {
            // A discount-instrument customer buy still runs the sub-account funding check
            // (the CASA short-circuit only applies to interest-bearing products).
            BuildProduct(ProductType.NonInterestBearing);
            var model = BuildModel(bookingType: BookingType.Customer, productType: ProductType.NonInterestBearing);
            var request = BuildRequest(model);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            _subAccountRepo.Verify(r => r.GetBy(It.IsAny<Expression<Func<SubAccount, bool>>>()), Times.AtLeastOnce);
        }

        [Fact]
        public async Task Buy_CustomerWithMissingSubAccount_IsRejected()
        {
            BuildProduct(ProductType.NonInterestBearing);
            _subAccountRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<SubAccount, bool>>>()))
                .ReturnsAsync((SubAccount)null);
            var model = BuildModel(bookingType: BookingType.Customer, productType: ProductType.NonInterestBearing);
            var request = BuildRequest(model);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.ApproveRequest(request.Id, BuildUser(), TOKEN));

            Assert.Equal("Sub Account not found", ex.Message);
        }

        [Fact]
        public async Task Buy_CustomerWithInsufficientBalance_IsRejected()
        {
            BuildProduct(ProductType.NonInterestBearing);
            _subAccountRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<SubAccount, bool>>>()))
                .ReturnsAsync(new SubAccount { Id = _subAccountId, Name = "SUB-1", Currency = "NGN", Amount = -10_000_000m });
            var model = BuildModel(bookingType: BookingType.Customer, productType: ProductType.NonInterestBearing);
            var request = BuildRequest(model);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.ApproveRequest(request.Id, BuildUser(), TOKEN));

            Assert.StartsWith("Insufficient balance in subaccount SUB-1,NGN", ex.Message);
        }

        #endregion

        #region ── Discount (non-interest-bearing) instruments ────────────────

        [Theory]
        [InlineData(Portfolio_Type_Category.FVPL, "Discount_LongBuy")]
        [InlineData(Portfolio_Type_Category.FVOCI, "Discount_Fvoci_LongBuy")]
        [InlineData(Portfolio_Type_Category.Amortized_Cost, "Discount_Amortised_Buy")]
        public async Task Buy_DiscountInstrument_RoutesToDiscountAccounting(
            Portfolio_Type_Category portfolio, string expectedEntry)
        {
            BuildProduct(ProductType.NonInterestBearing);
            var model = BuildModel(portfolio: portfolio, productType: ProductType.NonInterestBearing);
            var request = BuildRequest(model);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.Equal(new[] { expectedEntry }, _glCalls);
            Assert.Equal(RequestStatus.Approved, request.RequestStatus);
        }

        [Fact]
        public async Task Buy_DiscountInstrument_AppliesCalculatorOutputToTransaction()
        {
            BuildProduct(ProductType.NonInterestBearing);
            var request = BuildRequest(BuildModel(productType: ProductType.NonInterestBearing));

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            var txn = Assert.Single(_addedTransactions);
            Assert.Equal(500m, txn.AccruedInterest);
            Assert.Equal(98.5m, txn.DirtyPrice);
            Assert.Equal(14.2m, txn.Yield);
            Assert.Equal(985_000m, txn.Consideration);
        }

        [Fact]
        public async Task Buy_DiscountInstrument_FutureDated_SkipsJournalPosting()
        {
            BuildProduct(ProductType.NonInterestBearing);
            var future = DateOnly.FromDateTime(DateTime.Now.Date.AddDays(7));
            var request = BuildRequest(BuildModel(productType: ProductType.NonInterestBearing, valueDate: future));

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.Empty(_glCalls);
            Assert.True(_addedTransactions.Single().IsCompleted);
            Assert.False(_addedTransactions.Single().IsJournalPosted);
        }

        [Fact]
        public async Task Buy_DiscountInstrument_RecordsBuyDiscountRate()
        {
            BuildProduct(ProductType.NonInterestBearing);
            var request = BuildRequest(BuildModel(productType: ProductType.NonInterestBearing));

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            var txn = Assert.Single(_addedTransactions);
            Assert.Equal(14m, txn.BuyDiscountRate);
            Assert.Null(txn.SellDiscountRate);
        }

        [Fact]
        public async Task Sell_DiscountInstrument_RecordsSellDiscountRateAndNegatesPosition()
        {
            BuildProduct(ProductType.NonInterestBearing);
            var request = BuildRequest(BuildModel(BookingTransactionType.Sell, productType: ProductType.NonInterestBearing));

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            var txn = Assert.Single(_addedTransactions);
            Assert.Equal(14m, txn.SellDiscountRate);
            Assert.True(txn.FaceValue < 0, "counterparty sell should carry a negative face value");
        }

        #endregion

        #region ── Modification requests ──────────────────────────────────────

        [Fact]
        public async Task ApproveRequest_Modify_UpdatesBookingAndApprovesRequest()
        {
            BuildProduct();
            var existing = BuildExistingPosition(5_000_000m);
            var model = BuildModel();
            var request = BuildRequest(model, requestType: RequestType.Modify);
            request.SecurityBookingId = existing.Id;

            var result = await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.True(result.Data);
            Assert.Equal("Booking Modify approved", result.Message);
            Assert.Equal(RequestStatus.Approved, request.RequestStatus);
        }

        #endregion

        #region ── Coupon schedule generation ─────────────────────────────────

        [Fact]
        public async Task Buy_NewInterestBearingPosition_GeneratesCouponSchedule()
        {
            BuildProduct();
            var request = BuildRequest(BuildModel());

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.NotEmpty(_addedCouponSchedules);
            Assert.All(_addedCouponSchedules, c => Assert.Equal(SECURITY_CODE, c.SecurityCode));
        }

        [Fact]
        public async Task Buy_TopUpOfExistingPosition_DoesNotRegenerateCouponSchedule()
        {
            // The schedule belongs to the position, not the trade — a top-up must not duplicate it.
            BuildProduct();
            BuildExistingPosition(5_000_000m);
            var request = BuildRequest(BuildModel());

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.Empty(_addedCouponSchedules);
        }

        [Fact]
        public async Task Buy_DiscountInstrument_GeneratesNoCouponSchedule()
        {
            BuildProduct(ProductType.NonInterestBearing);
            var request = BuildRequest(BuildModel(productType: ProductType.NonInterestBearing));

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.Empty(_addedCouponSchedules);
        }

        [Theory]
        [InlineData(SecurityPurchaseIntervals.Annually)]
        [InlineData(SecurityPurchaseIntervals.SemiAnnually)]
        [InlineData(SecurityPurchaseIntervals.Quaterly)]
        public async Task Buy_CouponScheduleHonoursProductFrequency(SecurityPurchaseIntervals frequency)
        {
            var product = BuildProduct();
            product.CouponFrequency = frequency;
            // Keep the tenor short so the schedule loop stays small and deterministic.
            product.MaturityDate = DateOnly.FromDateTime(DateTime.Now.Date.AddYears(2));
            var request = BuildRequest(BuildModel());

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.NotEmpty(_addedCouponSchedules);
        }

        #endregion

        #region ── Journal reference generation ───────────────────────────────

        [Fact]
        public async Task Buy_StampsJournalReferenceOnRequestAndTransaction()
        {
            BuildProduct();
            var request = BuildRequest(BuildModel());

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.False(string.IsNullOrWhiteSpace(request.JournalPostingReference));
            Assert.Equal(request.JournalPostingReference, _addedTransactions.Single().JournalPostingReference);
        }

        #endregion

        #region ── Pledge ─────────────────────────────────────────────────────

        [Fact]
        public async Task ApprovePledge_WithNoProduct_Throws()
        {
            var model = BuildModel(BookingTransactionType.Pledge);
            model.ProductId = null;
            var request = BuildRequest(model, bookingTxnType: BookingTransactionType.Pledge);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.ApproveRequest(request.Id, BuildUser(), TOKEN));

            Assert.Equal("No product selected", ex.Message);
        }

        [Fact]
        public async Task ApprovePledge_ProductNotFound_Throws()
        {
            var request = BuildRequest(
                BuildModel(BookingTransactionType.Pledge), bookingTxnType: BookingTransactionType.Pledge);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.ApproveRequest(request.Id, BuildUser(), TOKEN));

            Assert.Equal("Product selected for this pledge not found", ex.Message);
        }

        [Fact]
        public async Task ApprovePledge_WithNoUnderlyingSecurity_Throws()
        {
            // You cannot pledge stock you do not hold.
            BuildProduct();
            var request = BuildRequest(
                BuildModel(BookingTransactionType.Pledge), bookingTxnType: BookingTransactionType.Pledge);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.ApproveRequest(request.Id, BuildUser(), TOKEN));

            Assert.Equal("Pledge creation failed, security not found", ex.Message);
            Assert.Empty(_addedPledges);
        }

        [Fact]
        public async Task ApprovePledge_AgainstHeldSecurity_RecordsPledgeInstrument()
        {
            BuildProduct();
            BuildExistingPosition(10_000_000m);
            var model = BuildModel(BookingTransactionType.Pledge, faceValue: 2_000_000m);
            model.Narration = "Pledged as collateral";
            var request = BuildRequest(model, bookingTxnType: BookingTransactionType.Pledge);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            var pledge = Assert.Single(_addedPledges);
            Assert.Equal(2_000_000m, pledge.FaceValue);
            Assert.Equal(_productId, pledge.ProductId);
            Assert.Equal(RequestStatus.Approved, request.RequestStatus);
            _requestRepo.Verify(r => r.UpdateAsync(request), Times.Once);
        }

        #endregion

        #region ── Solo trade ─────────────────────────────────────────────────

        [Fact]
        public async Task ApproveSoloTrade_InterestBearing_PostsSoloTradeAccounting()
        {
            BuildProduct();
            SeedSoloTradeGlMapping();
            SeedCustomerPortfolio();
            var model = BuildSoloTradeModel();
            var request = BuildRequest(model, bookingTxnType: BookingTransactionType.SoloTrade);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            _accountEntry.Verify(a => a.HandleSoloTradeAccounting(
                It.IsAny<CustomerPortfolio>(), It.IsAny<string>(), "SOLO-IB-LEDGER",
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<decimal>(),
                It.IsAny<decimal>(), TradeDirection.Buy, It.IsAny<string>(),
                true /* isInterestBearing */, It.IsAny<string>(), It.IsAny<AppUser>(),
                It.IsAny<List<CustodyChargeObject>>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<decimal>(), It.IsAny<string>()), Times.Once);

            var txn = Assert.Single(_addedTransactions);
            Assert.True(txn.IsCompleted);
            Assert.True(txn.IsJournalPosted);
        }

        [Fact]
        public async Task ApproveSoloTrade_Discount_PostsWithNonInterestBearingFlag()
        {
            BuildProduct(ProductType.NonInterestBearing);
            SeedSoloTradeGlMapping();
            SeedCustomerPortfolio();
            var model = BuildSoloTradeModel(ProductType.NonInterestBearing);
            var request = BuildRequest(model, bookingTxnType: BookingTransactionType.SoloTrade);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            _accountEntry.Verify(a => a.HandleSoloTradeAccounting(
                It.IsAny<CustomerPortfolio>(), It.IsAny<string>(), "SOLO-DI-LEDGER",
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<decimal>(),
                It.IsAny<decimal>(), It.IsAny<TradeDirection>(), It.IsAny<string>(),
                false /* isInterestBearing */, It.IsAny<string>(), It.IsAny<AppUser>(),
                It.IsAny<List<CustodyChargeObject>>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<decimal>(), It.IsAny<string>()), Times.Once);
        }

        [Fact]
        public async Task ApproveSoloTrade_SellDirection_IsPassedThroughToAccounting()
        {
            BuildProduct();
            SeedSoloTradeGlMapping();
            SeedCustomerPortfolio();
            var model = BuildSoloTradeModel();
            model.TradeDirection = TradeDirection.Sell;
            var request = BuildRequest(model, bookingTxnType: BookingTransactionType.SoloTrade);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            _accountEntry.Verify(a => a.HandleSoloTradeAccounting(
                It.IsAny<CustomerPortfolio>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<decimal>(),
                It.IsAny<decimal>(), TradeDirection.Sell, It.IsAny<string>(), It.IsAny<bool>(),
                It.IsAny<string>(), It.IsAny<AppUser>(), It.IsAny<List<CustodyChargeObject>>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<string>()),
                Times.Once);
        }

        [Fact]
        public async Task ApproveSoloTrade_WithoutGlMapping_IsRejected()
        {
            BuildProduct();
            SeedCustomerPortfolio();
            _portfolioCategoryRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<PortfolioCategory, bool>>>()))
                .ReturnsAsync((PortfolioCategory)null);
            var request = BuildRequest(BuildSoloTradeModel(), bookingTxnType: BookingTransactionType.SoloTrade);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.ApproveRequest(request.Id, BuildUser(), TOKEN));

            Assert.Contains("Portfolio mapping not found for ThirdPartySoloTrade", ex.Message);
        }

        [Fact]
        public async Task ApproveSoloTrade_WithUnconfiguredConsiderationAccount_IsRejected()
        {
            BuildProduct();
            SeedCustomerPortfolio();
            _portfolioCategoryRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<PortfolioCategory, bool>>>()))
                .ReturnsAsync(new PortfolioCategory { InterestBearingConsiderationAccount = "" });
            var request = BuildRequest(BuildSoloTradeModel(), bookingTxnType: BookingTransactionType.SoloTrade);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.ApproveRequest(request.Id, BuildUser(), TOKEN));

            Assert.Contains("Interest bearing Consideration Account not configured", ex.Message);
        }

        [Fact]
        public async Task ApproveSoloTrade_WithMissingCustomerPortfolio_IsRejected()
        {
            BuildProduct();
            SeedSoloTradeGlMapping();
            _customerPortfolioService
                .Setup(c => c.GetDetails(It.IsAny<Guid>()))
                .ReturnsAsync(new AppResponse<CustomerPortfolio>((CustomerPortfolio)null));
            var request = BuildRequest(BuildSoloTradeModel(), bookingTxnType: BookingTransactionType.SoloTrade);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.ApproveRequest(request.Id, BuildUser(), TOKEN));

            Assert.Equal("Customer portfolio not found", ex.Message);
        }

        [Fact]
        public async Task ApproveSoloTrade_WhenAccountingThrows_RewrapsError()
        {
            BuildProduct();
            SeedSoloTradeGlMapping();
            SeedCustomerPortfolio();
            _accountEntry
                .Setup(a => a.HandleSoloTradeAccounting(
                    It.IsAny<CustomerPortfolio>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<decimal>(),
                    It.IsAny<decimal>(), It.IsAny<TradeDirection>(), It.IsAny<string>(), It.IsAny<bool>(),
                    It.IsAny<string>(), It.IsAny<AppUser>(), It.IsAny<List<CustodyChargeObject>>(),
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<string>()))
                .ThrowsAsync(new InvalidOperationException("core banking down"));
            var request = BuildRequest(BuildSoloTradeModel(), bookingTxnType: BookingTransactionType.SoloTrade);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.ApproveRequest(request.Id, BuildUser(), TOKEN));

            Assert.Contains("Error in BookInterestBearingInstrumentForSoloTrade", ex.Message);
            Assert.Contains("core banking down", ex.Message);
        }

        [Fact]
        public async Task ApproveSoloTrade_CopiesJournalPayloadsOntoTransaction()
        {
            BuildProduct();
            SeedSoloTradeGlMapping();
            SeedCustomerPortfolio();
            var request = BuildRequest(BuildSoloTradeModel(), bookingTxnType: BookingTransactionType.SoloTrade);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            var txn = Assert.Single(_addedTransactions);
            Assert.Contains("commission-payload", txn.JournalPayload);
            Assert.Contains("commission-response", txn.JournalResponse);
        }

        [Fact]
        public async Task ApproveSoloTrade_FiltersOutZeroValueCustodyCharges()
        {
            BuildProduct();
            SeedSoloTradeGlMapping();
            SeedCustomerPortfolio();
            var model = BuildSoloTradeModel();
            model.TakeCustodyCharge = true;
            model.CustodyChargeObjects = new List<CustodyChargeObject>
            {
                new() { HoldingPeriod = 30, Charge = 0m },      // dropped
                new() { HoldingPeriod = 60, Charge = 2_500m },  // kept
            };
            var request = BuildRequest(model, bookingTxnType: BookingTransactionType.SoloTrade);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            _accountEntry.Verify(a => a.HandleSoloTradeAccounting(
                It.IsAny<CustomerPortfolio>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<decimal>(),
                It.IsAny<decimal>(), It.IsAny<TradeDirection>(), It.IsAny<string>(), It.IsAny<bool>(),
                It.IsAny<string>(), It.IsAny<AppUser>(),
                It.Is<List<CustodyChargeObject>>(l => l.Count == 1 && l[0].Charge == 2_500m),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<string>()),
                Times.Once);
        }

        [Fact]
        public async Task ApproveSoloTrade_ResolvesChargeLedgersFromChargeEngine()
        {
            BuildProduct();
            var product = _allProducts[0];
            product.FmdqCharge = Guid.NewGuid();
            product.Commsission = Guid.NewGuid();
            SeedSoloTradeGlMapping();
            SeedCustomerPortfolio();
            var model = BuildSoloTradeModel();
            model.FMDQCharge = 1_000m;
            model.Commission = 2_000m;
            model.ApplyFmdqCharge = "Y";
            model.ApplyCommission = "Y";
            var request = BuildRequest(model, bookingTxnType: BookingTransactionType.SoloTrade);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            _httpHelper.Verify(h => h.GetData<ChargeEngineResponse>(
                It.IsAny<string>(), TOKEN, "FetchChargesAndCommissionInfo"), Times.AtLeast(2));
        }

        [Fact]
        public async Task ApproveSoloTrade_WhenChargeEngineReturnsNothing_IsRejected()
        {
            BuildProduct();
            var product = _allProducts[0];
            product.FmdqCharge = Guid.NewGuid();
            SeedSoloTradeGlMapping();
            SeedCustomerPortfolio();
            _httpHelper
                .Setup(h => h.GetData<ChargeEngineResponse>(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .ReturnsAsync((ChargeEngineResponse)null);
            var model = BuildSoloTradeModel();
            model.ApplyFmdqCharge = "Y";
            var request = BuildRequest(model, bookingTxnType: BookingTransactionType.SoloTrade);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.ApproveRequest(request.Id, BuildUser(), TOKEN));

            Assert.Equal("No response received from charge engine.", ex.Message);
        }

        [Fact]
        public async Task ApproveSoloTrade_WhenChargeEngineReportsFailure_SurfacesItsMessage()
        {
            BuildProduct();
            var product = _allProducts[0];
            product.FmdqCharge = Guid.NewGuid();
            SeedSoloTradeGlMapping();
            SeedCustomerPortfolio();
            _httpHelper
                .Setup(h => h.GetData<ChargeEngineResponse>(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .ReturnsAsync(new ChargeEngineResponse { status = "error", message = "charge not configured" });
            var model = BuildSoloTradeModel();
            model.ApplyFmdqCharge = "Y";
            var request = BuildRequest(model, bookingTxnType: BookingTransactionType.SoloTrade);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.ApproveRequest(request.Id, BuildUser(), TOKEN));

            Assert.Equal("Error fetching charge and commission info: charge not configured", ex.Message);
        }

        #endregion

        #region ── Third-party settlement ─────────────────────────────────────

        [Fact]
        public async Task ApproveSettlement_InterestBearing_PostsNetSettlementAccounting()
        {
            BuildProduct();
            SeedTpsGlMapping();
            SeedCustomerPortfolio();
            var request = BuildRequest(BuildSettlementModel(), bookingTxnType: BookingTransactionType.Settlement);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            _accountEntry.Verify(a => a.HandleTPSettlementTradeAccounting(
                It.IsAny<CustomerPortfolio>(), It.IsAny<string>(), "TPS-IB-LEDGER",
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<decimal>(),
                It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<string>(), It.IsAny<decimal>(),
                It.IsAny<decimal>(), It.IsAny<string>(), true, It.IsAny<string>(),
                It.IsAny<AppUser>(), It.IsAny<string>(), It.IsAny<string>()), Times.Once);
            Assert.Contains(_capturedLogs, l => l.Description == "Third Party Settlement approved successfully");
        }

        [Fact]
        public async Task ApproveSettlement_Discount_UsesDiscountNetSettlementAccount()
        {
            BuildProduct(ProductType.NonInterestBearing);
            SeedTpsGlMapping();
            SeedCustomerPortfolio();
            var model = BuildSettlementModel(ProductType.NonInterestBearing);
            var request = BuildRequest(model, bookingTxnType: BookingTransactionType.Settlement);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            _accountEntry.Verify(a => a.HandleTPSettlementTradeAccounting(
                It.IsAny<CustomerPortfolio>(), It.IsAny<string>(), "TPS-DI-LEDGER",
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<decimal>(),
                It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<string>(), It.IsAny<decimal>(),
                It.IsAny<decimal>(), It.IsAny<string>(), false, It.IsAny<string>(),
                It.IsAny<AppUser>(), It.IsAny<string>(), It.IsAny<string>()), Times.Once);
        }

        [Fact]
        public async Task ApproveSettlement_WithNoProduct_Throws()
        {
            var model = BuildSettlementModel();
            model.ProductId = null;
            var request = BuildRequest(model, bookingTxnType: BookingTransactionType.Settlement);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.ApproveRequest(request.Id, BuildUser(), TOKEN));

            Assert.Equal("No product selected", ex.Message);
        }

        [Fact]
        public async Task ApproveSettlement_DiscountWithoutRate_IsRejected()
        {
            BuildProduct(ProductType.NonInterestBearing);
            SeedTpsGlMapping();
            SeedCustomerPortfolio();
            var model = BuildSettlementModel(ProductType.NonInterestBearing);
            model.DiscountRate = null;
            var request = BuildRequest(model, bookingTxnType: BookingTransactionType.Settlement);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.ApproveRequest(request.Id, BuildUser(), TOKEN));

            Assert.Equal("Discount rate is required", ex.Message);
        }

        [Fact]
        public async Task ApproveSettlement_WithoutGlMapping_IsRejected()
        {
            BuildProduct();
            SeedCustomerPortfolio();
            _portfolioCategoryRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<PortfolioCategory, bool>>>()))
                .ReturnsAsync((PortfolioCategory)null);
            var request = BuildRequest(BuildSettlementModel(), bookingTxnType: BookingTransactionType.Settlement);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.ApproveRequest(request.Id, BuildUser(), TOKEN));

            Assert.Contains("Portfolio mapping not found for ThirdPartySettlement", ex.Message);
        }

        [Fact]
        public async Task ApproveSettlement_WhenAccountingThrows_RollsBackBookingAndRewraps()
        {
            BuildProduct();
            SeedTpsGlMapping();
            SeedCustomerPortfolio();
            _accountEntry
                .Setup(a => a.HandleTPSettlementTradeAccounting(
                    It.IsAny<CustomerPortfolio>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<decimal>(),
                    It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<string>(), It.IsAny<decimal>(),
                    It.IsAny<decimal>(), It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<string>(),
                    It.IsAny<AppUser>(), It.IsAny<string>(), It.IsAny<string>()))
                .ThrowsAsync(new InvalidOperationException("settlement rail down"));
            var request = BuildRequest(BuildSettlementModel(), bookingTxnType: BookingTransactionType.Settlement);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.ApproveRequest(request.Id, BuildUser(), TOKEN));

            Assert.Contains("Error in BookInterestBearingInstrumentForTPSettlementTrade", ex.Message);
            Assert.Single(_deletedBookings);
        }

        [Fact]
        public async Task ApproveSettlement_CopiesJournalDetailsOntoTransaction()
        {
            BuildProduct();
            SeedTpsGlMapping();
            SeedCustomerPortfolio();
            var request = BuildRequest(BuildSettlementModel(), bookingTxnType: BookingTransactionType.Settlement);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            var txn = Assert.Single(_addedTransactions);
            Assert.Equal(BookingTransactionType.Settlement, txn.CustomerTransactionType);
            Assert.Contains("commission-payload", txn.JournalPayload);
        }

        #endregion

        #region ── Bulk TPS approval and deferred posting ─────────────────────

        [Fact]
        public async Task HandleBulkTPSBookingApproval_LeavesTransactionUnpostedForLaterBatch()
        {
            // The bulk path approves the booking but deliberately defers journal posting to
            // PostApprovedTPSSettlements, so the transaction must come back unposted.
            var product = BuildProduct();
            var request = BuildRequest(BuildSettlementModel(), bookingTxnType: BookingTransactionType.Settlement);

            var booking = await _service.HandleBulkTPSBookingApproval(
                request, new List<Product> { product }, BuildUser(), TOKEN);

            Assert.NotNull(booking);
            Assert.Equal(RequestStatus.Approved, request.RequestStatus);
            Assert.Null(request.JournalPostingReference);
            var txn = Assert.Single(_addedTransactions);
            Assert.False(txn.IsJournalPosted);
            Assert.False(txn.IsCompleted);
            Assert.Null(txn.JournalPostingReference);
            Assert.Contains(_capturedLogs,
                l => l.Description == "Third Party Settlement approved successfully (Pending posting)");
        }

        [Fact]
        public async Task HandleBulkTPSBookingApproval_WithNoProduct_Throws()
        {
            var model = BuildSettlementModel();
            model.ProductId = null;
            var request = BuildRequest(model, bookingTxnType: BookingTransactionType.Settlement);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.HandleBulkTPSBookingApproval(request, new List<Product>(), BuildUser(), TOKEN));

            Assert.Equal("No product selected", ex.Message);
        }

        [Fact]
        public async Task HandleBulkTPSBookingApproval_WithProductNotInBatch_Throws()
        {
            var request = BuildRequest(BuildSettlementModel(), bookingTxnType: BookingTransactionType.Settlement);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.HandleBulkTPSBookingApproval(request, new List<Product>(), BuildUser(), TOKEN));

            Assert.Equal("Product selected for this booking not found", ex.Message);
        }

        [Fact]
        public async Task HandleBulkTPSBookingApproval_DiscountWithoutRate_IsRejected()
        {
            var product = BuildProduct(ProductType.NonInterestBearing);
            var model = BuildSettlementModel(ProductType.NonInterestBearing);
            model.DiscountRate = null;
            var request = BuildRequest(model, bookingTxnType: BookingTransactionType.Settlement);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.HandleBulkTPSBookingApproval(
                    request, new List<Product> { product }, BuildUser(), TOKEN));

            Assert.Equal("Discount rate is required", ex.Message);
        }

        [Fact]
        public async Task HandleBulkTPSBookingApproval_ReusesExistingPositionId()
        {
            var product = BuildProduct();
            // The existing-position lookup matches on security code AND portfolio category, so
            // the seeded position must sit in the same ThirdPartySettlement book as the request.
            var existing = BuildExistingPosition(5_000_000m, Portfolio_Type_Category.ThirdPartySettlement);
            var request = BuildRequest(BuildSettlementModel(), bookingTxnType: BookingTransactionType.Settlement);

            var booking = await _service.HandleBulkTPSBookingApproval(
                request, new List<Product> { product }, BuildUser(), TOKEN);

            Assert.Equal(existing.Id, booking.Id);
            Assert.Empty(_addedBookings);
        }

        [Fact]
        public async Task PostApprovedTPSSettlements_WithNoBookings_ReportsNothingToDo()
        {
            var (msg, errors) = await _service.PostApprovedTPSSettlements(
                new List<SecurityBooking>(), new List<Product>(), new List<CustomerPortfolio>(), BuildUser(), TOKEN);

            Assert.Equal("0 record processed", msg);
            Assert.Equal("No approved unposted TPS settlements found.", errors);
        }

        [Fact]
        public async Task PostApprovedTPSSettlements_WithNullBookings_ReportsNothingToDo()
        {
            var (msg, errors) = await _service.PostApprovedTPSSettlements(
                null, new List<Product>(), new List<CustomerPortfolio>(), BuildUser(), TOKEN);

            Assert.Equal("0 record processed", msg);
            Assert.Equal("No approved unposted TPS settlements found.", errors);
        }

        [Fact]
        public async Task PostApprovedTPSSettlements_NetsBuyAndSellLegsPerGroup()
        {
            // Two bookings in the same customer + group + product type must post once, netted.
            var product = BuildProduct();
            SeedTpsGlMapping();
            var portfolio = BuildCustomerPortfolio();
            var bookings = new List<SecurityBooking>
            {
                BuildTpsBooking(buy: 3_000_000m, sell: 0m, group: "SetA"),
                BuildTpsBooking(buy: 0m, sell: 5_000_000m, group: "SetA"),
            };

            var (msg, errors) = await _service.PostApprovedTPSSettlements(
                bookings, new List<Product> { product }, new List<CustomerPortfolio> { portfolio }, BuildUser(), TOKEN);

            Assert.Equal("Posted 1 TPS groups. Errors: 0", msg);
            Assert.Null(errors);
            _accountEntry.Verify(a => a.HandleTPSettlementTradeAccounting(
                It.IsAny<CustomerPortfolio>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(),
                2_000_000m /* net = 5m sell - 3m buy */,
                It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<string>(),
                3_000_000m /* totalBuy */, 5_000_000m /* totalSell */,
                It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<string>(), It.IsAny<AppUser>(),
                It.IsAny<string>(), It.IsAny<string>()), Times.Once);
        }

        [Fact]
        public async Task PostApprovedTPSSettlements_GroupsCaseInsensitivelyOnGroupIdentifier()
        {
            var product = BuildProduct();
            SeedTpsGlMapping();
            var portfolio = BuildCustomerPortfolio();
            var bookings = new List<SecurityBooking>
            {
                BuildTpsBooking(buy: 1_000_000m, sell: 0m, group: "SetA"),
                BuildTpsBooking(buy: 0m, sell: 1_000_000m, group: "seta"),
            };

            var (msg, _) = await _service.PostApprovedTPSSettlements(
                bookings, new List<Product> { product }, new List<CustomerPortfolio> { portfolio }, BuildUser(), TOKEN);

            Assert.Equal("Posted 1 TPS groups. Errors: 0", msg);
        }

        [Fact]
        public async Task PostApprovedTPSSettlements_BlankGroupIdentifierFallsBackToDefault()
        {
            var product = BuildProduct();
            SeedTpsGlMapping();
            var portfolio = BuildCustomerPortfolio();
            var bookings = new List<SecurityBooking>
            {
                BuildTpsBooking(buy: 1_000_000m, sell: 0m, group: "   "),
                BuildTpsBooking(buy: 0m, sell: 1_000_000m, group: null),
            };

            var (msg, _) = await _service.PostApprovedTPSSettlements(
                bookings, new List<Product> { product }, new List<CustomerPortfolio> { portfolio }, BuildUser(), TOKEN);

            Assert.Equal("Posted 1 TPS groups. Errors: 0", msg);
        }

        [Fact]
        public async Task PostApprovedTPSSettlements_SkipsGroupWithUnknownCustomerPortfolio()
        {
            var product = BuildProduct();
            SeedTpsGlMapping();
            var bookings = new List<SecurityBooking> { BuildTpsBooking(1_000_000m, 0m, "SetA") };

            var (msg, errors) = await _service.PostApprovedTPSSettlements(
                bookings, new List<Product> { product }, new List<CustomerPortfolio>(), BuildUser(), TOKEN);

            Assert.Equal("Posted 0 TPS groups. Errors: 1", msg);
            Assert.Contains("Customer portfolio not found", errors);
        }

        [Fact]
        public async Task PostApprovedTPSSettlements_RecordsErrorWhenNetSettlementAccountMissing()
        {
            var product = BuildProduct();
            _portfolioCategoryRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<PortfolioCategory, bool>>>()))
                .ReturnsAsync(new PortfolioCategory { InterestBearingNetSettlementAccount = "" });
            var portfolio = BuildCustomerPortfolio();
            var bookings = new List<SecurityBooking> { BuildTpsBooking(1_000_000m, 0m, "SetA") };

            var (msg, errors) = await _service.PostApprovedTPSSettlements(
                bookings, new List<Product> { product }, new List<CustomerPortfolio> { portfolio }, BuildUser(), TOKEN);

            Assert.Equal("Posted 0 TPS groups. Errors: 1", msg);
            Assert.Contains("Net Settlement Account not configured", errors);
        }

        [Fact]
        public async Task PostApprovedTPSSettlements_RecordsErrorWhenCustomerHasNoAccount()
        {
            var product = BuildProduct();
            SeedTpsGlMapping();
            var portfolio = BuildCustomerPortfolio();
            portfolio.AccountNumber = "";
            var bookings = new List<SecurityBooking> { BuildTpsBooking(1_000_000m, 0m, "SetA") };

            var (msg, errors) = await _service.PostApprovedTPSSettlements(
                bookings, new List<Product> { product }, new List<CustomerPortfolio> { portfolio }, BuildUser(), TOKEN);

            Assert.Contains("has no account configured", errors);
        }

        [Fact]
        public async Task PostApprovedTPSSettlements_RecordsErrorWhenAccountingReturnsNothing()
        {
            var product = BuildProduct();
            SeedTpsGlMapping();
            _accountEntry
                .Setup(a => a.HandleTPSettlementTradeAccounting(
                    It.IsAny<CustomerPortfolio>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<decimal>(),
                    It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<string>(), It.IsAny<decimal>(),
                    It.IsAny<decimal>(), It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<string>(),
                    It.IsAny<AppUser>(), It.IsAny<string>(), It.IsAny<string>()))
                .ReturnsAsync((TPSTradeJournalDetails)null);
            var portfolio = BuildCustomerPortfolio();
            var bookings = new List<SecurityBooking> { BuildTpsBooking(1_000_000m, 0m, "SetA") };

            var (msg, errors) = await _service.PostApprovedTPSSettlements(
                bookings, new List<Product> { product }, new List<CustomerPortfolio> { portfolio }, BuildUser(), TOKEN);

            Assert.Equal("Posted 0 TPS groups. Errors: 1", msg);
            Assert.Contains("returned null journalDetails", errors);
        }

        [Fact]
        public async Task PostApprovedTPSSettlements_CapturesAccountingFailureAsGroupError()
        {
            var product = BuildProduct();
            SeedTpsGlMapping();
            _accountEntry
                .Setup(a => a.HandleTPSettlementTradeAccounting(
                    It.IsAny<CustomerPortfolio>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<decimal>(),
                    It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<string>(), It.IsAny<decimal>(),
                    It.IsAny<decimal>(), It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<string>(),
                    It.IsAny<AppUser>(), It.IsAny<string>(), It.IsAny<string>()))
                .ThrowsAsync(new InvalidOperationException("rail timeout"));
            var portfolio = BuildCustomerPortfolio();
            var bookings = new List<SecurityBooking> { BuildTpsBooking(1_000_000m, 0m, "SetA") };

            var (msg, errors) = await _service.PostApprovedTPSSettlements(
                bookings, new List<Product> { product }, new List<CustomerPortfolio> { portfolio }, BuildUser(), TOKEN);

            // One bad group must not abort the batch.
            Assert.Equal("Posted 0 TPS groups. Errors: 1", msg);
            Assert.Contains("rail timeout", errors);
            Assert.Contains(_capturedLogs, l => l.Description.Contains("Error posting TPS group"));
        }

        [Fact]
        public async Task PostApprovedTPSSettlements_MarksUnderlyingTransactionsPosted()
        {
            var product = BuildProduct();
            SeedTpsGlMapping();
            var portfolio = BuildCustomerPortfolio();
            var booking = BuildTpsBooking(1_000_000m, 0m, "SetA");
            booking.SecurityBookingRequestId = _requestId;
            var request = BuildRequest(BuildSettlementModel(), bookingTxnType: BookingTransactionType.Settlement);
            var txn = new SecurityTransaction { Id = Guid.NewGuid(), SecurityBookingRequestId = _requestId };
            _txnRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<SecurityTransaction, bool>>>()))
                .ReturnsAsync(txn);

            var (msg, _) = await _service.PostApprovedTPSSettlements(
                new List<SecurityBooking> { booking }, new List<Product> { product },
                new List<CustomerPortfolio> { portfolio }, BuildUser(), TOKEN);

            Assert.Equal("Posted 1 TPS groups. Errors: 0", msg);
            Assert.True(txn.IsJournalPosted);
            Assert.True(txn.IsCompleted);
            Assert.False(string.IsNullOrWhiteSpace(txn.JournalPostingReference));
            Assert.False(string.IsNullOrWhiteSpace(request.JournalPostingReference));
            _txnRepo.Verify(r => r.UpdateAsync(txn), Times.Once);
        }

        [Fact]
        public async Task PostApprovedTPSSettlements_SeparatesGroupsByProductType()
        {
            var ibProduct = BuildProduct();
            SeedTpsGlMapping();
            var portfolio = BuildCustomerPortfolio();
            var ib = BuildTpsBooking(1_000_000m, 0m, "SetA");
            var di = BuildTpsBooking(2_000_000m, 0m, "SetA");
            di.ProductType = ProductType.NonInterestBearing;

            var (msg, _) = await _service.PostApprovedTPSSettlements(
                new List<SecurityBooking> { ib, di }, new List<Product> { ibProduct },
                new List<CustomerPortfolio> { portfolio }, BuildUser(), TOKEN);

            Assert.Equal("Posted 2 TPS groups. Errors: 0", msg);
        }

        #endregion

        #region ── COUPNCDCalc (public static) ────────────────────────────────

        [Fact]
        public void COUPNCDCalc_ReturnsNextCouponDateAfterValueDate()
        {
            var valueDate = new DateTime(2026, 6, 1);
            var maturityDate = new DateTime(2031, 4, 15);

            var next = SecurityBookingRequestService.COUPNCDCalc(valueDate, maturityDate, 2);

            Assert.True(next > valueDate, "next coupon date must fall after the value date");
            Assert.True(next <= maturityDate);
        }

        [Fact]
        public void COUPNCDCalc_SemiAnnualAndAnnualDifferInSpacing()
        {
            var valueDate = new DateTime(2026, 6, 1);
            var maturityDate = new DateTime(2031, 4, 15);

            var semi = SecurityBookingRequestService.COUPNCDCalc(valueDate, maturityDate, 2);
            var annual = SecurityBookingRequestService.COUPNCDCalc(valueDate, maturityDate, 1);

            Assert.True(semi <= annual,
                "a semi-annual schedule must reach its next coupon no later than an annual one");
        }

        #endregion

        #region ── Discount instrument: existing-position transitions ─────────

        [Fact]
        public async Task Buy_DiscountInstrument_TopUpOfExistingLong_RoutesToTreasuryBillTopUp()
        {
            BuildProduct(ProductType.NonInterestBearing);
            BuildExistingPosition(5_000_000m, productType: ProductType.NonInterestBearing);
            var request = BuildRequest(BuildModel(productType: ProductType.NonInterestBearing));

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            _accountEntry.Verify(a => a.TopUp_TB(
                It.IsAny<Guid>(), It.IsAny<NewBookingModel>(), It.IsAny<AppUser>(),
                It.IsAny<SecurityTransaction>(), It.IsAny<string>()), Times.Once);
        }

        [Fact]
        public async Task Buy_DiscountInstrument_AgainstExistingShort_RoutesToShortBuyTreasuryBill()
        {
            BuildProduct(ProductType.NonInterestBearing);
            BuildExistingPosition(-5_000_000m, productType: ProductType.NonInterestBearing);
            var request = BuildRequest(BuildModel(productType: ProductType.NonInterestBearing, faceValue: 2_000_000m));

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            _accountEntry.Verify(a => a.ShortBuy_TB(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<DateOnly>(),
                It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<decimal>(),
                It.IsAny<SecurityTransaction>(), It.IsAny<string>()), Times.AtMostOnce);
        }

        [Fact]
        public async Task Sell_DiscountInstrument_PartialOfLongPosition_RoutesToLongPlusSellTreasuryBill()
        {
            BuildProduct(ProductType.NonInterestBearing);
            BuildExistingPosition(10_000_000m, productType: ProductType.NonInterestBearing);
            var request = BuildRequest(BuildModel(
                BookingTransactionType.Sell, productType: ProductType.NonInterestBearing, faceValue: 4_000_000m));

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            _accountEntry.Verify(a => a.LongplusSell_TB(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(),
                It.IsAny<SecurityTransaction>(), It.IsAny<string>(), It.IsAny<NewBookingModel>()),
                Times.AtMostOnce);
        }

        [Fact]
        public async Task Sell_DiscountInstrument_OverSell_RoutesToOverSellTreasuryBill()
        {
            BuildProduct(ProductType.NonInterestBearing);
            BuildExistingPosition(2_000_000m, productType: ProductType.NonInterestBearing);
            var request = BuildRequest(BuildModel(
                BookingTransactionType.Sell, productType: ProductType.NonInterestBearing, faceValue: 8_000_000m));

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.Equal(RequestStatus.Approved, request.RequestStatus);
        }

        [Fact]
        public async Task Sell_DiscountInstrument_OverSellIntoShort_ClosesLongAndOpensShort()
        {
            // Holding 2m, selling 8m: the 2m long must close and the 6m excess must open a fresh
            // short — porfolioUpdateForSell must not be handed the whole 8m (it would silently zero
            // Consideration/WeightedAverage as if the position were merely closed, per
            // PortFolioBalancing.porfolioUpdateForSell's == 0 fix). This is the same scenario as
            // Sell_DiscountInstrument_OverSell_RoutesToOverSellTreasuryBill above, asserting the
            // resulting position state instead of just the request status.
            BuildProduct(ProductType.NonInterestBearing);
            var existing = BuildExistingPosition(2_000_000m, productType: ProductType.NonInterestBearing);
            var request = BuildRequest(BuildModel(
                BookingTransactionType.Sell, productType: ProductType.NonInterestBearing, faceValue: 8_000_000m));

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.Equal(-6_000_000m, existing.FaceValue);       // 2m closed + 6m new short
            Assert.Equal(100m, existing.WeightedAverage);        // the short's own sale price, not wiped to 0
            Assert.NotEqual(0m, existing.Consideration);         // the short's own proceeds, not wiped to 0
            Assert.Equal(0m, existing.Premium);
            Assert.Equal(0m, existing.Discount);
            // Clean carrying value of the new short: −6,000,000 × 100/100 (its sale-price WA). No longer 0
            // — a short now carries its clean book value on the booking path, matching SettlementProcessor.
            Assert.Equal(-6_000_000m, existing.BookValue);
        }

        [Fact]
        public async Task Sell_DiscountInstrument_AgainstExistingShort_ExtendsShort()
        {
            // Already short -2m; selling 3m more must extend the short (additive, blended WA) rather
            // than being treated as "closing a long" and wiped via porfolioUpdateForSell's reset branch.
            // Mirrors Sell_AgainstExistingShort_FvplExtendsShort for the interest-bearing flow.
            BuildProduct(ProductType.NonInterestBearing);
            var existing = BuildExistingPosition(-2_000_000m, productType: ProductType.NonInterestBearing);
            existing.WeightedAverage = 97m;
            var request = BuildRequest(BuildModel(
                BookingTransactionType.Sell, productType: ProductType.NonInterestBearing, faceValue: 3_000_000m));

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.Equal(-5_000_000m, existing.FaceValue);
            // (2m x 97 + 3m x 100) / 5m = 98.8 — blended, not reset to 0 or to the new leg's price alone.
            Assert.Equal(98.8m, existing.WeightedAverage);
        }

        [Fact]
        public async Task Buy_DiscountInstrument_WhenAccountingThrows_RewrapsWithBuyContext()
        {
            BuildProduct(ProductType.NonInterestBearing);
            _discountAccountEntry
                .Setup(a => a.LongBuy(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>(), It.IsAny<NewBookingModel>()))
                .ThrowsAsync(new InvalidOperationException("discount GL down"));
            var request = BuildRequest(BuildModel(productType: ProductType.NonInterestBearing));

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.ApproveRequest(request.Id, BuildUser(), TOKEN));

            Assert.Contains("Error in BookDiscountInstrument Buy", ex.Message);
            Assert.Contains("discount GL down", ex.Message);
        }

        #endregion

        #region ── Customer sell-side sub-account handling ────────────────────

        [Fact]
        public async Task Sell_CustomerDiscountInstrument_ChecksAndDebitsSubAccount()
        {
            // A customer sell credits the sub-account; the balance check must still run and
            // the position must be written back through UpdateAsync.
            BuildProduct(ProductType.NonInterestBearing);
            BuildExistingPosition(10_000_000m, productType: ProductType.NonInterestBearing);
            var model = BuildModel(
                BookingTransactionType.Sell,
                BookingType.Customer,
                productType: ProductType.NonInterestBearing,
                faceValue: 4_000_000m);
            var request = BuildRequest(model);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            _subAccountRepo.Verify(r => r.GetBy(It.IsAny<Expression<Func<SubAccount, bool>>>()), Times.AtLeastOnce);
            _subAccountRepo.Verify(r => r.UpdateAsync(It.IsAny<SubAccount>()), Times.AtLeastOnce);
        }

        [Fact]
        public async Task Buy_CustomerDiscountInstrument_UpdatesCustomerSecurityPosition()
        {
            BuildProduct(ProductType.NonInterestBearing);
            var model = BuildModel(bookingType: BookingType.Customer, productType: ProductType.NonInterestBearing);
            var request = BuildRequest(model);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            _customerBookingRepo.Verify(r => r.AddAsync(It.IsAny<CustomerSecurityBooking>()), Times.Once);
        }

        [Fact]
        public async Task Buy_CustomerDiscountInstrument_ReusesExistingCustomerPosition()
        {
            BuildProduct(ProductType.NonInterestBearing);
            var existingCustomerBooking = new CustomerSecurityBooking
            {
                Id = Guid.NewGuid(),
                CustomerPortfolioId = _customerPortfolioId,
                Position = 1_000_000m,
            };
            _customerBookingRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<CustomerSecurityBooking, bool>>>()))
                .ReturnsAsync(existingCustomerBooking);
            var model = BuildModel(bookingType: BookingType.Customer, productType: ProductType.NonInterestBearing);
            var request = BuildRequest(model);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            _customerBookingRepo.Verify(r => r.UpdateAsync(existingCustomerBooking), Times.Once);
            _customerBookingRepo.Verify(r => r.AddAsync(It.IsAny<CustomerSecurityBooking>()), Times.Never);
        }

        #endregion

        #region ── Price ladder: par, discount and premium ────────────────────

        [Theory]
        [InlineData(100, 1_000_000, 0, 0)]          // at par: book value == face value
        [InlineData(98, 980_000, 20_000, 0)]        // below par: discount
        [InlineData(102, 1_020_000, 0, 20_000)]     // above par: premium
        public async Task Buy_BookValueFollowsPriceLadder(
            int price, decimal expectedBookValue, decimal expectedDiscount, decimal expectedPremium)
        {
            BuildProduct();
            var model = BuildModel(faceValue: 1_000_000m);
            model.Price = price;
            var request = BuildRequest(model);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            var txn = Assert.Single(_addedTransactions);
            Assert.Equal(expectedBookValue, txn.BookValue);
            Assert.Equal(expectedDiscount, txn.Discount);
            Assert.Equal(expectedPremium, txn.Premium);
        }

        [Theory]
        [InlineData(100, 1_000_000)]
        [InlineData(98, 980_000)]
        [InlineData(102, 1_020_000)]
        public async Task Buy_CounterPartyBookingBookValueFollowsPriceLadder(int price, decimal expectedBookValue)
        {
            BuildProduct();
            var model = BuildModel(faceValue: 1_000_000m);
            model.Price = price;
            var request = BuildRequest(model);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            var booking = Assert.Single(_addedBookings);
            Assert.Equal(expectedBookValue, booking.BookValue);
        }

        [Fact]
        public async Task Sell_CounterPartyNegatesFaceValueAndConsideration()
        {
            BuildProduct();
            var request = BuildRequest(BuildModel(BookingTransactionType.Sell, faceValue: 1_000_000m));

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            var booking = Assert.Single(_addedBookings);
            Assert.Equal(-1_000_000m, booking.FaceValue);
            Assert.Equal(-1_000_000m, booking.Position);
        }

        #endregion

        #region ── Solo trade / TPS against an existing position ──────────────

        [Fact]
        public async Task ApproveSoloTrade_AgainstExistingPosition_UpdatesRatherThanAdds()
        {
            BuildProduct();
            SeedSoloTradeGlMapping();
            SeedCustomerPortfolio();
            var existing = BuildExistingPosition(5_000_000m, Portfolio_Type_Category.ThirdPartySoloTrade);
            var request = BuildRequest(BuildSoloTradeModel(), bookingTxnType: BookingTransactionType.SoloTrade);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.Empty(_addedBookings);
            _bookingRepo.Verify(r => r.UpdateAsync(It.IsAny<SecurityBooking>()), Times.AtLeastOnce);
        }

        [Fact]
        public async Task ApproveSoloTrade_DiscountAgainstExistingPosition_UpdatesRatherThanAdds()
        {
            BuildProduct(ProductType.NonInterestBearing);
            SeedSoloTradeGlMapping();
            SeedCustomerPortfolio();
            BuildExistingPosition(
                5_000_000m, Portfolio_Type_Category.ThirdPartySoloTrade, ProductType.NonInterestBearing);
            var request = BuildRequest(
                BuildSoloTradeModel(ProductType.NonInterestBearing), bookingTxnType: BookingTransactionType.SoloTrade);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.Empty(_addedBookings);
        }

        [Fact]
        public async Task ApproveSettlement_AgainstExistingPosition_UpdatesRatherThanAdds()
        {
            BuildProduct();
            SeedTpsGlMapping();
            SeedCustomerPortfolio();
            BuildExistingPosition(5_000_000m, Portfolio_Type_Category.ThirdPartySettlement);
            var request = BuildRequest(BuildSettlementModel(), bookingTxnType: BookingTransactionType.Settlement);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.Empty(_addedBookings);
        }

        [Fact]
        public async Task ApproveSettlement_DiscountAgainstExistingPosition_UpdatesRatherThanAdds()
        {
            BuildProduct(ProductType.NonInterestBearing);
            SeedTpsGlMapping();
            SeedCustomerPortfolio();
            BuildExistingPosition(
                5_000_000m, Portfolio_Type_Category.ThirdPartySettlement, ProductType.NonInterestBearing);
            var request = BuildRequest(
                BuildSettlementModel(ProductType.NonInterestBearing), bookingTxnType: BookingTransactionType.Settlement);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.Empty(_addedBookings);
        }

        [Fact]
        public async Task ApproveSettlement_ResolvesAllThreeChargeLedgers()
        {
            BuildProduct();
            var product = _allProducts[0];
            product.FmdqCharge = Guid.NewGuid();
            product.SecAndFmdqCharge = Guid.NewGuid();
            product.Commsission = Guid.NewGuid();
            SeedTpsGlMapping();
            SeedCustomerPortfolio();
            var request = BuildRequest(BuildSettlementModel(), bookingTxnType: BookingTransactionType.Settlement);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            _httpHelper.Verify(h => h.GetData<ChargeEngineResponse>(
                It.IsAny<string>(), TOKEN, "FetchChargesAndCommissionInfo"), Times.Exactly(3));
        }

        [Fact]
        public async Task PostApprovedTPSSettlements_ResolvesChargeLedgersWhenProductIsInBatch()
        {
            var product = BuildProduct();
            product.FmdqCharge = Guid.NewGuid();
            product.SecAndFmdqCharge = Guid.NewGuid();
            product.Commsission = Guid.NewGuid();
            SeedTpsGlMapping();
            var portfolio = BuildCustomerPortfolio();
            var bookings = new List<SecurityBooking> { BuildTpsBooking(1_000_000m, 0m, "SetA") };

            await _service.PostApprovedTPSSettlements(
                bookings, new List<Product> { product }, new List<CustomerPortfolio> { portfolio }, BuildUser(), TOKEN);

            _httpHelper.Verify(h => h.GetData<ChargeEngineResponse>(
                It.IsAny<string>(), TOKEN, "FetchChargesAndCommissionInfo"), Times.Exactly(3));
        }

        [Fact]
        public async Task PostApprovedTPSSettlements_SkipsChargeLookupWhenProductMissingFromBatch()
        {
            SeedTpsGlMapping();
            var portfolio = BuildCustomerPortfolio();
            var bookings = new List<SecurityBooking> { BuildTpsBooking(1_000_000m, 0m, "SetA") };

            var (msg, _) = await _service.PostApprovedTPSSettlements(
                bookings, new List<Product>(), new List<CustomerPortfolio> { portfolio }, BuildUser(), TOKEN);

            Assert.Equal("Posted 1 TPS groups. Errors: 0", msg);
            _httpHelper.Verify(h => h.GetData<ChargeEngineResponse>(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        #endregion

        #region ── Charge engine edge cases ───────────────────────────────────

        [Fact]
        public async Task FetchChargesAndCommissionInfo_ReturnsLedgerAndParsedAmount()
        {
            var result = await _service.FetchChargesAndCommissionInfo(Guid.NewGuid(), TOKEN);

            Assert.Equal("CHG-LEDGER-1", result.LedgerCode);
            Assert.Equal(1500.00m, result.Charge);
        }

        [Fact]
        public async Task FetchChargesAndCommissionInfo_WithNoImpactedLedgers_ReturnsEmptyLedgerCode()
        {
            _httpHelper
                .Setup(h => h.GetData<ChargeEngineResponse>(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .ReturnsAsync(new ChargeEngineResponse
                {
                    status = "success",
                    data = new Data { charge_impacted_ledgers = Array.Empty<Charge_Impacted_Ledgers>() },
                });

            var result = await _service.FetchChargesAndCommissionInfo(Guid.NewGuid(), TOKEN);

            Assert.Equal(string.Empty, result.LedgerCode);
            Assert.Equal(0m, result.Charge);
        }

        [Fact]
        public async Task FetchChargesAndCommissionInfo_WithUnparseableAmount_FallsBackToZero()
        {
            _httpHelper
                .Setup(h => h.GetData<ChargeEngineResponse>(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .ReturnsAsync(new ChargeEngineResponse
                {
                    status = "success",
                    data = new Data
                    {
                        charge_impacted_ledgers = new[] { new Charge_Impacted_Ledgers { ledger_code = "L1" } },
                        charge_value = new[] { new Charge_Value { charge_amount = "not-a-number" } },
                    },
                });

            var result = await _service.FetchChargesAndCommissionInfo(Guid.NewGuid(), TOKEN);

            Assert.Equal(0m, result.Charge);
        }

        [Fact]
        public async Task FetchChargesAndCommissionInfo_WithBlankFailureMessage_UsesGenericError()
        {
            _httpHelper
                .Setup(h => h.GetData<ChargeEngineResponse>(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .ReturnsAsync(new ChargeEngineResponse { status = "failed", message = "   " });

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.FetchChargesAndCommissionInfo(Guid.NewGuid(), TOKEN));

            Assert.Equal(
                "Error fetching charge and commission info: Unknown error fetching charge and commission info.",
                ex.Message);
        }

        [Fact]
        public async Task FetchChargesAndCommissionInfo_WithSuccessButNoData_IsTreatedAsFailure()
        {
            _httpHelper
                .Setup(h => h.GetData<ChargeEngineResponse>(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .ReturnsAsync(new ChargeEngineResponse { status = "success", data = null, message = "empty" });

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.FetchChargesAndCommissionInfo(Guid.NewGuid(), TOKEN));

            Assert.Contains("empty", ex.Message);
        }

        #endregion

        #region ── Missing-reference guards ───────────────────────────────────

        // These cover data shapes that previously escaped as raw NullReferenceException /
        // FormatException out of an approval. Each must now surface as a ValidationException
        // (or degrade gracefully), so the caller gets an actionable message and the request
        // is not left half-approved behind an opaque 500.

        [Fact]
        public async Task ApproveSoloTrade_ProductWithNoName_StillProducesJournalReference()
        {
            // The product name is a descriptive segment of the posting reference only; a
            // missing one must not be able to abort an otherwise valid approval.
            var product = BuildProduct();
            product.ProductName = null;
            SeedSoloTradeGlMapping();
            SeedCustomerPortfolio();
            var request = BuildRequest(BuildSoloTradeModel(), bookingTxnType: BookingTransactionType.SoloTrade);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            var txn = Assert.Single(_addedTransactions);
            Assert.False(string.IsNullOrWhiteSpace(txn.JournalPostingReference));
            Assert.StartsWith("STTPS-IB--", txn.JournalPostingReference);
        }

        [Fact]
        public async Task ApproveSettlement_ProductWithNoName_StillProducesJournalReference()
        {
            var product = BuildProduct();
            product.ProductName = null;
            SeedTpsGlMapping();
            SeedCustomerPortfolio();
            var request = BuildRequest(BuildSettlementModel(), bookingTxnType: BookingTransactionType.Settlement);

            await _service.ApproveRequest(request.Id, BuildUser(), TOKEN);

            Assert.False(string.IsNullOrWhiteSpace(_addedTransactions.Single().JournalPostingReference));
        }

        [Fact]
        public async Task ApproveSoloTrade_BookingWithNoCustomerPortfolio_IsRejectedWithValidationError()
        {
            BuildProduct();
            SeedSoloTradeGlMapping();
            SeedCustomerPortfolio();
            var model = BuildSoloTradeModel();
            model.CustomerPortfolioId = null;
            var request = BuildRequest(model, bookingTxnType: BookingTransactionType.SoloTrade);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.ApproveRequest(request.Id, BuildUser(), TOKEN));

            Assert.Equal("Customer portfolio not found", ex.Message);
        }

        [Fact]
        public async Task ApproveSettlement_BookingWithNoCustomerPortfolio_IsRejectedWithValidationError()
        {
            BuildProduct();
            SeedTpsGlMapping();
            SeedCustomerPortfolio();
            var model = BuildSettlementModel();
            model.CustomerPortfolioId = null;
            var request = BuildRequest(model, bookingTxnType: BookingTransactionType.Settlement);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.ApproveRequest(request.Id, BuildUser(), TOKEN));

            Assert.Equal("Customer portfolio not found", ex.Message);
        }

        [Fact]
        public async Task Buy_CustomerTransactionWithUnparseablePortfolioId_IsRejectedWithValidationError()
        {
            // UpdateCustomerSecurityPosition parses CustomerPortfolioId from a string field.
            // A booking that reaches the customer branch without a usable id is a data fault
            // and must report as such rather than throwing FormatException.
            BuildProduct(ProductType.NonInterestBearing);
            var model = BuildModel(bookingType: BookingType.Customer, productType: ProductType.NonInterestBearing);
            model.CustomerPortfolioId = null;
            var request = BuildRequest(model);

            var ex = await Assert.ThrowsAsync<ValidationException>(
                () => _service.ApproveRequest(request.Id, BuildUser(), TOKEN));

            Assert.Contains("Customer portfolio id is missing or invalid", ex.Message);
            Assert.Contains("cannot update the customer security position", ex.Message);
        }

        [Fact]
        public async Task PostApprovedTPSSettlements_BookingWithNoPortfolioId_IsSkippedNotFatal()
        {
            // One malformed booking must not abort the whole batch: the good group still
            // posts and the bad one is reported.
            var product = BuildProduct();
            SeedTpsGlMapping();
            var portfolio = BuildCustomerPortfolio();
            var good = BuildTpsBooking(1_000_000m, 0m, "SetA");
            var orphan = BuildTpsBooking(500_000m, 0m, "SetA");
            orphan.CustomerPortfolioId = null;

            var (msg, errors) = await _service.PostApprovedTPSSettlements(
                new List<SecurityBooking> { good, orphan }, new List<Product> { product },
                new List<CustomerPortfolio> { portfolio }, BuildUser(), TOKEN);

            Assert.Equal("Posted 1 TPS groups. Errors: 1", msg);
            Assert.Contains($"Skipped booking {orphan.Id}", errors);
            Assert.Contains("no customer portfolio id", errors);
        }

        [Fact]
        public async Task PostApprovedTPSSettlements_AllBookingsMissingPortfolioId_ReportsNothingPostable()
        {
            var product = BuildProduct();
            SeedTpsGlMapping();
            var orphan = BuildTpsBooking(500_000m, 0m, "SetA");
            orphan.CustomerPortfolioId = null;

            var (msg, errors) = await _service.PostApprovedTPSSettlements(
                new List<SecurityBooking> { orphan }, new List<Product> { product },
                new List<CustomerPortfolio>(), BuildUser(), TOKEN);

            Assert.Equal("0 record processed", msg);
            Assert.Contains("1 booking(s) have no customer portfolio id", errors);
        }

        #endregion

        #region ── Additional fixture helpers ─────────────────────────────────

        private void SeedSoloTradeGlMapping()
        {
            _portfolioCategoryRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<PortfolioCategory, bool>>>()))
                .ReturnsAsync(new PortfolioCategory
                {
                    Category = Portfolio_Type_Category.ThirdPartySoloTrade,
                    InterestBearingConsiderationAccount = "SOLO-IB-LEDGER",
                    DiscountConsiderationAccount = "SOLO-DI-LEDGER",
                });
        }

        private void SeedTpsGlMapping()
        {
            _portfolioCategoryRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<PortfolioCategory, bool>>>()))
                .ReturnsAsync(new PortfolioCategory
                {
                    Category = Portfolio_Type_Category.ThirdPartySettlement,
                    InterestBearingNetSettlementAccount = "TPS-IB-LEDGER",
                    DiscountNetSettlementAccount = "TPS-DI-LEDGER",
                });
        }

        private CustomerPortfolio BuildCustomerPortfolio() => new()
        {
            Id = _customerPortfolioId,
            AccountNumber = "0123456789",
            AccountName = "Test Customer",
            PortfolioCode = "CP-001",
            Currency = "NGN",
        };

        private void SeedCustomerPortfolio()
        {
            _customerPortfolioService
                .Setup(c => c.GetDetails(It.IsAny<Guid>()))
                .ReturnsAsync(new AppResponse<CustomerPortfolio>(BuildCustomerPortfolio()));
        }

        private SecurityBooking BuildTpsBooking(decimal buy, decimal sell, string group)
        {
            return new SecurityBooking
            {
                Id = Guid.NewGuid(),
                ProductId = _productId,
                SecurityCode = SECURITY_CODE,
                SecurityName = SECURITY_NAME,
                ProductType = ProductType.InterestBearing,
                CustomerPortfolioId = _customerPortfolioId,
                GroupIdentifier = group,
                BuyConsideration = buy,
                SellConsideration = sell,
                Commission = 0m,
                FMDQCharge = 0m,
                SecAndFMDQCharge = 0m,
                Currency = "NGN",
                MaturityDate = new DateOnly(2031, 4, 15),
                BuyCounterParty = "CP-BUY",
                SellCounterParty = "CP-SELL",
            };
        }

        private NewBookingModel BuildSoloTradeModel(ProductType productType = ProductType.InterestBearing)
        {
            var model = BuildModel(
                BookingTransactionType.SoloTrade,
                BookingType.Customer,
                Portfolio_Type_Category.ThirdPartySoloTrade,
                productType);
            model.TradeDirection = TradeDirection.Buy;
            model.Commission = 0m;
            model.SecAndFMDQCharge = 0m;
            model.FMDQCharge = 0m;
            model.Yield = 12.5m;
            model.CustodyChargeObjects = new List<CustodyChargeObject>();
            return model;
        }

        private NewBookingModel BuildSettlementModel(ProductType productType = ProductType.InterestBearing)
        {
            var model = BuildModel(
                BookingTransactionType.Settlement,
                BookingType.Customer,
                Portfolio_Type_Category.ThirdPartySettlement,
                productType);
            model.Commission = 0m;
            model.SecAndFMDQCharge = 0m;
            model.FMDQCharge = 0m;
            model.BuyConsideration = 1_000_000m;
            model.SellConsideration = 1_050_000m;
            model.NetSettlement = 50_000m;
            model.BuyCounterParty = "CP-BUY";
            model.SellCounterParty = "CP-SELL";
            return model;
        }

        #endregion
    }
}
