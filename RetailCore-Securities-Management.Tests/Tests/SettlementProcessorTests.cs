using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.AccountEntryFeature;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model;
using RetailCore_Securities_Management.Service.Features.CustomerTradeFeature;
using RetailCore_Securities_Management.Service.Features.EirRecomputeFeature;
using RetailCore_Securities_Management.Service.Features.EocLogFeature;
using RetailCore_Securities_Management.Service.Features.EodStageFeature;
using RetailCore_Securities_Management.Service.Features.LoginFeature;
using Settlement_Processor.Service;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using Xunit;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// Unit tests for <see cref="SettlementProcessor"/> — the EOD engine that settles
    /// future-dated trades on their value date and posts the GL journals that trade booking
    /// deliberately deferred. SecurityBookingRequestServiceTests asserts the booking side
    /// leaves those trades with IsJournalPosted == false; these cover the other half of
    /// that handoff.
    ///
    /// ── Why a real DbContext here, unlike the other job tests ───────────────────────
    /// This is the only EOD job that takes a concrete SecurityDbContext rather than
    /// repositories alone: Step 1 takes a Postgres advisory lock through a raw connection,
    /// and each bucket runs inside a real DB transaction. Both need a *relational*
    /// provider — EF's in-memory provider throws outright on GetDbConnection() — so the
    /// fixture runs the genuine SecurityDbContext over in-memory SQLite.
    ///
    /// Two shims make the production SQL run unmodified: SQLite has no pg_try_advisory_lock
    /// or pg_advisory_unlock, so they are registered as custom scalar functions. The lock
    /// result is read with Convert.ToBoolean in production precisely because the scalar's
    /// CLR type is provider-dependent (Boolean on Postgres, Int64 here).
    ///
    /// Everything else is mocked. IAccountEntry invocations are recorded in
    /// <see cref="_glCalls"/>: these tests assert WHICH journal entry point fires for a
    /// given trade/portfolio/position shape — that routing is the logic under test. The
    /// arithmetic inside those entries is covered by the AccountEntry tests.
    /// </summary>
    public class SettlementProcessorTests : IDisposable
    {
        private const string SECURITY_CODE = "FGN-2031-04";
        private readonly DateOnly _businessDate = new(2026, 9, 14);

        private readonly Guid _bookingId = Guid.NewGuid();
        private readonly Guid _productId = Guid.NewGuid();
        private readonly Guid _subPortfolioId = Guid.NewGuid();

        private readonly Mock<ILogger<SettlementProcessor>> _logger = new();
        private readonly Mock<IGenericRepository<SecurityBooking>> _bookingRepo = new();
        private readonly Mock<IGenericRepository<SecurityTransaction>> _trxRepo = new();
        private readonly Mock<IGenericRepository<Product>> _productRepo = new();
        private readonly Mock<IGenericRepository<SubPortfolio>> _subPortfolioRepo = new();
        private readonly Mock<IGenericRepository<PortfolioCategory>> _glMappingRepo = new();
        private readonly Mock<IEocLogService> _eocLog = new();
        private readonly Mock<IAccountEntry> _accountEntry = new();
        private readonly Mock<ILoginService> _loginService = new();
        private readonly Mock<IEirRecomputeService> _eirRecompute = new();
        private readonly Mock<IEodStageService> _eodStage = new();
        private readonly Mock<ICustomerTradeService> _customerTradeService = new();

        private readonly List<SecurityTransaction> _allTrades = new();
        private readonly List<SecurityBooking> _allBookings = new();
        private readonly List<SubPortfolio> _allSubPortfolios = new();
        private readonly List<Product> _allProducts = new();

        private readonly List<EocActivityLogModel> _publishedLogs = new();
        private readonly List<EodStageOutcome> _stageOutcomes = new();
        private readonly List<string> _glCalls = new();

        private readonly SqliteConnection _connection;
        private readonly SecurityDbContext _dbContext;
        private readonly SettlementProcessor _processor;

        public SettlementProcessorTests()
        {
            _connection = new SqliteConnection("DataSource=:memory:");
            _connection.Open();

            // Postgres advisory-lock shims so AcquireSettlementLock's real SQL executes here.
            // Returning true models "lock granted"; ReturnsLockUnavailable() flips it.
            _connection.CreateFunction("pg_try_advisory_lock", (long key) => _lockGranted);
            _connection.CreateFunction("pg_advisory_unlock", (long key) =>
            {
                _unlockCalls++;
                return true;
            });

            var options = new DbContextOptionsBuilder<SecurityDbContext>()
                .UseSqlite(_connection)
                .Options;
            _dbContext = new SecurityDbContext(options);
            _dbContext.Database.EnsureCreated();

            WireRepositories();
            WireServices();
            WireAccountEntry();

            _processor = new SettlementProcessor(
                _logger.Object,
                _dbContext,
                _bookingRepo.Object,
                _trxRepo.Object,
                _productRepo.Object,
                _subPortfolioRepo.Object,
                _glMappingRepo.Object,
                _eocLog.Object,
                _accountEntry.Object,
                _loginService.Object,
                _eirRecompute.Object,
                _eodStage.Object,
                _customerTradeService.Object);
        }

        private bool _lockGranted = true;
        private int _unlockCalls;

        public void Dispose()
        {
            _dbContext.Dispose();
            _connection.Dispose();
        }

        #region ── Mock wiring ────────────────────────────────────────────────

        private void WireRepositories()
        {
            // Compiled-predicate lookups against shared in-memory lists: the processor queries
            // the transaction repository two different ways (the Processing guard, then the
            // eligibility sweep) and those must not cross-contaminate.
            _trxRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityTransaction, bool>>>()))
                .Returns<Expression<Func<SecurityTransaction, bool>>>(p =>
                    Task.FromResult(_allTrades.Where(p.Compile()).ToList()));
            _trxRepo
                .Setup(r => r.GetByIdAsync(It.IsAny<Guid>()))
                .Returns<Guid>(id => Task.FromResult(_allTrades.FirstOrDefault(t => t.Id == id)));
            _trxRepo.Setup(r => r.UpdateAsync(It.IsAny<SecurityTransaction>())).Returns(Task.CompletedTask);

            _bookingRepo
                .Setup(r => r.GetByIdAsync(It.IsAny<Guid>()))
                .Returns<Guid>(id => Task.FromResult(_allBookings.FirstOrDefault(b => b.Id == id)));
            _bookingRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityBooking, bool>>>()))
                .Returns<Expression<Func<SecurityBooking, bool>>>(p =>
                    Task.FromResult(_allBookings.Where(p.Compile()).ToList()));
            _bookingRepo.Setup(r => r.UpdateAsync(It.IsAny<SecurityBooking>())).Returns(Task.CompletedTask);

            _subPortfolioRepo
                .Setup(r => r.GetByIdAsync(It.IsAny<Guid>()))
                .Returns<Guid>(id => Task.FromResult(_allSubPortfolios.FirstOrDefault(s => s.Id == id)));
            _subPortfolioRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SubPortfolio, bool>>>()))
                .Returns<Expression<Func<SubPortfolio, bool>>>(p =>
                    Task.FromResult(_allSubPortfolios.Where(p.Compile()).ToList()));
            _subPortfolioRepo.Setup(r => r.UpdateAsync(It.IsAny<SubPortfolio>())).Returns(Task.CompletedTask);

            _productRepo
                .Setup(r => r.GetByIdAsync(It.IsAny<Guid>()))
                .Returns<Guid>(id => Task.FromResult(_allProducts.FirstOrDefault(p => p.Id == id)));

            _glMappingRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<PortfolioCategory, bool>>>()))
                .ReturnsAsync(new PortfolioCategory());
        }

        private void WireServices()
        {
            _eocLog
                .Setup(s => s.PublishEocActivityLog(It.IsAny<EocActivityLogModel>()))
                .Callback<EocActivityLogModel>(m => _publishedLogs.Add(m))
                .Returns(Task.CompletedTask);

            _eodStage
                .Setup(s => s.BeginStageAsync(It.IsAny<EodStage>(), It.IsAny<EocRequestModel>(), It.IsAny<DateOnly>()))
                .Returns(Task.CompletedTask);
            _eodStage
                .Setup(s => s.CompleteStageAsync(It.IsAny<EodStage>(), It.IsAny<EocRequestModel>(), It.IsAny<DateOnly>(), It.IsAny<EodStageOutcome>()))
                .Callback<EodStage, EocRequestModel, DateOnly, EodStageOutcome>((_, _, _, o) => _stageOutcomes.Add(o))
                .Returns(Task.CompletedTask);

            _eirRecompute
                .Setup(s => s.RecomputeAsync(It.IsAny<DateOnly>(), It.IsAny<string>(), It.IsAny<EocRequestModel>()))
                .ReturnsAsync(new EirRecomputeResult());

            _loginService
                .Setup(s => s.SystemUserLogin())
                .ReturnsAsync(new LoginResponse { access = "system-token" });
            _loginService
                .Setup(s => s.SystemUserLogin(It.IsAny<EocRequestModel>()))
                .ReturnsAsync(new LoginResponse { access = "system-token" });
        }

        private void WireAccountEntry()
        {
            _accountEntry.Setup(a => a.LongBuy(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>(), It.IsAny<CalcInvestmentBondResponse>()))
                .Callback(() => _glCalls.Add(nameof(IAccountEntry.LongBuy))).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.Fvoci_LongBuy(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>(), It.IsAny<CalcInvestmentBondResponse>()))
                .Callback(() => _glCalls.Add(nameof(IAccountEntry.Fvoci_LongBuy))).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.Amortised_Buy(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>(), It.IsAny<CalcInvestmentBondResponse>()))
                .Callback(() => _glCalls.Add(nameof(IAccountEntry.Amortised_Buy))).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.ShortBuy(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<DateOnly>(), It.IsAny<SecurityTransaction>(), It.IsAny<decimal>(), It.IsAny<string>()))
                .Callback(() => _glCalls.Add(nameof(IAccountEntry.ShortBuy))).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.LongplusSell(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>(), It.IsAny<SecurityBooking>()))
                .Callback(() => _glCalls.Add(nameof(IAccountEntry.LongplusSell))).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.Fvoci_LongplusSell(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>(), It.IsAny<SecurityBooking>()))
                .Callback(() => _glCalls.Add(nameof(IAccountEntry.Fvoci_LongplusSell))).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.Amortised_LongplusSell(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>(), It.IsAny<SecurityBooking>()))
                .Callback(() => _glCalls.Add(nameof(IAccountEntry.Amortised_LongplusSell))).Returns(Task.CompletedTask);
            _accountEntry.Setup(a => a.ShortSale(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<SecurityTransaction>(), It.IsAny<AppUser>(), It.IsAny<string>(), It.IsAny<CalcInvestmentBondResponse>()))
                .Callback(() => _glCalls.Add(nameof(IAccountEntry.ShortSale))).Returns(Task.CompletedTask);
        }

        #endregion

        #region ── Fixture builders ───────────────────────────────────────────

        private SecurityBooking BuildBooking(
            decimal faceValue = 10_000_000m,
            Portfolio_Type_Category portfolio = Portfolio_Type_Category.FVPL,
            MaturityProcessingStatus maturityStatus = MaturityProcessingStatus.Pending,
            DateOnly? maturityDate = null,
            Guid? subPortfolioId = null,
            decimal unsettledFaceValue = 0m,
            decimal premium = 0m,
            decimal discount = 0m)
        {
            var booking = new SecurityBooking
            {
                Id = _bookingId,
                ProductId = _productId,
                SecurityCode = SECURITY_CODE,
                SecurityName = "FGN BOND 2031",
                Portfolio_Type_Category = portfolio,
                FaceValue = faceValue,
                Position = faceValue,
                BookValue = faceValue,
                Consideration = faceValue,
                Premium = premium,
                Discount = discount,
                UnsettledFaceValue = unsettledFaceValue,
                Currency = "NGN",
                MaturityDate = maturityDate ?? new DateOnly(2031, 4, 15),
                MaturityProcessingStatus = maturityStatus,
                SubPortfolioId = subPortfolioId ?? _subPortfolioId,
                SettlementStatus = SettlementStatus.UnSettled,
            };
            _allBookings.Add(booking);
            return booking;
        }

        private SecurityTransaction BuildTrade(
            BookingTransactionType txnType = BookingTransactionType.Buy,
            BookingType bookingType = BookingType.CouterParty,
            decimal faceValue = 1_000_000m,
            DateOnly? valueDate = null,
            bool isCompleted = true,
            bool isJournalPosted = false,
            SettlementStatus status = SettlementStatus.UnSettled,
            decimal premium = 0m,
            decimal discount = 0m,
            decimal price = 100m,
            bool isCasaCustomerTrade = false)
        {
            var trade = new SecurityTransaction
            {
                Id = Guid.NewGuid(),
                TransactionId = $"TXN-{_allTrades.Count + 1:D4}",
                SecurityBookingId = _bookingId,
                SecurityCode = SECURITY_CODE,
                SecurityName = "FGN BOND 2031",
                BookingTransactionType = txnType,
                BookingType = bookingType,
                FaceValue = faceValue,
                BookValue = faceValue,
                Consideration = faceValue,
                Premium = premium,
                Discount = discount,
                Price = price,
                ValueDate = valueDate ?? _businessDate,
                TradeDate = valueDate ?? _businessDate,
                Currency = "NGN",
                IsCompleted = isCompleted,
                IsJournalPosted = isJournalPosted,
                SettlementStatus = status,
                IsFutureTransaction = true,
                IsCasaCustomerTrade = isCasaCustomerTrade,
            };
            _allTrades.Add(trade);
            return trade;
        }

        private SubPortfolio BuildSubPortfolio(SubPortfolioStatus status = SubPortfolioStatus.Active)
        {
            var sp = new SubPortfolio
            {
                Id = _subPortfolioId,
                SubPortfolioName = "Treasury Book A",
                SubPortfolioCode = "TBA",
                Status = status,
                SubPortfolioCurrency = "NGN",
            };
            _allSubPortfolios.Add(sp);
            return sp;
        }

        private EocRequestModel BuildEocModel() => new()
        {
            eocRunId = Guid.NewGuid(),
            coreBankingDate = _businessDate.ToString("yyyy-MM-dd"),
        };

        private Task Run(EocRequestModel? model = null) => _processor.ProcessAsync(model ?? BuildEocModel());

        #endregion

        #region ── Step 1: batch lifecycle and the advisory lock ──────────────

        [Fact]
        public async Task ProcessAsync_WithEocModel_OpensAndClosesTheSettlementAndEirStage()
        {
            var model = BuildEocModel();

            await Run(model);

            _eodStage.Verify(s => s.BeginStageAsync(EodStage.SettlementAndEir, model, _businessDate), Times.Once);
            _eodStage.Verify(s => s.CompleteStageAsync(
                EodStage.SettlementAndEir, model, _businessDate, It.IsAny<EodStageOutcome>()), Times.Once);
        }

        [Fact]
        public async Task ProcessAsync_WithoutEocModel_SkipsStageTrackingAndEocPublishing()
        {
            // The cron-scheduled invocation carries no EOC context; both are silently skipped
            // rather than throwing on a null model.
            await _processor.ProcessAsync(null);

            _eodStage.Verify(s => s.BeginStageAsync(
                It.IsAny<EodStage>(), It.IsAny<EocRequestModel>(), It.IsAny<DateOnly>()), Times.Never);
            _eodStage.Verify(s => s.CompleteStageAsync(
                It.IsAny<EodStage>(), It.IsAny<EocRequestModel>(), It.IsAny<DateOnly>(), It.IsAny<EodStageOutcome>()), Times.Never);
            Assert.Empty(_publishedLogs);
        }

        [Fact]
        public async Task ProcessAsync_DerivesBusinessDateFromCoreBankingDate()
        {
            var model = BuildEocModel();
            model.coreBankingDate = "2026-03-31";

            await Run(model);

            _eodStage.Verify(s => s.BeginStageAsync(
                EodStage.SettlementAndEir, model, new DateOnly(2026, 3, 31)), Times.Once);
        }

        [Fact]
        public async Task ProcessAsync_WithUnparseableCoreBankingDate_FallsBackToToday()
        {
            var model = BuildEocModel();
            model.coreBankingDate = "not-a-date";

            await Run(model);

            _eodStage.Verify(s => s.BeginStageAsync(
                EodStage.SettlementAndEir, model, DateOnly.FromDateTime(DateTime.Now)), Times.Once);
        }

        [Fact]
        public async Task ProcessAsync_WhenAdvisoryLockIsHeldElsewhere_AbortsWithoutSettling()
        {
            // A concurrent batch already owns the lock: this run must do nothing at all —
            // no trades touched, no stage completion, no audit log.
            _lockGranted = false;
            BuildBooking();
            BuildTrade();

            await Run();

            Assert.Empty(_glCalls);
            _trxRepo.Verify(r => r.UpdateAsync(It.IsAny<SecurityTransaction>()), Times.Never);
            Assert.Empty(_publishedLogs);
            Assert.Empty(_stageOutcomes);
        }

        [Fact]
        public async Task ProcessAsync_WhenPreviousBatchLeftTradesProcessing_AbortsAndReleasesLock()
        {
            // Trades stuck in Processing mean a previous batch is still running or died
            // mid-flight. Abort — but release the advisory lock we just took, or every
            // subsequent run blocks forever.
            BuildBooking();
            BuildTrade(status: SettlementStatus.Processing);

            await Run();

            Assert.Empty(_glCalls);
            Assert.True(_unlockCalls > 0, "the advisory lock must be released when aborting");
        }

        [Fact]
        public async Task ProcessAsync_ReleasesAdvisoryLockAfterASuccessfulRun()
        {
            BuildBooking();
            BuildTrade();

            await Run();

            Assert.True(_unlockCalls > 0, "the advisory lock must be released once the batch finishes");
        }

        [Fact]
        public async Task ProcessAsync_WithNoEligibleTrades_CompletesCleanlyWithoutTouchingTheGl()
        {
            await Run();

            Assert.Empty(_glCalls);
            var outcome = Assert.Single(_stageOutcomes);
            Assert.Equal(0, outcome.Eligible);
            Assert.Equal(0, outcome.Processed);
            Assert.Single(_publishedLogs);
        }

        #endregion

        #region ── Step 3: pre-settlement validation ──────────────────────────

        [Fact]
        public async Task Validate_TradeWhoseBookingIsMissing_IsLeftUnsettledForRetry()
        {
            var trade = BuildTrade(); // no booking seeded

            await Run();

            // Validation failed before any GL post — left UnSettled (not Failed) so it stays in the
            // pending count and retries, with the reason still recorded.
            Assert.Equal(SettlementStatus.UnSettled, trade.SettlementStatus);
            Assert.Contains("BOOKING_NOT_FOUND", trade.SettlementErrorMessage);
            Assert.False(trade.IsSettlementSuccessful);
            Assert.Empty(_glCalls);
        }

        [Fact]
        public async Task Validate_TradeOnMaturedInstrument_IsLeftUnsettledForRetry()
        {
            BuildBooking(maturityDate: _businessDate.AddDays(-1));
            var trade = BuildTrade();

            await Run();

            Assert.Equal(SettlementStatus.UnSettled, trade.SettlementStatus);
            Assert.Contains("INSTRUMENT_MATURED", trade.SettlementErrorMessage);
        }

        [Fact]
        public async Task Validate_TradeOnPositionLockedByMaturityEngine_IsLeftUnsettledForRetry()
        {
            // The maturity engine locks a position while derecognising it; settling into that
            // window would change the balance it is mid-way through settling.
            BuildBooking(maturityStatus: MaturityProcessingStatus.Processing);
            var trade = BuildTrade();

            await Run();

            Assert.Equal(SettlementStatus.UnSettled, trade.SettlementStatus);
            Assert.Contains("MATURITY_PROCESSING_LOCK", trade.SettlementErrorMessage);
        }

        [Fact]
        public async Task Validate_TradeInInactiveSubPortfolio_IsLeftUnsettledForRetry()
        {
            BuildBooking();
            BuildSubPortfolio(SubPortfolioStatus.Inactive);
            var trade = BuildTrade();

            await Run();

            Assert.Equal(SettlementStatus.UnSettled, trade.SettlementStatus);
            Assert.Contains("SUB_PORTFOLIO_INACTIVE", trade.SettlementErrorMessage);
        }

        [Theory]
        [InlineData(Portfolio_Type_Category.FVOCI)]
        [InlineData(Portfolio_Type_Category.Amortized_Cost)]
        public async Task Validate_CounterPartySellExceedingPositionOutsideFvpl_IsLeftUnsettledForRetry(
            Portfolio_Type_Category portfolio)
        {
            // Shorts are only permitted in FVPL, so an over-sell elsewhere must be stopped
            // before any journal is posted.
            BuildBooking(faceValue: 1_000_000m, portfolio: portfolio);
            var trade = BuildTrade(BookingTransactionType.Sell, faceValue: 5_000_000m);

            await Run();

            Assert.Equal(SettlementStatus.UnSettled, trade.SettlementStatus);
            Assert.Contains("INSUFFICIENT_POSITION", trade.SettlementErrorMessage);
            Assert.Empty(_glCalls);
        }

        [Fact]
        public async Task Validate_CounterPartySellExceedingPositionInFvpl_IsAllowedThrough()
        {
            // FVPL may go short, so the same shape that fails for FVOCI/HTM settles here.
            BuildBooking(faceValue: 1_000_000m, portfolio: Portfolio_Type_Category.FVPL);
            var trade = BuildTrade(BookingTransactionType.Sell, faceValue: 5_000_000m);

            await Run();

            Assert.Equal(SettlementStatus.Settled, trade.SettlementStatus);
        }

        [Fact]
        public async Task Validate_SkippedTradesAreCountedAndReportedOnTheStage()
        {
            BuildBooking(maturityDate: _businessDate.AddDays(-1));
            BuildTrade();
            BuildTrade();

            await Run();

            var outcome = Assert.Single(_stageOutcomes);
            Assert.Equal(2, outcome.Eligible);
            Assert.Equal(2, outcome.Skipped);
            Assert.Equal(0, outcome.Processed);
        }

        #endregion

        #region ── Steps 5-10: settling a bucket ──────────────────────────────

        [Fact]
        public async Task Settle_CounterPartyBuy_MarksTradeSettledAndJournalPosted()
        {
            BuildBooking();
            var trade = BuildTrade();

            await Run();

            Assert.Equal(SettlementStatus.Settled, trade.SettlementStatus);
            Assert.True(trade.IsSettlementSuccessful);
            Assert.True(trade.IsJournalPosted);
            Assert.False(trade.IsFutureTransaction);
            Assert.Equal(_businessDate, trade.SettleDate);
        }

        [Fact]
        public async Task Settle_FinalisesTheHoldingAndStampsSettlementRemark()
        {
            var booking = BuildBooking();
            BuildTrade();

            await Run();

            Assert.Equal(SettlementStatus.Settled, booking.SettlementStatus);
            Assert.Equal(_businessDate, booking.SettleDate);
            Assert.True(booking.IsSettlementFinalized);
            Assert.Contains("settled 1 trades", booking.SettlementRemark);
        }

        [Fact]
        public async Task Settle_ReportsSettledCountOnStageAndActivityLog()
        {
            BuildBooking();
            BuildTrade();
            BuildTrade();

            await Run();

            var outcome = Assert.Single(_stageOutcomes);
            Assert.Equal(2, outcome.Eligible);
            Assert.Equal(2, outcome.Processed);
            Assert.Equal(0, outcome.Failed);

            var log = Assert.Single(_publishedLogs);
            Assert.Equal("Completed", log.ActivityStatus);
            Assert.True(log.IsSuccess);
            Assert.Equal(2, log.TotalSuccessful);
        }

        #endregion

        #region ── Journal routing (which GL entry point fires) ───────────────

        [Theory]
        [InlineData(Portfolio_Type_Category.FVPL, nameof(IAccountEntry.LongBuy))]
        [InlineData(Portfolio_Type_Category.FVOCI, nameof(IAccountEntry.Fvoci_LongBuy))]
        [InlineData(Portfolio_Type_Category.Amortized_Cost, nameof(IAccountEntry.Amortised_Buy))]
        public async Task Journal_CounterPartyBuy_RoutesByPortfolioType(
            Portfolio_Type_Category portfolio, string expected)
        {
            BuildBooking(portfolio: portfolio);
            BuildTrade();

            await Run();

            Assert.Equal(new[] { expected }, _glCalls);
        }

        [Theory]
        [InlineData(Portfolio_Type_Category.FVPL, nameof(IAccountEntry.LongplusSell))]
        [InlineData(Portfolio_Type_Category.FVOCI, nameof(IAccountEntry.Fvoci_LongplusSell))]
        [InlineData(Portfolio_Type_Category.Amortized_Cost, nameof(IAccountEntry.Amortised_LongplusSell))]
        public async Task Journal_CounterPartySellWithinPosition_RoutesByPortfolioType(
            Portfolio_Type_Category portfolio, string expected)
        {
            BuildBooking(faceValue: 10_000_000m, portfolio: portfolio);
            BuildTrade(BookingTransactionType.Sell, faceValue: 4_000_000m);

            await Run();

            Assert.Equal(new[] { expected }, _glCalls);
        }

        [Fact]
        public async Task Journal_FvplSellExceedingPosition_RoutesToShortSale()
        {
            BuildBooking(faceValue: 1_000_000m, portfolio: Portfolio_Type_Category.FVPL);
            BuildTrade(BookingTransactionType.Sell, faceValue: 5_000_000m);

            await Run();

            Assert.Equal(new[] { nameof(IAccountEntry.ShortSale) }, _glCalls);
        }

        [Fact]
        public async Task Journal_FvplSellAgainstAlreadyShortPosition_RoutesToShortSale()
        {
            BuildBooking(faceValue: -2_000_000m, portfolio: Portfolio_Type_Category.FVPL);
            BuildTrade(BookingTransactionType.Sell, faceValue: 1_000_000m);

            await Run();

            Assert.Equal(new[] { nameof(IAccountEntry.ShortSale) }, _glCalls);
        }

        [Fact]
        public async Task Journal_CustomerBuyClosingAShortPosition_RoutesToShortBuy()
        {
            BuildBooking(faceValue: -2_000_000m);
            BuildTrade(bookingType: BookingType.Customer, faceValue: 1_000_000m);

            await Run();

            Assert.Equal(new[] { nameof(IAccountEntry.ShortBuy) }, _glCalls);
        }

        [Theory]
        [InlineData(Portfolio_Type_Category.FVPL, nameof(IAccountEntry.LongBuy))]
        [InlineData(Portfolio_Type_Category.FVOCI, nameof(IAccountEntry.Fvoci_LongBuy))]
        public async Task Journal_CustomerBuyAgainstLongPosition_RoutesByPortfolioType(
            Portfolio_Type_Category portfolio, string expected)
        {
            BuildBooking(faceValue: 10_000_000m, portfolio: portfolio);
            BuildTrade(bookingType: BookingType.Customer);

            await Run();

            Assert.Equal(new[] { expected }, _glCalls);
        }

        [Fact]
        public async Task Journal_CustomerSell_RoutesToLongPlusSell()
        {
            BuildBooking();
            BuildTrade(BookingTransactionType.Sell, BookingType.Customer, faceValue: 1_000_000m);

            await Run();

            Assert.Equal(new[] { nameof(IAccountEntry.LongplusSell) }, _glCalls);
        }

        #endregion

        #region ── Position mathematics ───────────────────────────────────────

        [Fact]
        public async Task Position_CounterPartyBuy_IncreasesHoldingAndDrainsUnsettledQuantity()
        {
            // The booking side parked this lot in UnsettledFaceValue; settling moves it into
            // the live position.
            var booking = BuildBooking(faceValue: 5_000_000m, unsettledFaceValue: 3_000_000m);
            BuildTrade(faceValue: 3_000_000m);

            await Run();

            Assert.Equal(8_000_000m, booking.FaceValue);
            Assert.Equal(8_000_000m, booking.Position);
            Assert.Equal(0m, booking.UnsettledFaceValue);
        }

        [Fact]
        public async Task Position_UnsettledQuantityNeverGoesNegative()
        {
            // Floor at zero guards against drift between the booking and settlement sides.
            var booking = BuildBooking(faceValue: 5_000_000m, unsettledFaceValue: 1_000_000m);
            BuildTrade(faceValue: 3_000_000m);

            await Run();

            Assert.Equal(0m, booking.UnsettledFaceValue);
        }

        [Fact]
        public async Task Position_CustomerBuy_DecreasesHoldingBecauseTheBankIsSelling()
        {
            var booking = BuildBooking(faceValue: 5_000_000m);
            BuildTrade(bookingType: BookingType.Customer, faceValue: 2_000_000m);

            await Run();

            Assert.Equal(3_000_000m, booking.FaceValue);
        }

        [Fact]
        public async Task Position_CounterPartySell_UnwindsPremiumProRata()
        {
            // Selling 40% of a 10m position must release 40% of the carried premium, not all
            // of it and not none — this pro-rata unwind is the core of settlement accounting.
            var booking = BuildBooking(faceValue: 10_000_000m, premium: 500_000m);
            BuildTrade(BookingTransactionType.Sell, faceValue: 4_000_000m);

            await Run();

            Assert.Equal(6_000_000m, booking.FaceValue);
            Assert.Equal(300_000m, booking.Premium);   // 500k * (1 - 0.4)
        }

        [Fact]
        public async Task Position_CounterPartySell_UnwindsDiscountProRata()
        {
            var booking = BuildBooking(faceValue: 10_000_000m, discount: 200_000m);
            BuildTrade(BookingTransactionType.Sell, faceValue: 2_500_000m);

            await Run();

            Assert.Equal(7_500_000m, booking.FaceValue);
            Assert.Equal(150_000m, booking.Discount);  // 200k * (1 - 0.25)
        }

        [Fact]
        public async Task Position_SellIntoShortInFvpl_ClearsPremiumDiscountAndEir()
        {
            // Shorts are trading liabilities carried at fair value, so the amortised-cost artefacts
            // (premium, discount, EIR) must all be cleared. The weighted average, however, is NOT cleared:
            // per the FVPL PRD update (the "no weighted average for shorts" rule was struck out) a short now
            // carries its weighted-average clean SALE price (here 98).
            var booking = BuildBooking(
                faceValue: 2_000_000m, portfolio: Portfolio_Type_Category.FVPL,
                premium: 100_000m, discount: 50_000m);
            booking.PortfolioEIR = 12.5m;
            BuildTrade(BookingTransactionType.Sell, faceValue: 5_000_000m, price: 98m);

            await Run();

            Assert.Equal(-3_000_000m, booking.FaceValue);
            Assert.Equal(0m, booking.Premium);
            Assert.Equal(0m, booking.Discount);
            Assert.Equal(0m, booking.PortfolioEIR);
            Assert.Equal(98m, booking.WeightedAverage);   // short SALE price (clean), not 0
            Assert.Equal(0m, booking.Discount_Premium);
            // Book value = negative market-proceeds equivalent for the short portion.
            Assert.Equal(-(3_000_000m * 0.98m), booking.BookValue);
        }

        [Fact]
        public async Task Position_RecalculatesBookValueAndWeightedAverage()
        {
            var booking = BuildBooking(faceValue: 0m, premium: 0m);
            BuildTrade(faceValue: 10_000_000m, premium: 500_000m);

            await Run();

            // BookValue = Face + Premium - Discount; WeightedAverage = BV/FV * 100
            Assert.Equal(10_500_000m, booking.BookValue);
            Assert.Equal(500_000m, booking.Discount_Premium);
            Assert.Equal(105m, booking.WeightedAverage);
        }

        [Fact]
        public async Task Position_MultipleTradesInOneBucketApplySequentially()
        {
            var booking = BuildBooking(faceValue: 1_000_000m);
            BuildTrade(faceValue: 2_000_000m);
            BuildTrade(faceValue: 3_000_000m);

            await Run();

            Assert.Equal(6_000_000m, booking.FaceValue);
            Assert.Equal(2, _glCalls.Count);
        }

        #endregion

        #region ── EIR recompute flagging ─────────────────────────────────────

        [Fact]
        public async Task Eir_BuySettlementFlagsHoldingForRecompute()
        {
            var booking = BuildBooking();
            BuildTrade();

            await Run();

            Assert.True(booking.EIR_Recompute_Flag);
        }

        [Fact]
        public async Task Eir_SellSettlementDoesNotFlagHoldingForRecompute()
        {
            var booking = BuildBooking(faceValue: 10_000_000m);
            BuildTrade(BookingTransactionType.Sell, faceValue: 1_000_000m);

            await Run();

            Assert.False(booking.EIR_Recompute_Flag);
        }

        [Fact]
        public async Task Eir_ShortOrFlatPositionClearsFlagAndRate()
        {
            var booking = BuildBooking(faceValue: 1_000_000m, portfolio: Portfolio_Type_Category.FVPL);
            booking.PortfolioEIR = 10m;
            booking.EIR_Recompute_Flag = true;
            BuildTrade(BookingTransactionType.Sell, faceValue: 5_000_000m);

            await Run();

            Assert.False(booking.EIR_Recompute_Flag);
            Assert.Equal(0m, booking.PortfolioEIR);
        }

        [Fact]
        public async Task Eir_RecomputeServiceIsInvokedForTheBusinessDate()
        {
            BuildBooking();
            BuildTrade();

            await Run();

            _eirRecompute.Verify(s => s.RecomputeAsync(
                _businessDate, It.IsAny<string>(), It.IsAny<EocRequestModel>()), Times.Once);
        }

        [Fact]
        public async Task Eir_FailuresAreFoldedIntoTheBatchOutcome()
        {
            // An EIR failure must not be reported as a clean settlement run.
            _eirRecompute
                .Setup(s => s.RecomputeAsync(It.IsAny<DateOnly>(), It.IsAny<string>(), It.IsAny<EocRequestModel>()))
                .ReturnsAsync(new EirRecomputeResult
                {
                    SuccessCount = 1,
                    FailedCount = 2,
                    FailureDetails = { "[b1] FGN: solver did not converge" },
                });
            BuildBooking();
            BuildTrade();

            await Run();

            var log = Assert.Single(_publishedLogs);
            Assert.False(log.IsSuccess);
            Assert.Equal("CompletedWithErrors", log.ActivityStatus);
            Assert.Contains("EIR recompute failed for 2 holding(s)", log.Errors);
            Assert.Contains(log.LogObjects, o => o.processingStep == "EIR Recompute (Phase 3)");
        }

        #endregion

        #region ── Sub-portfolio aggregation ──────────────────────────────────

        [Fact]
        public async Task Aggregate_RollsUpSettledHoldingsIntoTheSubPortfolio()
        {
            var subPortfolio = BuildSubPortfolio();
            BuildBooking(faceValue: 4_000_000m, premium: 100_000m);
            BuildTrade(faceValue: 1_000_000m, premium: 50_000m);

            await Run();

            // Post-settlement: FV 5m, Premium 150k → BV 5.15m
            Assert.Equal(5_000_000m, subPortfolio.TotalFaceValue);
            Assert.Equal(150_000m, subPortfolio.TotalPremium);
            Assert.Equal(5_150_000m, subPortfolio.TotalBookValue);
            Assert.NotNull(subPortfolio.LastAggregatedAt);
        }

        [Fact]
        public async Task Aggregate_MissingSubPortfolioDoesNotFailTheBatch()
        {
            // No SubPortfolio seeded for the booking's SubPortfolioId.
            BuildBooking();
            var trade = BuildTrade();

            await Run();

            Assert.Equal(SettlementStatus.Settled, trade.SettlementStatus);
            var outcome = Assert.Single(_stageOutcomes);
            Assert.Equal(1, outcome.Processed);
        }

        [Fact]
        public async Task Aggregate_ExcludesShortAndUnsettledHoldingsFromTotals()
        {
            var subPortfolio = BuildSubPortfolio();
            // Settles to a short position, so it must be excluded from the positive roll-up.
            BuildBooking(faceValue: 1_000_000m, portfolio: Portfolio_Type_Category.FVPL);
            BuildTrade(BookingTransactionType.Sell, faceValue: 5_000_000m);

            await Run();

            Assert.Equal(0m, subPortfolio.TotalFaceValue);
        }

        #endregion

        #region ── Failure handling ───────────────────────────────────────────

        [Fact]
        public async Task Failure_JournalPostingFailureLeavesTheTradeUnsettledWithItsReason()
        {
            BuildBooking();
            var trade = BuildTrade();
            _accountEntry
                .Setup(a => a.LongBuy(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>(), It.IsAny<CalcInvestmentBondResponse>()))
                .ThrowsAsync(new InvalidOperationException("GL unreachable"));

            await Run();

            // Its own journal never posted (nothing hit the GL), so it stays UnSettled for retry — not
            // Failed — while still recording why the attempt failed.
            Assert.Equal(SettlementStatus.UnSettled, trade.SettlementStatus);
            Assert.Contains("Journal posting failed", trade.SettlementErrorMessage);
            Assert.Contains("GL unreachable", trade.SettlementErrorMessage);
            Assert.False(trade.IsSettlementSuccessful);
        }

        [Fact]
        public async Task Failure_JournalPostingFailureLeavesTheHoldingUntouched()
        {
            // Journals are posted before the position transaction opens precisely so a GL
            // failure cannot leave the holding half-updated.
            var booking = BuildBooking(faceValue: 5_000_000m);
            BuildTrade(faceValue: 1_000_000m);
            _accountEntry
                .Setup(a => a.LongBuy(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>(), It.IsAny<CalcInvestmentBondResponse>()))
                .ThrowsAsync(new InvalidOperationException("GL unreachable"));

            await Run();

            Assert.Equal(5_000_000m, booking.FaceValue);
            Assert.NotEqual(SettlementStatus.Settled, booking.SettlementStatus);
        }

        [Fact]
        public async Task Failure_TradesAlreadyPostedToGlAreFlaggedForManualReconciliation()
        {
            // The GL call cannot be rolled back by the local transaction. When trade 2 fails
            // after trade 1 posted, trade 1 must be distinguishable from one that never
            // reached the GL at all — otherwise the divergence is invisible.
            BuildBooking();
            // Trades within a bucket are ordered by TradeDate then Id, so give the doomed
            // trade a later TradeDate to fix the order deterministically rather than relying
            // on Guid comparison.
            var first = BuildTrade(faceValue: 1_000_000m, valueDate: _businessDate);
            var second = BuildTrade(faceValue: 2_000_000m, valueDate: _businessDate);
            second.TradeDate = _businessDate.AddDays(1);

            _accountEntry
                .Setup(a => a.LongBuy(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>(), It.IsAny<CalcInvestmentBondResponse>()))
                .Returns<Guid, Guid, AppUser, SecurityTransaction, string, CalcInvestmentBondResponse>(
                    (_, _, _, txn, _, _) => txn.Id == second.Id
                        ? Task.FromException(new InvalidOperationException("GL rejected"))
                        : Task.CompletedTask);

            await Run();

            // The already-posted trade stays Failed + flagged posted: it needs manual GL reconciliation
            // and must not look like an ordinary pending trade.
            Assert.Equal(SettlementStatus.Failed, first.SettlementStatus);
            Assert.True(first.IsJournalPosted, "the already-posted trade must stay flagged as posted");
            Assert.Contains("REQUIRES MANUAL GL RECONCILIATION", first.SettlementErrorMessage);

            // The doomed trade's own journal never posted, so it is left UnSettled for retry (not Failed).
            Assert.Equal(SettlementStatus.UnSettled, second.SettlementStatus);
            Assert.False(second.IsJournalPosted);
            Assert.Contains("GL rejected", second.SettlementErrorMessage);
        }

        [Fact]
        public async Task Failure_ReportsFailureDetailOnTheActivityLogAndStage()
        {
            BuildBooking();
            BuildTrade();
            _accountEntry
                .Setup(a => a.LongBuy(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>(), It.IsAny<CalcInvestmentBondResponse>()))
                .ThrowsAsync(new InvalidOperationException("GL unreachable"));

            await Run();

            var log = Assert.Single(_publishedLogs);
            Assert.False(log.IsSuccess);
            Assert.Equal("CompletedWithErrors", log.ActivityStatus);
            Assert.Contains("GL journal posting", log.Errors);
            var logObject = Assert.Single(log.LogObjects);
            Assert.Equal(SECURITY_CODE, logObject.securityCode);
            Assert.Equal("GL journal posting", logObject.processingStep);

            var outcome = Assert.Single(_stageOutcomes);
            Assert.True(outcome.Failed > 0);
            Assert.Contains("GL unreachable", outcome.FailureReason);
        }

        [Fact]
        public async Task Failure_EocPublishingFailureDoesNotBreakTheBatch()
        {
            // Losing the audit log must not take the batch down or block stage completion.
            _eocLog
                .Setup(s => s.PublishEocActivityLog(It.IsAny<EocActivityLogModel>()))
                .ThrowsAsync(new InvalidOperationException("audit sink unreachable"));
            BuildBooking();
            var trade = BuildTrade();

            var ex = await Record.ExceptionAsync(() => Run());

            Assert.Null(ex);
            Assert.Equal(SettlementStatus.Settled, trade.SettlementStatus);
            Assert.Single(_stageOutcomes);
        }

        [Fact]
        public async Task Failure_OneBucketFailingDoesNotStopTheOther()
        {
            // Buckets are independent settlement units: a GL failure on one instrument must
            // not prevent an unrelated instrument from settling.
            BuildBooking();
            var goodTrade = BuildTrade();

            var otherBookingId = Guid.NewGuid();
            var otherBooking = new SecurityBooking
            {
                Id = otherBookingId,
                ProductId = _productId,
                SecurityCode = "FGN-2029-01",
                SecurityName = "FGN BOND 2029",
                Portfolio_Type_Category = Portfolio_Type_Category.FVOCI,
                FaceValue = 5_000_000m,
                Position = 5_000_000m,
                BookValue = 5_000_000m,
                MaturityDate = new DateOnly(2029, 1, 15),
                MaturityProcessingStatus = MaturityProcessingStatus.Pending,
                SettlementStatus = SettlementStatus.UnSettled,
            };
            _allBookings.Add(otherBooking);

            var badTrade = BuildTrade();
            badTrade.SecurityBookingId = otherBookingId;
            badTrade.SecurityCode = "FGN-2029-01";

            _accountEntry
                .Setup(a => a.Fvoci_LongBuy(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<AppUser>(), It.IsAny<SecurityTransaction>(), It.IsAny<string>(), It.IsAny<CalcInvestmentBondResponse>()))
                .ThrowsAsync(new InvalidOperationException("FVOCI GL down"));

            await Run();

            Assert.Equal(SettlementStatus.Settled, goodTrade.SettlementStatus);
            // The failing bucket's trade never posted, so it is left UnSettled for retry; the run still
            // reports the failure on its stage outcome.
            Assert.Equal(SettlementStatus.UnSettled, badTrade.SettlementStatus);

            var outcome = Assert.Single(_stageOutcomes);
            Assert.Equal(1, outcome.Processed);
            Assert.True(outcome.Failed > 0);
        }

        [Fact]
        public async Task Failure_ProcessAsyncNeverThrowsOutOfTheBatch()
        {
            // The worker invokes this with no outer handler; a failure anywhere must be
            // captured and reported rather than propagated.
            _bookingRepo
                .Setup(r => r.GetByIdAsync(It.IsAny<Guid>()))
                .ThrowsAsync(new InvalidOperationException("database gone"));
            BuildBooking();
            BuildTrade();

            var ex = await Record.ExceptionAsync(() => Run());

            Assert.Null(ex);
        }

        #endregion

        #region ── CASA customer trades: settled individually via ICustomerTradeService ──

        [Fact]
        public async Task ProcessAsync_CasaCustomerTrade_RoutesToCustomerTradeServiceAndSettles()
        {
            BuildSubPortfolio();
            BuildBooking();
            var trade = BuildTrade(bookingType: BookingType.Customer, isCasaCustomerTrade: true);
            _customerTradeService
                .Setup(s => s.SettleDeferredTradeAsync(trade, It.IsAny<AppUser>(), It.IsAny<string>()))
                .Returns(Task.CompletedTask);

            await Run();

            _customerTradeService.Verify(
                s => s.SettleDeferredTradeAsync(trade, It.IsAny<AppUser>(), It.IsAny<string>()), Times.Once);
            Assert.Equal(SettlementStatus.Settled, trade.SettlementStatus);
            Assert.Equal(_businessDate, trade.SettleDate);
            Assert.True(trade.IsSettlementSuccessful);
            Assert.False(trade.IsFutureTransaction);

            // The generic bucket dispatch (LongBuy/Fvoci_LongBuy/etc.) must never fire for a CASA trade —
            // it doesn't know how to post CustomerTrade_Buy/Sell's GL entries.
            Assert.Empty(_glCalls);
        }

        [Fact]
        public async Task ProcessAsync_CasaCustomerTradeSettlementThrows_MarksTradeFailed()
        {
            BuildSubPortfolio();
            BuildBooking();
            var trade = BuildTrade(bookingType: BookingType.Customer, isCasaCustomerTrade: true);
            _customerTradeService
                .Setup(s => s.SettleDeferredTradeAsync(trade, It.IsAny<AppUser>(), It.IsAny<string>()))
                .ThrowsAsync(new InvalidOperationException("No active Customer Trade GL Mapping found"));

            await Run();

            Assert.Equal(SettlementStatus.Failed, trade.SettlementStatus);
            Assert.False(trade.IsSettlementSuccessful);
            Assert.Contains("No active Customer Trade GL Mapping found", trade.SettlementErrorMessage);
        }

        [Fact]
        public async Task ProcessAsync_MixOfCasaAndStandardTrades_BothSettle()
        {
            BuildSubPortfolio();
            BuildBooking();
            var casaTrade = BuildTrade(bookingType: BookingType.Customer, isCasaCustomerTrade: true, faceValue: 1_000_000m);
            var standardTrade = BuildTrade(bookingType: BookingType.CouterParty, faceValue: 2_000_000m);
            _customerTradeService
                .Setup(s => s.SettleDeferredTradeAsync(casaTrade, It.IsAny<AppUser>(), It.IsAny<string>()))
                .Returns(Task.CompletedTask);

            await Run();

            Assert.Equal(SettlementStatus.Settled, casaTrade.SettlementStatus);
            Assert.Equal(SettlementStatus.Settled, standardTrade.SettlementStatus);
            _customerTradeService.Verify(
                s => s.SettleDeferredTradeAsync(casaTrade, It.IsAny<AppUser>(), It.IsAny<string>()), Times.Once);
            _customerTradeService.Verify(
                s => s.SettleDeferredTradeAsync(standardTrade, It.IsAny<AppUser>(), It.IsAny<string>()), Times.Never);
            Assert.Single(_glCalls); // only the standard trade goes through the generic GL dispatch
        }

        #endregion
    }
}
