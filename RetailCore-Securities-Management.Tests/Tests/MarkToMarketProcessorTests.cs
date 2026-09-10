using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.EocLogFeature;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using RetailCore_Securities_Management.Service.Features.EodStageFeature;
using RetailCore_Securities_Management.Service.Features.LoginFeature;
using Securities_Revaluation_Job.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using Xunit;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// Unit tests for MarkToMarketProcessor (Valuation Engine).
    ///
    /// Note: MarkToMarketInstrument records are looked up by Product.SecurityName even
    /// though the lookup dictionary is keyed by MarkToMarketInstrument.InstrumentName —
    /// so the builder below deliberately sets both to the same string to mirror what
    /// production data must look like for the lookup to succeed at all.
    /// </summary>
    public class MarkToMarketProcessorTests
    {
        private const string SECURITY_NAME = "FGN 12.00% 2028";
        private readonly Guid _productId = Guid.NewGuid();
        private readonly Guid _bookingId = Guid.NewGuid();
        private readonly DateOnly _businessDate = new(2026, 7, 27);
        private readonly DateOnly _maturityDate = new(2028, 1, 31);

        private readonly Mock<IGenericRepository<MarkToMarketInstrument>> _mtmRepo = new();
        private readonly Mock<IGenericRepository<SecurityBooking>> _bookingRepo = new();
        private readonly Mock<IGenericRepository<Product>> _productRepo = new();
        private readonly Mock<IGenericRepository<PortfolioCategory>> _glRepo = new();
        private readonly Mock<IGenericRepository<SubPortfolio>> _subPortfolioRepo = new();
        private readonly Mock<IGenericRepository<SecurityValuationEodEntry>> _valuationEntryRepo = new();
        private readonly Mock<IGenericRepository<CouponAccrualAndAmortizationEod>> _interestEngineEodRepo = new();
        private readonly Mock<IJournalPostService> _journalPostService = new();
        private readonly Mock<IEocLogService> _eocLogService = new();
        private readonly Mock<ILoginService> _loginService = new();
        private readonly Mock<IConfiguration> _configuration = new();
        private readonly Mock<IEodStageService> _eodStage = new();

        private readonly List<JournalPostModel> _capturedJournals = new();
        private readonly List<SecurityValuationEodEntry> _capturedEntries = new();
        private readonly List<EocActivityLogModel> _capturedLogs = new();

        private readonly MarkToMarketProcessor _service;

        public MarkToMarketProcessorTests()
        {
            var toleranceSection = new Mock<IConfigurationSection>();
            toleranceSection.Setup(s => s.Value).Returns("0");
            _configuration
                .Setup(c => c.GetSection("Valuation:PriceStalenessToleranceDays"))
                .Returns(toleranceSection.Object);

            // Interest Engine has run today by default — overridden for the dependency-gate test.
            _interestEngineEodRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<CouponAccrualAndAmortizationEod, bool>>>()))
                .ReturnsAsync(new CouponAccrualAndAmortizationEod { AccrualDate = _businessDate });

            _journalPostService
                .Setup(s => s.PostJournal(It.IsAny<JournalPostModel>(), It.IsAny<AppUser>(), It.IsAny<string>()))
                .Callback<JournalPostModel, AppUser, string>((j, _, __) => _capturedJournals.Add(j))
                .ReturnsAsync(new JournalPostResponse { value = new Value { transactionId = Guid.NewGuid().ToString() }, IsSuccess = true });

            _loginService
                .Setup(s => s.SystemUserLogin(It.IsAny<EocRequestModel>()))
                .ReturnsAsync(new LoginResponse { access = "test-token" });

            _valuationEntryRepo
                .Setup(r => r.AddManyAsync(It.IsAny<List<SecurityValuationEodEntry>>()))
                .Callback<List<SecurityValuationEodEntry>>(e => _capturedEntries.AddRange(e))
                .ReturnsAsync(0);

            // Stage-completion count derivation reads back the day's entries after the run.
            _valuationEntryRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityValuationEodEntry, bool>>>()))
                .ReturnsAsync(_capturedEntries);

            _bookingRepo
                .Setup(r => r.UpdateRangeAsync(It.IsAny<List<SecurityBooking>>()))
                .ReturnsAsync(0);
            _mtmRepo
                .Setup(r => r.UpdateRangeAsync(It.IsAny<List<MarkToMarketInstrument>>()))
                .ReturnsAsync(0);

            _eocLogService
                .Setup(s => s.PublishEocActivityLog(It.IsAny<EocActivityLogModel>()))
                .Callback<EocActivityLogModel>(m => _capturedLogs.Add(m))
                .Returns(Task.CompletedTask);

            _eodStage
                .Setup(s => s.CheckDependenciesAsync(It.IsAny<EodStage>(), It.IsAny<DateOnly>()))
                .ReturnsAsync(new EodDependencyCheck { CanRun = true });

            _service = new MarkToMarketProcessor(
                Mock.Of<ILogger<MarkToMarketProcessor>>(),
                _mtmRepo.Object,
                _bookingRepo.Object,
                _productRepo.Object,
                _glRepo.Object,
                _subPortfolioRepo.Object,
                _valuationEntryRepo.Object,
                _interestEngineEodRepo.Object,
                _journalPostService.Object,
                _eocLogService.Object,
                _loginService.Object,
                _configuration.Object,
                _eodStage.Object);
        }

        // ════════════════════════════════════════════════════════════════
        // Long FVPL
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task LongFvpl_Gain_PostsMtmDebitAndPnLCredit()
        {
            var booking = BuildBooking(Portfolio_Type_Category.FVPL, faceValue: 10_000_000m, bookValue: 10_000_000m, fairValue: 10_000_000m);
            WireCommon(booking, price: 102m, gl: BuildGlMapping());

            await _service.ProcessAsync(BuildRequest());

            var journal = Assert.Single(_capturedJournals);
            AssertBalanced(journal);
            Assert.Equal("1007-MTM-ADJ", journal.debitEntries.Single().debitAccountNumber);
            Assert.Equal(200_000m, journal.debitEntries.Single().debitAmount);
            Assert.Equal("1006-P-OR-L", journal.creditEntries.Single().creditAccountNumber);

            Assert.Equal(10_200_000m, booking.FairValue);
            Assert.Equal(10_200_000m, booking.BookValue); // FVPL: BookValue tracks FairValue
            Assert.Equal(200_000m, booking.UnrealisedGainLoss);
            Assert.Equal(ValuationStatus.Valued, booking.ValuationStatus);
            Assert.Equal(102m, booking.Price);
        }

        [Fact]
        public async Task LongFvpl_Loss_PostsPnLDebitAndMtmCredit()
        {
            var booking = BuildBooking(Portfolio_Type_Category.FVPL, faceValue: 10_000_000m, bookValue: 10_000_000m, fairValue: 10_000_000m);
            WireCommon(booking, price: 98m, gl: BuildGlMapping());

            await _service.ProcessAsync(BuildRequest());

            var journal = Assert.Single(_capturedJournals);
            AssertBalanced(journal);
            Assert.Equal("1006-P-OR-L", journal.debitEntries.Single().debitAccountNumber);
            Assert.Equal(200_000m, journal.debitEntries.Single().debitAmount);
            Assert.Equal("1007-MTM-ADJ", journal.creditEntries.Single().creditAccountNumber);

            Assert.Equal(9_800_000m, booking.BookValue);
            Assert.Equal(-200_000m, booking.UnrealisedGainLoss);
        }

        // ════════════════════════════════════════════════════════════════
        // Long FVOCI
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task LongFvoci_Gain_PostsToOciReserveNotBookValue()
        {
            var booking = BuildBooking(Portfolio_Type_Category.FVOCI, faceValue: 10_000_000m, bookValue: 10_000_000m, fairValue: 10_000_000m);
            booking.OciReserve = 50_000m; // pre-existing reserve balance
            // GL mapping must be categorised FVOCI: the processor resolves the mapping by
            // (booking.Portfolio_Type_Category, Sub_Category), so an FVPL-categorised mapping
            // would not be found for an FVOCI booking and the holding would be skipped.
            var gl = BuildGlMapping();
            gl.Category = Portfolio_Type_Category.FVOCI;
            WireCommon(booking, price: 103m, gl: gl);

            await _service.ProcessAsync(BuildRequest());

            var journal = Assert.Single(_capturedJournals);
            AssertBalanced(journal);
            Assert.Equal("1007-MTM-ADJ", journal.debitEntries.Single().debitAccountNumber);
            // Cumulative fair-value adjustment = FV(10,300,000) − BookValue(10,000,000) = 300,000.
            // 50,000 is ALREADY reserved, so only the DELTA (250,000) is posted to the GL — NOT the full
            // 300,000 again (that was the double-posting bug).
            Assert.Equal(250_000m, journal.debitEntries.Single().debitAmount);
            Assert.Equal("1008-RESERVE", journal.creditEntries.Single().creditAccountNumber);

            // Reserve lands on the cumulative adjustment (FV − amortized cost), not 50,000 + 300,000.
            Assert.Equal(300_000m, booking.OciReserve);
            Assert.Equal(10_000_000m, booking.BookValue); // FVOCI: BookValue untouched by valuation
        }

        [Fact]
        public async Task FvociValuedTwiceSameDay_ReserveDoesNotDouble()
        {
            // Regression guard for the FVOCI double-posting bug: re-valuing at a STABLE price must not
            // re-post the full fair-value adjustment. The OCI reserve must stay at the cumulative
            // adjustment (FV − amortized cost), not accumulate it once per run.
            var booking = BuildBooking(Portfolio_Type_Category.FVOCI, faceValue: 10_000_000m, bookValue: 10_000_000m, fairValue: 10_000_000m);
            var gl = BuildGlMapping();
            gl.Category = Portfolio_Type_Category.FVOCI;
            WireCommon(booking, price: 103m, gl: gl); // FV = 10,300,000 → cumulative adjustment = 300,000

            await _service.ProcessAsync(BuildRequest());                 // run 1: posts 300,000, reserve = 300,000
            await _service.ProcessAsync(BuildRequest(forceRerun: true)); // run 2: delta = 0, posts nothing

            // Only the first run posts; the second run's delta is 0 (nothing added).
            var journal = Assert.Single(_capturedJournals);
            Assert.Equal(300_000m, journal.debitEntries.Single().debitAmount);
            // Reserve stays at the cumulative adjustment — NOT 600,000.
            Assert.Equal(300_000m, booking.OciReserve);
            Assert.Equal(10_000_000m, booking.BookValue);
        }

        // ════════════════════════════════════════════════════════════════
        // Short FVPL
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task ShortFvpl_Loss_DebitsPnLCreditsTradingLiability()
        {
            var booking = BuildBooking(Portfolio_Type_Category.FVPL, faceValue: -5_000_000m, bookValue: -5_000_000m, fairValue: -5_000_000m);
            WireCommon(booking, price: 102m, gl: BuildGlMapping());

            await _service.ProcessAsync(BuildRequest());

            var journal = Assert.Single(_capturedJournals);
            AssertBalanced(journal);
            Assert.Equal("1006-P-OR-L", journal.debitEntries.Single().debitAccountNumber);
            Assert.Equal(100_000m, journal.debitEntries.Single().debitAmount);
            Assert.Equal("1009-TRADING-LIAB", journal.creditEntries.Single().creditAccountNumber);

            Assert.Equal(-5_100_000m, booking.FairValue);
            Assert.Equal(-5_100_000m, booking.BookValue);
        }

        // ════════════════════════════════════════════════════════════════
        // Gating / eligibility
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task InterestEngineNotRunToday_AbortsEntirelyWithoutTouchingAnyBooking()
        {
            _interestEngineEodRepo
                .Setup(r => r.GetBy(It.IsAny<Expression<Func<CouponAccrualAndAmortizationEod, bool>>>()))
                .ReturnsAsync((CouponAccrualAndAmortizationEod)null);

            var booking = BuildBooking(Portfolio_Type_Category.FVPL, faceValue: 10_000_000m, bookValue: 10_000_000m, fairValue: 10_000_000m);
            WireCommon(booking, price: 102m, gl: BuildGlMapping());

            await _service.ProcessAsync(BuildRequest());

            Assert.Empty(_capturedJournals);
            _bookingRepo.Verify(r => r.UpdateRangeAsync(It.IsAny<List<SecurityBooking>>()), Times.Never);
            Assert.Contains(_capturedLogs, l => l.ActivityStatus == "Failed" && l.LogMessage.Contains("Interest Engine has not completed"));
        }

        [Fact]
        public async Task NoPriceUploaded_SkipsHoldingAndReportsSuccessToActivityLog()
        {
            var booking = BuildBooking(Portfolio_Type_Category.FVPL, faceValue: 10_000_000m, bookValue: 10_000_000m, fairValue: 10_000_000m);
            _bookingRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityBooking, bool>>>()))
                .ReturnsAsync(new List<SecurityBooking> { booking });
            _productRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<Product, bool>>>()))
                .ReturnsAsync(new List<Product> { BuildProduct() });
            _mtmRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<MarkToMarketInstrument, bool>>>()))
                .ReturnsAsync(new List<MarkToMarketInstrument>()); // no approved price at all
            _glRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<PortfolioCategory, bool>>>()))
                .ReturnsAsync(new List<PortfolioCategory> { BuildGlMapping() });

            await _service.ProcessAsync(BuildRequest());

            Assert.Empty(_capturedJournals);
            // Policy: no market price uploaded for the business date → the holding is SKIPPED (not valued),
            // not a blocking Failed_Missing_Price. Only instruments with a fresh price for the day are valued.
            Assert.Equal(ValuationStatus.Skipped, booking.ValuationStatus);
            Assert.Equal(_businessDate, booking.ValuationDate);

            // An all-skipped (no-price) day is a CLEAN, completed run — MTM must report SUCCESS to the
            // activity log (not a failure/CompletedWithErrors), so the stage completes and Snapshot & Freeze
            // is not blocked. (EocLogService then normalizes this 0-success/0-failed publish to 1/1 so the
            // external platform marks it completed — that normalization is covered by EocLogServiceTests.)
            var completion = Assert.Single(_capturedLogs, l => l.HasActivityRunEnded);
            Assert.Equal("Successful", completion.ActivityStatus);
            Assert.True(completion.IsSuccess);
            Assert.Equal(0, completion.TotalFailed);
        }

        [Fact]
        public async Task AlreadyValuedToday_SkippedWithoutForceRerun()
        {
            var booking = BuildBooking(Portfolio_Type_Category.FVPL, faceValue: 10_000_000m, bookValue: 10_000_000m, fairValue: 10_000_000m);
            booking.ValuationDate = _businessDate;
            booking.ValuationStatus = ValuationStatus.Valued;
            WireCommon(booking, price: 102m, gl: BuildGlMapping());

            await _service.ProcessAsync(BuildRequest(forceRerun: false));

            Assert.Empty(_capturedJournals);
            Assert.Equal(10_000_000m, booking.FairValue); // untouched
        }

        [Fact]
        public async Task ForceRerun_ReprocessesAlreadyValuedBooking()
        {
            var booking = BuildBooking(Portfolio_Type_Category.FVPL, faceValue: 10_000_000m, bookValue: 10_000_000m, fairValue: 10_000_000m);
            booking.ValuationDate = _businessDate;
            booking.ValuationStatus = ValuationStatus.Valued;
            WireCommon(booking, price: 102m, gl: BuildGlMapping());

            await _service.ProcessAsync(BuildRequest(forceRerun: true));

            Assert.Single(_capturedJournals);
            Assert.Equal(10_200_000m, booking.FairValue);
        }

        [Fact]
        public async Task MaturedInstrument_SkippedWithoutPosting()
        {
            var booking = BuildBooking(Portfolio_Type_Category.FVPL, faceValue: 10_000_000m, bookValue: 10_000_000m, fairValue: 10_000_000m);
            _bookingRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityBooking, bool>>>()))
                .ReturnsAsync(new List<SecurityBooking> { booking });
            var product = BuildProduct();
            product.MaturityDate = _businessDate; // matured on/before business date
            _productRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<Product, bool>>>()))
                .ReturnsAsync(new List<Product> { product });
            _mtmRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<MarkToMarketInstrument, bool>>>()))
                .ReturnsAsync(new List<MarkToMarketInstrument> { BuildMtmInstrument(102m) });
            _glRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<PortfolioCategory, bool>>>()))
                .ReturnsAsync(new List<PortfolioCategory> { BuildGlMapping() });

            await _service.ProcessAsync(BuildRequest());

            Assert.Empty(_capturedJournals);
            Assert.Equal(ValuationStatus.Skipped, booking.ValuationStatus);
        }

        [Fact]
        public async Task MissingGlMapping_MarksFailedValidationWithoutPosting()
        {
            var booking = BuildBooking(Portfolio_Type_Category.FVPL, faceValue: 10_000_000m, bookValue: 10_000_000m, fairValue: 10_000_000m);
            _bookingRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityBooking, bool>>>()))
                .ReturnsAsync(new List<SecurityBooking> { booking });
            _productRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<Product, bool>>>()))
                .ReturnsAsync(new List<Product> { BuildProduct() });
            _mtmRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<MarkToMarketInstrument, bool>>>()))
                .ReturnsAsync(new List<MarkToMarketInstrument> { BuildMtmInstrument(102m) });
            _glRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<PortfolioCategory, bool>>>()))
                .ReturnsAsync(new List<PortfolioCategory>()); // not found

            await _service.ProcessAsync(BuildRequest());

            Assert.Empty(_capturedJournals);
            Assert.Equal(ValuationStatus.Failed_Validation, booking.ValuationStatus);
        }

        // ════════════════════════════════════════════════════════════════
        // Helpers
        // ════════════════════════════════════════════════════════════════

        private EocRequestModel BuildRequest(bool forceRerun = false) => new()
        {
            eocRunId = Guid.NewGuid(),
            coreBankingDate = _businessDate.ToString("yyyy-MM-dd"),
            branchName = "001",
            ForceRerun = forceRerun
        };

        private SecurityBooking BuildBooking(Portfolio_Type_Category category, decimal faceValue, decimal bookValue, decimal fairValue) => new()
        {
            Id = _bookingId,
            ProductId = _productId,
            SecurityCode = "FGN-2028-12",
            FaceValue = faceValue,
            BookValue = bookValue,
            FairValue = fairValue,
            Price = 100m,
            Position = faceValue,
            ProductType = ProductType.InterestBearing,
            Portfolio_Type_Category = category,
            OciReserve = 0m
        };

        private Product BuildProduct() => new()
        {
            Id = _productId,
            SecurityCode = "FGN-2028-12",
            SecurityName = SECURITY_NAME,
            InstrumentName = "FGN Bonds",
            State = ProductState.Active,
            MaturityDate = _maturityDate,
            CouponRate = 12m
        };

        private MarkToMarketInstrument BuildMtmInstrument(decimal newPrice) => new()
        {
            Id = Guid.NewGuid(),
            InstrumentName = SECURITY_NAME, // matched against Product.SecurityName, not InstrumentName
            RevaluationDate = _businessDate,
            NewPrice = newPrice,
            IsActive = true
        };

        private PortfolioCategory BuildGlMapping() => new()
        {
            Category = Portfolio_Type_Category.FVPL,
            Sub_Category = Security_Category.FGN_Bonds,
            Mtm_Adjustment_Account = "1007-MTM-ADJ",
            PorLAccount = "1006-P-OR-L",
            ReserveAccount = "1008-RESERVE",
            TradingSecuritiesLiabilityAccount = "1009-TRADING-LIAB"
        };

        private void WireCommon(SecurityBooking booking, decimal price, PortfolioCategory gl)
        {
            _bookingRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityBooking, bool>>>()))
                .ReturnsAsync(new List<SecurityBooking> { booking });
            _productRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<Product, bool>>>()))
                .ReturnsAsync(new List<Product> { BuildProduct() });
            _mtmRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<MarkToMarketInstrument, bool>>>()))
                .ReturnsAsync(new List<MarkToMarketInstrument> { BuildMtmInstrument(price) });
            _glRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<PortfolioCategory, bool>>>()))
                .ReturnsAsync(new List<PortfolioCategory> { gl });
        }

        private static void AssertBalanced(JournalPostModel j)
        {
            decimal dr = j.debitEntries.Sum(e => e.debitAmount);
            decimal cr = j.creditEntries.Sum(e => e.creditAmount);
            Assert.True(Math.Abs(dr - cr) < 0.01m, $"Journal unbalanced: DR={dr}, CR={cr}");
        }
    }
}
