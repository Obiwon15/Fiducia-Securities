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
using RetailCore_Securities_Management.Service.Features.EodStageFeature;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using RetailCore_Securities_Management.Service.Features.LoginFeature;
using Securities_OCI_Recycling_Job.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using Xunit;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// Unit tests for OciRecyclingService.
    /// Exercises the PRD's recycling ratio / OCI-recycled-amount formulas against
    /// SecurityBooking.OciReserve — the cumulative reserve field (NOT Mtm_Adjustment_Amount,
    /// which only ever holds the latest single-day valuation movement).
    /// </summary>
    public class OciRecyclingServiceTests
    {
        private const string SECURITY_CODE = "FGN-2028-12";
        private readonly Guid _productId = Guid.NewGuid();
        private readonly Guid _bookingId = Guid.NewGuid();
        private readonly DateOnly _businessDate = new(2026, 7, 27);

        private readonly Mock<IGenericRepository<SecurityBooking>> _bookingRepo = new();
        private readonly Mock<IGenericRepository<SecurityTransaction>> _transactionRepo = new();
        private readonly Mock<IGenericRepository<Product>> _productRepo = new();
        private readonly Mock<IGenericRepository<PortfolioCategory>> _glRepo = new();
        private readonly Mock<IGenericRepository<OciRecyclingRecord>> _ociRecordRepo = new();
        private readonly Mock<IGenericRepository<SecurityValuationEodEntry>> _valuationRepo = new();
        private readonly Mock<IJournalPostService> _journalPostService = new();
        private readonly Mock<IEocLogService> _eocLogService = new();
        private readonly Mock<ILoginService> _loginService = new();
        private readonly Mock<IEodStageService> _eodStage = new();

        private readonly List<JournalPostModel> _capturedJournals = new();
        private readonly List<OciRecyclingRecord> _capturedRecords = new();
        private readonly List<EocActivityLogModel> _capturedLogs = new();

        private readonly OciRecyclingService _service;

        public OciRecyclingServiceTests()
        {
            _journalPostService
                .Setup(s => s.PostJournal(It.IsAny<JournalPostModel>(), It.IsAny<AppUser>(), It.IsAny<string>()))
                .Callback<JournalPostModel, AppUser, string>((j, _, __) => _capturedJournals.Add(j))
                .ReturnsAsync(new JournalPostResponse { value = new Value { transactionId = Guid.NewGuid().ToString() } });

            _loginService
                .Setup(s => s.SystemUserLogin(It.IsAny<EocRequestModel>()))
                .ReturnsAsync(new LoginResponse { access = "test-token" });

            _ociRecordRepo
                .Setup(r => r.AddManyAsync(It.IsAny<List<OciRecyclingRecord>>()))
                .Callback<List<OciRecyclingRecord>>(recs => _capturedRecords.AddRange(recs))
                .ReturnsAsync(0);

            _transactionRepo
                .Setup(r => r.UpdateRangeAsync(It.IsAny<List<SecurityTransaction>>()))
                .ReturnsAsync(0);
            _bookingRepo
                .Setup(r => r.UpdateRangeAsync(It.IsAny<List<SecurityBooking>>()))
                .ReturnsAsync(0);

            _eocLogService
                .Setup(s => s.PublishEocActivityLog(It.IsAny<EocActivityLogModel>()))
                .Callback<EocActivityLogModel>(m => _capturedLogs.Add(m))
                .Returns(Task.CompletedTask);

            _eodStage
                .Setup(s => s.CheckDependenciesAsync(It.IsAny<EodStage>(), It.IsAny<DateOnly>()))
                .ReturnsAsync(new EodDependencyCheck { CanRun = true });

            _service = new OciRecyclingService(
                Mock.Of<ILogger<OciRecyclingService>>(),
                _bookingRepo.Object,
                _transactionRepo.Object,
                _productRepo.Object,
                _glRepo.Object,
                _ociRecordRepo.Object,
                _valuationRepo.Object,
                _journalPostService.Object,
                _eocLogService.Object,
                _loginService.Object,
                _eodStage.Object);
        }

        // ════════════════════════════════════════════════════════════════
        // Single sell — gain (positive OCI reserve)
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task PartialSell_PositiveOci_RecyclesProRataAsGain()
        {
            // Opening: 20,000,000 FV, OCI reserve = 400,000. Sell 5,000,000 -> ratio 0.25.
            var booking = BuildBooking(remainingFaceValue: 15_000_000m, ociReserve: 400_000m);
            var sell = BuildSell(faceValue: 5_000_000m);
            WireCommon(booking, new[] { sell }, gl: BuildGlMapping());

            await _service.ProcessAsync(BuildRequest());

            var journal = Assert.Single(_capturedJournals);
            AssertBalanced(journal);
            Assert.Equal("1008-RESERVE", journal.debitEntries.Single().debitAccountNumber);
            Assert.Equal(100_000m, journal.debitEntries.Single().debitAmount);
            Assert.Equal("1006-P-OR-L", journal.creditEntries.Single().creditAccountNumber);

            Assert.Equal(300_000m, booking.OciReserve); // 400,000 - 100,000
            Assert.True(sell.OciRecycled);

            var record = Assert.Single(_capturedRecords);
            Assert.Equal(0.25m, record.RecyclingRatio);
            Assert.Equal(100_000m, record.OciRecycledAmount);
            Assert.Equal(OciRecyclingType.Gain, record.RecyclingType);
            Assert.Equal(OciRecyclingStatus.Processed, record.RecyclingStatus);
        }

        // ════════════════════════════════════════════════════════════════
        // Single sell — loss (negative OCI reserve)
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task PartialSell_NegativeOci_RecyclesProRataAsLoss()
        {
            var booking = BuildBooking(remainingFaceValue: 15_000_000m, ociReserve: -400_000m);
            var sell = BuildSell(faceValue: 5_000_000m);
            WireCommon(booking, new[] { sell }, gl: BuildGlMapping());

            await _service.ProcessAsync(BuildRequest());

            var journal = Assert.Single(_capturedJournals);
            AssertBalanced(journal);
            // Loss: Dr PorL / Cr Reserve
            Assert.Equal("1006-P-OR-L", journal.debitEntries.Single().debitAccountNumber);
            Assert.Equal(100_000m, journal.debitEntries.Single().debitAmount);
            Assert.Equal("1008-RESERVE", journal.creditEntries.Single().creditAccountNumber);

            Assert.Equal(-300_000m, booking.OciReserve);
            var record = Assert.Single(_capturedRecords);
            Assert.Equal(OciRecyclingType.Loss, record.RecyclingType);
        }

        // ════════════════════════════════════════════════════════════════
        // Case D — OCI reserve already zero
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task ZeroOciReserve_MarksSellsRecycledWithoutPosting()
        {
            var booking = BuildBooking(remainingFaceValue: 15_000_000m, ociReserve: 0m);
            var sell = BuildSell(faceValue: 5_000_000m);
            WireCommon(booking, new[] { sell }, gl: BuildGlMapping());

            await _service.ProcessAsync(BuildRequest());

            Assert.Empty(_capturedJournals);
            Assert.True(sell.OciRecycled);

            var record = Assert.Single(_capturedRecords);
            Assert.Equal(OciRecyclingType.ZeroReserve, record.RecyclingType);
            Assert.Equal(OciRecyclingStatus.Skipped, record.RecyclingStatus);
        }

        // ════════════════════════════════════════════════════════════════
        // Multiple sequential sells — progressive reduction (PRD Case C)
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task MultipleSells_ProcessOldestFirstAndReduceRunningOciSequentially()
        {
            // Opening: 20,000,000 FV, OCI = 400,000.
            // Sell1 (older): 5,000,000 -> ratio 0.25 -> recycle 100,000 -> OCI now 300,000, FV now 15,000,000.
            // Sell2 (newer): 7,500,000 -> ratio 0.5  -> recycle 150,000 -> OCI now 150,000, FV now 7,500,000.
            var booking = BuildBooking(remainingFaceValue: 7_500_000m, ociReserve: 400_000m);
            var sell1 = BuildSell(faceValue: 5_000_000m, createdAt: DateTime.UtcNow.AddMinutes(-10));
            var sell2 = BuildSell(faceValue: 7_500_000m, createdAt: DateTime.UtcNow);
            WireCommon(booking, new[] { sell2, sell1 }, gl: BuildGlMapping()); // deliberately out of order

            await _service.ProcessAsync(BuildRequest());

            Assert.Equal(2, _capturedJournals.Count);
            AssertBalanced(_capturedJournals[0]);
            AssertBalanced(_capturedJournals[1]);
            Assert.Equal(100_000m, _capturedJournals[0].debitEntries.Single().debitAmount); // sell1 processed first
            Assert.Equal(150_000m, _capturedJournals[1].debitEntries.Single().debitAmount); // then sell2

            Assert.Equal(150_000m, booking.OciReserve);
            Assert.True(sell1.OciRecycled);
            Assert.True(sell2.OciRecycled);
        }

        // ════════════════════════════════════════════════════════════════
        // No work
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task NoPendingSells_PublishesNoRecord()
        {
            _transactionRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityTransaction, bool>>>()))
                .ReturnsAsync(new List<SecurityTransaction>());

            await _service.ProcessAsync(BuildRequest());

            Assert.Empty(_capturedJournals);
            Assert.Equal(2, _capturedLogs.Count);
            Assert.Equal("NoRecord", _capturedLogs[1].ActivityStatus);
        }

        [Fact]
        public async Task NoEligibleFvociBookingsMatchingSells_PublishesNoRecord()
        {
            var sell = BuildSell(faceValue: 5_000_000m);
            _transactionRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityTransaction, bool>>>()))
                .ReturnsAsync(new List<SecurityTransaction> { sell });
            _bookingRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityBooking, bool>>>()))
                .ReturnsAsync(new List<SecurityBooking>()); // no matching FVOCI booking

            await _service.ProcessAsync(BuildRequest());

            Assert.Empty(_capturedJournals);
            Assert.Equal("NoRecord", _capturedLogs.Last().ActivityStatus);
        }

        // ════════════════════════════════════════════════════════════════
        // Failure gates
        // ════════════════════════════════════════════════════════════════

        [Fact]
        public async Task ProductNotFound_FailsSellsWithoutPosting()
        {
            var booking = BuildBooking(remainingFaceValue: 15_000_000m, ociReserve: 400_000m);
            var sell = BuildSell(faceValue: 5_000_000m);
            _transactionRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityTransaction, bool>>>()))
                .ReturnsAsync(new List<SecurityTransaction> { sell });
            _bookingRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityBooking, bool>>>()))
                .ReturnsAsync(new List<SecurityBooking> { booking });
            _productRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<Product, bool>>>()))
                .ReturnsAsync(new List<Product>());

            await _service.ProcessAsync(BuildRequest());

            Assert.Empty(_capturedJournals);
            var record = Assert.Single(_capturedRecords);
            Assert.Equal(OciRecyclingStatus.Failed, record.RecyclingStatus);
            Assert.Equal("Product not found", record.ErrorMessage);
            Assert.False(sell.OciRecycled); // never marked — eligible for retry
        }

        [Fact]
        public async Task MissingGlMapping_FailsSellsWithoutPosting()
        {
            var booking = BuildBooking(remainingFaceValue: 15_000_000m, ociReserve: 400_000m);
            var sell = BuildSell(faceValue: 5_000_000m);
            WireCommon(booking, new[] { sell }, gl: null);

            await _service.ProcessAsync(BuildRequest());

            Assert.Empty(_capturedJournals);
            var record = Assert.Single(_capturedRecords);
            Assert.Equal("GL mapping (PortfolioCategory) not found", record.ErrorMessage);
        }

        [Fact]
        public async Task ReserveAccountNotConfigured_FailsSellsWithoutPosting()
        {
            var booking = BuildBooking(remainingFaceValue: 15_000_000m, ociReserve: 400_000m);
            var sell = BuildSell(faceValue: 5_000_000m);
            var gl = BuildGlMapping();
            gl.ReserveAccount = null;
            WireCommon(booking, new[] { sell }, gl);

            await _service.ProcessAsync(BuildRequest());

            Assert.Empty(_capturedJournals);
            var record = Assert.Single(_capturedRecords);
            Assert.Equal("ReserveAccount not configured on PortfolioCategory", record.ErrorMessage);
        }

        // ════════════════════════════════════════════════════════════════
        // Helpers
        // ════════════════════════════════════════════════════════════════

        private EocRequestModel BuildRequest() => new()
        {
            eocRunId = Guid.NewGuid(),
            coreBankingDate = _businessDate.ToString("yyyy-MM-dd"),
            branchName = "001"
        };

        private SecurityBooking BuildBooking(decimal remainingFaceValue, decimal ociReserve) => new()
        {
            Id = _bookingId,
            ProductId = _productId,
            SecurityCode = SECURITY_CODE,
            FaceValue = remainingFaceValue,
            OciReserve = ociReserve,
            Portfolio_Type_Category = Portfolio_Type_Category.FVOCI
        };

        private SecurityTransaction BuildSell(decimal faceValue, DateTime? createdAt = null) => new()
        {
            Id = Guid.NewGuid(),
            SecurityBookingId = _bookingId,
            FaceValue = faceValue,
            BookingTransactionType = BookingTransactionType.Sell,
            SettlementStatus = SettlementStatus.Settled,
            OciRecycled = false,
            Created_At = createdAt ?? DateTime.UtcNow,
            SettleDate = _businessDate
        };

        private Product BuildProduct() => new()
        {
            Id = _productId,
            SecurityCode = SECURITY_CODE,
            InstrumentName = "FGN Bonds"
        };

        private PortfolioCategory BuildGlMapping() => new()
        {
            Category = Portfolio_Type_Category.FVOCI,
            Sub_Category = Security_Category.FGN_Bonds,
            ReserveAccount = "1008-RESERVE",
            PorLAccount = "1006-P-OR-L"
        };

        private void WireCommon(SecurityBooking booking, SecurityTransaction[] sells, PortfolioCategory? gl)
        {
            _transactionRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityTransaction, bool>>>()))
                .ReturnsAsync(sells.ToList());
            _bookingRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<SecurityBooking, bool>>>()))
                .ReturnsAsync(new List<SecurityBooking> { booking });
            _productRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<Product, bool>>>()))
                .ReturnsAsync(new List<Product> { BuildProduct() });
            _glRepo
                .Setup(r => r.GetAsync(It.IsAny<Expression<Func<PortfolioCategory, bool>>>()))
                .ReturnsAsync(gl != null ? new List<PortfolioCategory> { gl } : new List<PortfolioCategory>());
        }

        private static void AssertBalanced(JournalPostModel j)
        {
            decimal dr = j.debitEntries.Sum(e => e.debitAmount);
            decimal cr = j.creditEntries.Sum(e => e.creditAmount);
            Assert.True(Math.Abs(dr - cr) < 0.01m, $"Journal unbalanced: DR={dr}, CR={cr}");
        }
    }
}
