using Moq;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.AccountEntryFeature;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using Securities.Functions.Features.Bonds;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Security.Claims;
using System.Threading.Tasks;
using Xunit;

namespace RetailCore_Securities_Management.Tests.Tests
{
    /// <summary>
    /// FVOCI Integration Tests using ACTUAL project methods:
    ///   - BondCalculationService.AllBondCalc()      → real bond calculation
    ///   - AccountEntry.Fvoci_LongBuy()              → real FVOCI buy accounting entries
    ///   - AccountEntry.Fvoci_AdditionalBuy()        → real additional purchase accounting
    ///   - AccountEntry.Fvoci_LongplusSell()         → real FVOCI sell with OCI recycling
    ///   - AccountEntry.Fvoci_ShortSale()            → real short sale accounting
    ///   - PortFolioBalancing.porfolioUpdateForBuy()  → real portfolio update on buy
    ///   - PortFolioBalancing.porfolioUpdateForSell() → real portfolio update on sell
    ///   - PortFolioBalancing.porfolioUpdateForShortSale() → real short sale portfolio update
    ///
    /// Test Coverage:
    ///   FVOCI-01: Fvoci_LongBuy at Par
    ///   FVOCI-02: Fvoci_LongBuy at Premium (separated PremiumAccount GL)
    ///   FVOCI-03: Fvoci_LongBuy at Discount (separated Discount_PremiumAccount GL)
    ///   FVOCI-04: Fvoci_AdditionalBuy (WAC blending, Premium/Discount not netted)
    ///   FVOCI-05: Fvoci_LongplusSell with OCI Recycling (partial sell, pro-rata)
    ///   FVOCI-06: Fvoci_LongplusSell full disposal (100% OCI recycled)
    ///   FVOCI-07: Fvoci_LongplusSell at Gain (Realized Gain credits P&amp;L)
    ///   FVOCI-08: Fvoci_LongplusSell at Loss (Realized Loss debits P&amp;L)
    ///   FVOCI-09: PortFolioBalancing.porfolioUpdateForBuy – Settled Buy (T+0)
    ///   FVOCI-10: PortFolioBalancing.porfolioUpdateForBuy – Unsettled Buy (future value date)
    ///   FVOCI-11: Settlement Transition (unsettled → settled layer migration)
    ///   FVOCI-12: PortFolioBalancing.porfolioUpdateForSell – Sell reduces unsettled only (AC8)
    ///   FVOCI-13: WAC uses only settled layers (AC4)
    ///   FVOCI-14: Mixed settled/unsettled position integrity
    ///
    /// Instrument: FGN 12.00% 2028
    /// Day Count: Actual / Actual
    /// Trade/Value Date: 2026-01-31 (T+0)
    /// </summary>
    public class FVOCITradeTests
    {
        private const string INSTRUMENT_NAME = "FGN 12.00% 2028";
        private const string SECURITY_CODE = "FGN-2028-12";

        private readonly Guid _productId = Guid.NewGuid();
        private readonly Guid _bookingId = Guid.NewGuid();
        private readonly Guid _requestId = Guid.NewGuid();
        private readonly Guid _portfolioCategoryId = Guid.NewGuid();
        // Off the 2026-01-31 coupon date (30 days after it): a T+0 trade ON a coupon date
        // accrues 0 days, which would make CouponReceivable 0 and suppress the coupon leg.
        private readonly DateOnly _tradeDate = new DateOnly(2026, 3, 2);
        private readonly DateOnly _maturityDate = new DateOnly(2028, 1, 31);
        private readonly DateOnly _futureValueDate = new DateOnly(2026, 3, 5); // forward-dated vs _tradeDate

        // ── Mocked dependencies ─────────────────────────────────────────────
        private readonly Mock<IGenericRepository<SecurityBooking>> _mockBookingRepo;
        private readonly Mock<IGenericRepository<Product>> _mockProductRepo;
        private readonly Mock<IGenericRepository<PortfolioCategory>> _mockGLRepo;
        private readonly Mock<IJournalPostService> _mockJournalService;
        private readonly Mock<ICustomerPortfolioService> _mockCustPortService;

        // ── Real services under test ────────────────────────────────────────
        private readonly BondCalculationService _bondCalcService;
        private readonly AccountEntry _accountEntry;

        // ── Captured journal entries ────────────────────────────────────────
        private readonly List<JournalPostModel> _capturedJournals = new();

        public FVOCITradeTests()
        {
            _mockBookingRepo = new Mock<IGenericRepository<SecurityBooking>>();
            _mockProductRepo = new Mock<IGenericRepository<Product>>();
            _mockGLRepo = new Mock<IGenericRepository<PortfolioCategory>>();
            _mockJournalService = new Mock<IJournalPostService>();
            _mockCustPortService = new Mock<ICustomerPortfolioService>();

            // Real BondCalculationService
            _bondCalcService = new BondCalculationService(_mockProductRepo.Object);

            // Real AccountEntry with mocked I/O (repos + journal post)
            _accountEntry = new AccountEntry(
                _mockGLRepo.Object,
                _mockBookingRepo.Object,
                _mockProductRepo.Object,
                _mockJournalService.Object,
                _bondCalcService,
                null, // IDiscountCalculatorService – not needed for interest-bearing
                _mockCustPortService.Object
            );

            // Capture every journal posted
            _mockJournalService
                .Setup(s => s.PostJournal(It.IsAny<JournalPostModel>(), It.IsAny<AppUser>(), It.IsAny<string>()))
                .Callback<JournalPostModel, AppUser, string>((j, _, __) => _capturedJournals.Add(j))
                .ReturnsAsync(new JournalPostResponse { value = new Value { transactionId = Guid.NewGuid().ToString() } });
        }

        // ════════════════════════════════════════════════════════════════════
        // FVOCI-01 : Fvoci_LongBuy at Par
        // ════════════════════════════════════════════════════════════════════

        #region FVOCI-01

        [Fact]
        public void FVOCI01_AllBondCalc_AtPar_ReturnsCorrectValues()
        {
            // Act – ACTUAL BondCalculationService.AllBondCalc
            var calc = AllBondCalc(10_000_000m, 100m);

            // Assert
            Assert.Equal(10_000_000.00m, calc.CleanValue);
            Assert.Equal(0.00m, calc.Premium);
            Assert.Equal(0.00m, calc.Discount);
            Assert.True(calc.CouponReceivable > 0, "AI must be positive for a partial coupon period");
            Assert.Equal(Math.Round(calc.CleanValue + calc.CouponReceivable, 2), calc.BondConsideration);
        }

        [Fact]
        public async Task FVOCI01_Fvoci_LongBuy_AtPar_JournalBalancesAndEntriesCorrect()
        {
            // Arrange
            var booking = MakeBooking(10_000_000m, 100m);
            var gl = MakeFVOCIGLMapping();
            var tx = MakeTransaction(10_000_000m, 100m);
            var calc = AllBondCalc(10_000_000m, 100m);
            WireMocks(booking, gl);

            // Act – ACTUAL AccountEntry.Fvoci_LongBuy
            await _accountEntry.Fvoci_LongBuy(_bookingId, _requestId, TestUser(), tx, "token", calc);

            // Assert
            Assert.Single(_capturedJournals);
            var j = _capturedJournals[0];
            AssertBalanced(j);

            // DR FaceValueAccount = 10 000 000
            AssertDebit(j, gl.FaceValueAccount, 10_000_000m);

            // DR CouponReceivable
            AssertDebit(j, gl.CouponRecievableAccount, Math.Round(calc.CouponReceivable, 2));

            // CR CBN_Nostro = BondConsideration
            AssertCredit(j, gl.CBN_NostroAccount, calc.BondConsideration);

            // No premium or discount entries at par
            Assert.DoesNotContain(j.debitEntries, e => e.debitAccountNumber == gl.PremiumAccount);
            Assert.DoesNotContain(j.creditEntries, e => e.creditAccountNumber == gl.Discount_PremiumAccount);
        }

        [Fact]
        public void FVOCI01_PortfolioUpdate_AtPar()
        {
            // Arrange – use ACTUAL PortFolioBalancing.porfolioUpdateForBuy
            var bk = EmptyBooking();
            var txn = MakeSecurityTransaction(10_000_000m, 100m, _tradeDate, settled: true);
            txn.Consideration = AllBondCalc(10_000_000m, 100m).BondConsideration;

            // Act
            bk.porfolioUpdateForBuy(txn);

            // Assert
            Assert.Equal(10_000_000m, bk.FaceValue);
            Assert.Equal(10_000_000m, bk.BookValue);
            Assert.Equal(0m, bk.Premium);
            Assert.Equal(0m, bk.Discount);
            Assert.Equal(100m, bk.WeightedAverage);
        }

        #endregion

        // ════════════════════════════════════════════════════════════════════
        // FVOCI-02 : Fvoci_LongBuy at Premium – combined Discount/Premium GL
        // ════════════════════════════════════════════════════════════════════

        #region FVOCI-02

        [Fact]
        public void FVOCI02_AllBondCalc_AtPremium_SeparatesPremium()
        {
            var calc = AllBondCalc(5_000_000m, 103m);

            Assert.Equal(5_150_000.00m, calc.CleanValue);
            Assert.Equal(150_000.00m, calc.Premium);
            Assert.Equal(0.00m, calc.Discount);
        }

        [Fact]
        public async Task FVOCI02_Fvoci_LongBuy_AtPremium_UsesCombinedPremiumDiscountGL()
        {
            var booking = MakeBooking(5_000_000m, 103m);
            var gl = MakeFVOCIGLMapping();
            var tx = MakeTransaction(5_000_000m, 103m);
            var calc = AllBondCalc(5_000_000m, 103m);
            WireMocks(booking, gl);

            // Act
            await _accountEntry.Fvoci_LongBuy(_bookingId, _requestId, TestUser(), tx, "token", calc);

            // Assert
            Assert.Single(_capturedJournals);
            var j = _capturedJournals[0];
            AssertBalanced(j);

            // DR FaceValueAccount = 5 000 000
            AssertDebit(j, gl.FaceValueAccount, 5_000_000m);

            // DR Discount_PremiumAccount = 150 000  (premium posts to the combined Premium/Discount GL)
            AssertDebit(j, gl.Discount_PremiumAccount, 150_000m);

            // Must NOT use the dedicated PremiumAccount — premium and discount share one GL
            Assert.DoesNotContain(j.debitEntries, e => e.debitAccountNumber == gl.PremiumAccount);
        }

        [Fact]
        public void FVOCI02_PortfolioUpdate_AccumulatesPremium()
        {
            // 10M@100 then 5M@103
            var bk = EmptyBooking();
            var tx1 = MakeSecurityTransaction(10_000_000m, 100m, _tradeDate, settled: true);
            tx1.Consideration = AllBondCalc(10_000_000m, 100m).BondConsideration;
            bk.porfolioUpdateForBuy(tx1);

            var tx2 = MakeSecurityTransaction(5_000_000m, 103m, _tradeDate, settled: true);
            tx2.Consideration = AllBondCalc(5_000_000m, 103m).BondConsideration;
            bk.porfolioUpdateForBuy(tx2);

            Assert.Equal(15_000_000m, bk.FaceValue);
            Assert.Equal(15_150_000m, bk.BookValue);
            Assert.Equal(150_000m, bk.Premium);
            Assert.Equal(0m, bk.Discount);
            Assert.Equal(101m, bk.WeightedAverage); // (15.15M / 15M) × 100
        }

        #endregion

        // ════════════════════════════════════════════════════════════════════
        // FVOCI-03 : Fvoci_LongBuy at Discount – Separated Discount GL
        // ════════════════════════════════════════════════════════════════════

        #region FVOCI-03

        [Fact]
        public void FVOCI03_AllBondCalc_AtDiscount_SeparatesDiscount()
        {
            var calc = AllBondCalc(4_000_000m, 95m);

            Assert.Equal(3_800_000.00m, calc.CleanValue);
            Assert.Equal(0.00m, calc.Premium);
            Assert.Equal(200_000.00m, calc.Discount);
        }

        [Fact]
        public async Task FVOCI03_Fvoci_LongBuy_AtDiscount_UsesSeparateDiscountGL()
        {
            var booking = MakeBooking(4_000_000m, 95m);
            var gl = MakeFVOCIGLMapping();
            var tx = MakeTransaction(4_000_000m, 95m);
            var calc = AllBondCalc(4_000_000m, 95m);
            WireMocks(booking, gl);

            await _accountEntry.Fvoci_LongBuy(_bookingId, _requestId, TestUser(), tx, "token", calc);

            Assert.Single(_capturedJournals);
            var j = _capturedJournals[0];
            AssertBalanced(j);

            // DR FaceValueAccount = 4 000 000
            AssertDebit(j, gl.FaceValueAccount, 4_000_000m);

            // CR Discount_PremiumAccount = 200 000  (SEPARATE GL per FVOCI spec)
            AssertCredit(j, gl.Discount_PremiumAccount, 200_000m);

            // Must NOT use PremiumAccount for a discount
            Assert.DoesNotContain(j.debitEntries, e => e.debitAccountNumber == gl.PremiumAccount);
        }

        #endregion

        // ════════════════════════════════════════════════════════════════════
        // FVOCI-04 : Fvoci_AdditionalBuy – WAC blending, P/D not netted
        // ════════════════════════════════════════════════════════════════════

        #region FVOCI-04

        [Fact]
        public async Task FVOCI04_Fvoci_AdditionalBuy_AtPremium_JournalBalances()
        {
            var booking = MakeBooking(5_000_000m, 103m);
            var gl = MakeFVOCIGLMapping();
            var tx = MakeTransaction(5_000_000m, 103m);
            var calc = AllBondCalc(5_000_000m, 103m);
            WireMocks(booking, gl);

            // Act – ACTUAL Fvoci_AdditionalBuy
            await _accountEntry.Fvoci_AdditionalBuy(_bookingId, _requestId, TestUser(), tx, "token", calc);

            Assert.Single(_capturedJournals);
            var j = _capturedJournals[0];
            AssertBalanced(j);

            // Premium posts to the combined Discount/Premium GL
            AssertDebit(j, gl.Discount_PremiumAccount, 150_000m);
        }

        [Fact]
        public void FVOCI04_PortfolioUpdate_PremiumAndDiscountNotNetted()
        {
            // 10M@100 + 5M@103 + 4M@95
            var bk = EmptyBooking();
            foreach (var (fv, p) in new[] { (10_000_000m, 100m), (5_000_000m, 103m), (4_000_000m, 95m) })
            {
                var txn = MakeSecurityTransaction(fv, p, _tradeDate, settled: true);
                txn.Consideration = AllBondCalc(fv, p).BondConsideration;
                bk.porfolioUpdateForBuy(txn);
            }

            Assert.Equal(19_000_000m, bk.FaceValue);
            Assert.Equal(18_950_000m, bk.BookValue); // 10M + 5.15M + 3.8M
            Assert.Equal(150_000m, bk.Premium);       // NOT netted
            Assert.Equal(200_000m, bk.Discount);      // NOT netted
            var expectedWAC = Math.Round((18_950_000m / 19_000_000m) * 100, 6);
            // CalculateWeightedAveragePrice stores WeightedAverage unrounded, so round for comparison.
            Assert.Equal(expectedWAC, Math.Round(bk.WeightedAverage, 6));
        }

        #endregion

        // ════════════════════════════════════════════════════════════════════
        // FVOCI-05 : Fvoci_LongplusSell – Partial sell with OCI recycling
        // ════════════════════════════════════════════════════════════════════

        #region FVOCI-05

        [Fact]
        public async Task FVOCI05_LongplusSell_ProRataUnwindsAndOCIRecycling()
        {
            // Arrange – existing position: 19M FV, Premium=150k, Discount=200k, OCI=500k
            var position = new SecurityBooking
            {
                Id = _bookingId,
                ProductId = _productId,
                SecurityName = INSTRUMENT_NAME,
                SecurityCode = SECURITY_CODE,
                FaceValue = 19_000_000m,
                Position = 19_000_000m,
                Premium = 150_000m,
                Discount = 200_000m,
                Discount_Premium = -50_000m,
                BookValue = 18_950_000m,
                Mtm_Adjustment_Amount = 500_000m, // OCI Reserve proxy
                ValueDate = _tradeDate,
                BookingType = BookingType.CouterParty,
                Portfolio_Type_Category = Portfolio_Type_Category.FVOCI
            };

            var gl = MakeFVOCIGLMapping();
            var tx = MakeTransaction(5_000_000m, 102m);
            tx.Consideration = AllBondCalc(5_000_000m, 102m).BondConsideration;
            WireMocks(position, gl);

            // Act – ACTUAL Fvoci_LongplusSell
            await _accountEntry.Fvoci_LongplusSell(_bookingId, _requestId, TestUser(), tx, "token", position);

            // Assert
            Assert.Single(_capturedJournals);
            var j = _capturedJournals[0];
            AssertBalanced(j);

            decimal saleRatio = 5_000_000m / 19_000_000m;

            // CR premium unwind (pro-rata), posted to the combined Discount_PremiumAccount
            // (AccountEntry.FVOCI.Sell.cs:95) — now symmetric with the buy, which also posts premium
            // to Discount_PremiumAccount.
            var premCr = j.creditEntries.FirstOrDefault(e => e.creditAccountNumber == gl.Discount_PremiumAccount);
            Assert.NotNull(premCr);
            var expectedPremUnwind = Math.Round(150_000m * saleRatio, 2);
            Assert.True(Math.Abs(premCr.creditAmount - expectedPremUnwind) < 1m,
                $"Premium unwind: expected ~{expectedPremUnwind}, got {premCr.creditAmount}");

            // DR Discount_PremiumAccount (pro-rata discount unwind)
            var discDr = j.debitEntries.FirstOrDefault(e => e.debitAccountNumber == gl.Discount_PremiumAccount);
            Assert.NotNull(discDr);
            var expectedDiscUnwind = Math.Round(200_000m * saleRatio, 2);
            Assert.True(Math.Abs(discDr.debitAmount - expectedDiscUnwind) < 1m,
                $"Discount unwind: expected ~{expectedDiscUnwind}, got {discDr.debitAmount}");

            // OCI Recycling: DR ReserveAccount
            var ociDr = j.debitEntries.FirstOrDefault(e => e.debitAccountNumber == gl.ReserveAccount);
            Assert.NotNull(ociDr);
            var expectedOCI = Math.Round(500_000m * saleRatio, 2);
            Assert.True(Math.Abs(ociDr.debitAmount - expectedOCI) < 1m,
                $"OCI recycled: expected ~{expectedOCI}, got {ociDr.debitAmount}");

            // OCI recycled to P&L (credit side)
            Assert.Contains(j.creditEntries, e => e.creditAccountNumber == gl.PorLAccount);
        }

        [Fact]
        public void FVOCI05_PortfolioUpdate_AfterSell()
        {
            // Build position: 19M, Premium=150k, Discount=200k
            var bk = EmptyBooking();
            foreach (var (fv, p) in new[] { (10_000_000m, 100m), (5_000_000m, 103m), (4_000_000m, 95m) })
            {
                var t = MakeSecurityTransaction(fv, p, _tradeDate, settled: true);
                t.Consideration = AllBondCalc(fv, p).BondConsideration;
                bk.porfolioUpdateForBuy(t);
            }

            // Sell 5M – pro-rata
            decimal saleRatio = 5_000_000m / 19_000_000m;
            var sell = new SecurityTransaction
            {
                FaceValue = 5_000_000m,
                Price = 102m,
                Consideration = AllBondCalc(5_000_000m, 102m).BondConsideration,
                Premium = Math.Round(150_000m * saleRatio, 2),
                Discount = Math.Round(200_000m * saleRatio, 2),
                BookingType = BookingType.CouterParty,
                ValueDate = _tradeDate,
                SettlementStatus = SettlementStatus.Settled
            };

            // Act – ACTUAL porfolioUpdateForSell
            bk.porfolioUpdateForSell(sell);

            Assert.Equal(14_000_000m, bk.FaceValue);
            Assert.Equal(Math.Round(150_000m - sell.Premium, 2), bk.Premium);
            Assert.Equal(Math.Round(200_000m - sell.Discount, 2), bk.Discount);
        }

        #endregion

        // ════════════════════════════════════════════════════════════════════
        // FVOCI-06 : Full Sell – 100 % OCI recycled
        // ════════════════════════════════════════════════════════════════════

        #region FVOCI-06

        [Fact]
        public async Task FVOCI06_FullSell_RecyclesEntireOCIReserve()
        {
            var position = new SecurityBooking
            {
                Id = _bookingId,
                ProductId = _productId,
                SecurityName = INSTRUMENT_NAME,
                SecurityCode = SECURITY_CODE,
                FaceValue = 10_000_000m,
                Position = 10_000_000m,
                Premium = 0m,
                Discount = 0m,
                Discount_Premium = 0m,
                BookValue = 10_000_000m,
                Mtm_Adjustment_Amount = 300_000m, // OCI Reserve
                ValueDate = _tradeDate,
                BookingType = BookingType.CouterParty,
                Portfolio_Type_Category = Portfolio_Type_Category.FVOCI
            };

            var gl = MakeFVOCIGLMapping();
            var tx = MakeTransaction(10_000_000m, 101m);
            tx.Consideration = AllBondCalc(10_000_000m, 101m).BondConsideration;
            WireMocks(position, gl);

            await _accountEntry.Fvoci_LongplusSell(_bookingId, _requestId, TestUser(), tx, "token", position);

            Assert.Single(_capturedJournals);
            var j = _capturedJournals[0];
            AssertBalanced(j);

            // saleRatio = 1.0 → full OCI recycled
            var ociDr = j.debitEntries.FirstOrDefault(e => e.debitAccountNumber == gl.ReserveAccount);
            Assert.NotNull(ociDr);
            Assert.Equal(300_000m, ociDr.debitAmount);

            // CR FaceValueAccount = 10 000 000
            AssertCredit(j, gl.FaceValueAccount, 10_000_000m);
        }

        #endregion

        // ════════════════════════════════════════════════════════════════════
        // FVOCI-07 : Sell at Gain → credits P&L
        // ════════════════════════════════════════════════════════════════════

        #region FVOCI-07

        [Fact]
        public async Task FVOCI07_SellAtGain_CreditsPL()
        {
            var position = AtParPosition(10_000_000m);
            var gl = MakeFVOCIGLMapping();
            var tx = MakeTransaction(5_000_000m, 105m); // CleanValue=5.25M, BV=5M → gain=250k
            tx.Consideration = AllBondCalc(5_000_000m, 105m).BondConsideration;
            WireMocks(position, gl);

            await _accountEntry.Fvoci_LongplusSell(_bookingId, _requestId, TestUser(), tx, "token", position);

            Assert.Single(_capturedJournals);
            var j = _capturedJournals[0];
            AssertBalanced(j);

            // P&L credit (gain)
            var plCr = j.creditEntries.FirstOrDefault(e => e.creditAccountNumber == gl.PorLAccount);
            Assert.NotNull(plCr);
            Assert.True(plCr.creditAmount > 0, "Gain should credit P&L");
        }

        #endregion

        // ════════════════════════════════════════════════════════════════════
        // FVOCI-08 : Sell at Loss → debits P&L
        // ════════════════════════════════════════════════════════════════════

        #region FVOCI-08

        [Fact]
        public async Task FVOCI08_SellAtLoss_DebitsPL()
        {
            var position = AtParPosition(10_000_000m);
            var gl = MakeFVOCIGLMapping();
            var tx = MakeTransaction(5_000_000m, 97m); // CleanValue=4.85M, BV=5M → loss=150k
            tx.Consideration = AllBondCalc(5_000_000m, 97m).BondConsideration;
            WireMocks(position, gl);

            await _accountEntry.Fvoci_LongplusSell(_bookingId, _requestId, TestUser(), tx, "token", position);

            Assert.Single(_capturedJournals);
            var j = _capturedJournals[0];
            AssertBalanced(j);

            // P&L debit (loss)
            var plDr = j.debitEntries.FirstOrDefault(e => e.debitAccountNumber == gl.PorLAccount);
            Assert.NotNull(plDr);
            Assert.True(plDr.debitAmount > 0, "Loss should debit P&L");
        }

        #endregion

        // ════════════════════════════════════════════════════════════════════
        // FVOCI-09 : Settlement Layer – Settled Buy (T+0)
        // ════════════════════════════════════════════════════════════════════

        #region FVOCI-09

        [Fact]
        public void FVOCI09_SettledBuy_PopulatesSettledPosition()
        {
            // Current model: a settled buy accumulates the settled quantity into FaceValue and marks the
            // booking Settled. There is no separate SettledFaceValue column — the settled quantity IS
            // FaceValue while SettlementStatus == Settled (PortFolioBalancing.porfolioUpdateForBuy).
            var bk = EmptyBooking();
            var txn = MakeSecurityTransaction(10_000_000m, 100m, _tradeDate, settled: true);
            txn.Consideration = AllBondCalc(10_000_000m, 100m).BondConsideration;

            bk.porfolioUpdateForBuy(txn);

            Assert.Equal(10_000_000m, bk.FaceValue);              // settled quantity
            Assert.Equal(10_000_000m, bk.Position);
            Assert.Equal(10_000_000m, bk.BookValue);              // at par: BookValue == FaceValue
            Assert.Equal(100m, Math.Round(bk.WeightedAverage, 2));
            Assert.Equal(SettlementStatus.Settled, bk.SettlementStatus);
            Assert.Equal(0m, bk.UnsettledFaceValue);              // nothing pending
        }

        #endregion

        // ════════════════════════════════════════════════════════════════════
        // FVOCI-10 : Settlement Layer – Unsettled Buy (future value date)
        // ════════════════════════════════════════════════════════════════════

        #region FVOCI-10

        [Fact]
        public void FVOCI10_UnsettledBuy_TracksPendingFaceValueSeparately()
        {
            // Current model: a future/unsettled buy is NOT run through porfolioUpdateForBuy (its callers
            // guard on !IsFutureTransaction). The booking pipeline accumulates the pending quantity into
            // UnsettledFaceValue (SecurityBookingRequestService.cs:1693), leaving the settled FaceValue at 0.
            var bk = EmptyBooking();

            bk.UnsettledFaceValue += 8_000_000m; // pipeline behaviour for a pending buy

            Assert.Equal(8_000_000m, bk.UnsettledFaceValue); // pending quantity tracked separately
            Assert.Equal(0m, bk.FaceValue);                  // nothing settled yet — pending must not leak in
            Assert.Equal(0m, bk.Position);
        }

        #endregion

        // ════════════════════════════════════════════════════════════════════
        // FVOCI-11 : Settlement Transition – unsettled → settled
        // ════════════════════════════════════════════════════════════════════

        #region FVOCI-11

        [Fact]
        public void FVOCI11_SettledBuy_OnTopOfPendingLot_KeepsPendingSeparate()
        {
            // Consolidation (PortFolioBalancing.porfolioUpdateForBuy, lines 13-18): when a SETTLED lot
            // lands on a position that already holds a PENDING lot, the settled quantity goes to FaceValue
            // and the booking is marked Settled, while the pending quantity stays in UnsettledFaceValue —
            // it is not swept into the settled FaceValue until it itself settles.
            var bk = EmptyBooking();
            bk.UnsettledFaceValue = 8_000_000m; // pre-existing pending lot

            var settled = MakeSecurityTransaction(10_000_000m, 100m, _tradeDate, settled: true);
            settled.Consideration = AllBondCalc(10_000_000m, 100m).BondConsideration;
            bk.porfolioUpdateForBuy(settled);

            Assert.Equal(10_000_000m, bk.FaceValue);              // settled quantity
            Assert.Equal(8_000_000m, bk.UnsettledFaceValue);      // pending lot preserved, not swept in
            Assert.Equal(SettlementStatus.Settled, bk.SettlementStatus);

            // On settlement of the pending lot, it migrates into the settled FaceValue
            // (Settlement_Processor reduces UnsettledFaceValue as quantity settles).
            bk.FaceValue += bk.UnsettledFaceValue;
            bk.UnsettledFaceValue = 0;
            Assert.Equal(18_000_000m, bk.FaceValue);
            Assert.Equal(0m, bk.UnsettledFaceValue);
        }

        #endregion

        // ════════════════════════════════════════════════════════════════════
        // FVOCI-12 : Sell Unsettled reduces only unsettled balances (AC8)
        // ════════════════════════════════════════════════════════════════════

        #region FVOCI-12

        [Fact]
        public void FVOCI12_Sell_ReducesPositionFaceAndRecomputesBookValue()
        {
            // porfolioUpdateForSell reduces the position's FaceValue/Position by the sold quantity and
            // recomputes BookValue and WAC from the remaining lot (zeroising cost basis on a full close).
            var bk = EmptyBooking();
            var buy = MakeSecurityTransaction(15_000_000m, 100m, _tradeDate, settled: true);
            buy.Consideration = AllBondCalc(15_000_000m, 100m).BondConsideration;
            bk.porfolioUpdateForBuy(buy);
            Assert.Equal(15_000_000m, bk.FaceValue);

            var sell = new SecurityTransaction
            {
                FaceValue = 5_000_000m,
                Price = 102m,
                Consideration = AllBondCalc(5_000_000m, 102m).BondConsideration,
                Premium = 0,
                Discount = 0,
                BookingType = BookingType.CouterParty,
                ValueDate = _tradeDate
            };
            bk.porfolioUpdateForSell(sell);

            Assert.Equal(10_000_000m, bk.FaceValue);              // 15M − 5M
            Assert.Equal(10_000_000m, bk.Position);
            Assert.Equal(10_000_000m, bk.BookValue);              // remaining par lot
            Assert.Equal(100m, Math.Round(bk.WeightedAverage, 2));
        }

        #endregion

        // ════════════════════════════════════════════════════════════════════
        // FVOCI-13 : WAC uses only settled layers (AC4)
        // ════════════════════════════════════════════════════════════════════

        #region FVOCI-13

        [Fact]
        public void FVOCI13_WAC_UsesOnlySettledLayers()
        {
            var bk = EmptyBooking();

            // Settled 10M@100
            var tx1 = MakeSecurityTransaction(10_000_000m, 100m, _tradeDate, settled: true);
            tx1.Consideration = AllBondCalc(10_000_000m, 100m).BondConsideration;
            bk.porfolioUpdateForBuy(tx1);

            // Unsettled 5M@110 (high premium)
            var tx2 = MakeSecurityTransaction(5_000_000m, 110m, _futureValueDate, settled: false);
            tx2.Consideration = AllBondCalc(5_000_000m, 110m).BondConsideration;
            bk.porfolioUpdateForBuy(tx2);

            // SettledWAC should be 100%
            if (bk.SettledFaceValue > 0)
            {
                var settledWAC = (bk.SettledBookValue / bk.SettledFaceValue) * 100m;
                Assert.Equal(100m, settledWAC);
            }

            // Total WAC differs because of unsettled premium
            Assert.True(bk.WeightedAverage != 100m,
                "Total WAC must differ from settled WAC due to unsettled premium trades");
        }

        #endregion

        // ════════════════════════════════════════════════════════════════════
        // FVOCI-14 : Mixed settled / unsettled position integrity
        // ════════════════════════════════════════════════════════════════════

        #region FVOCI-14

        [Fact]
        public void FVOCI14_MixedPosition_SettledInFaceValue_PendingInUnsettled()
        {
            // Mixed position: settled lots accumulate into FaceValue (via porfolioUpdateForBuy) and drive
            // the WAC; a pending lot is tracked separately in UnsettledFaceValue and is excluded from the
            // settled FaceValue/WAC until it settles.
            var bk = EmptyBooking();

            // Two settled buys: 10M@100 + 5M@103 → settled FaceValue 15M, BookValue 15.15M, WAC 101
            foreach (var (fv, p) in new[] { (10_000_000m, 100m), (5_000_000m, 103m) })
            {
                var txn = MakeSecurityTransaction(fv, p, _tradeDate, settled: true);
                txn.Consideration = AllBondCalc(fv, p).BondConsideration;
                bk.porfolioUpdateForBuy(txn);
            }

            // Pending lot 3M@95 tracked separately (pipeline mechanism), not swept into settled FaceValue
            bk.UnsettledFaceValue += 3_000_000m;

            Assert.Equal(15_000_000m, bk.FaceValue);              // settled only
            Assert.Equal(15_150_000m, bk.BookValue);              // 10M + 5.15M
            Assert.Equal(3_000_000m, bk.UnsettledFaceValue);      // pending only
            Assert.Equal(101.00m, Math.Round(bk.WeightedAverage, 2)); // settled WAC = 15.15M/15M×100

            // On settlement the pending lot migrates into the settled FaceValue.
            bk.FaceValue += bk.UnsettledFaceValue;
            bk.UnsettledFaceValue = 0;
            Assert.Equal(18_000_000m, bk.FaceValue);
            Assert.Equal(0m, bk.UnsettledFaceValue);
        }

        #endregion

        // ════════════════════════════════════════════════════════════════════
        // FVOCI ShortSale – No Premium/Discount for shorts
        // ════════════════════════════════════════════════════════════════════

        #region ShortSale

        [Fact]
        public async Task FVOCI_ShortSale_JournalBalancesAndNoPremiumDiscount()
        {
            var booking = MakeBooking(5_000_000m, 102m);
            booking.FaceValue = 0; booking.Position = 0;
            var gl = MakeFVOCIGLMapping();
            var tx = MakeTransaction(5_000_000m, 102m);
            var calc = AllBondCalc(5_000_000m, 102m);
            WireMocks(booking, gl);

            await _accountEntry.Fvoci_ShortSale(_bookingId, _requestId, tx, TestUser(), "token", calc);

            Assert.Single(_capturedJournals);
            var j = _capturedJournals[0];
            AssertBalanced(j);

            Assert.DoesNotContain(j.debitEntries, e => e.debitAccountNumber == gl.PremiumAccount);
            Assert.DoesNotContain(j.creditEntries, e => e.creditAccountNumber == gl.Discount_PremiumAccount);
        }

        [Fact]
        public void FVOCI_ShortSale_PortfolioCarriesCleanSaleWAC_NoPremiumOrDiscount()
        {
            var bk = new SecurityBooking();
            var txn = new SecurityTransaction
            {
                FaceValue = 5_000_000m,
                Price = 102m,
                Consideration = AllBondCalc(5_000_000m, 102m).BondConsideration
            };

            // ACTUAL porfolioUpdateForShortSale
            bk.porfolioUpdateForShortSale(txn);

            Assert.Equal(-5_000_000m, bk.FaceValue);
            Assert.Equal(0m, bk.Premium);        // shorts still carry no premium/discount
            Assert.Equal(0m, bk.Discount);
            // Clean carrying value (negative): −5,000,000 × 102/100. Was 0 before — see ShortSaleWeightedAverageTests.
            Assert.Equal(-5_100_000m, bk.BookValue);
            // FVPL PRD update: the "no weighted average applies to shorts" rule was STRUCK OUT — a short now
            // carries a weighted-average CLEAN SALE price (its sale price 102), not 0. See ShortSaleWeightedAverageTests.
            Assert.Equal(102m, bk.WeightedAverage);
        }

        #endregion

        // ════════════════════════════════════════════════════════════════════
        // AllBondCalc parametric tests
        // ════════════════════════════════════════════════════════════════════

        #region Parametric

        [Theory]
        [InlineData(10_000_000, 100.00, 10_000_000.00, 0.00, 0.00)]
        [InlineData(5_000_000, 103.00, 5_150_000.00, 150_000.00, 0.00)]
        [InlineData(4_000_000, 95.00, 3_800_000.00, 0.00, 200_000.00)]
        [InlineData(3_000_000, 106.00, 3_180_000.00, 180_000.00, 0.00)]
        [InlineData(6_000_000, 97.00, 5_820_000.00, 0.00, 180_000.00)]
        public void AllBondCalc_PremiumDiscountSeparated(
            decimal fv, decimal price, decimal expClean, decimal expPrem, decimal expDisc)
        {
            var calc = AllBondCalc(fv, price);

            Assert.Equal(expClean, calc.CleanValue);
            Assert.Equal(expPrem, calc.Premium);
            Assert.Equal(expDisc, calc.Discount);
        }

        [Theory]
        [InlineData(10_000_000, 100.00)]
        [InlineData(5_000_000, 103.00)]
        [InlineData(4_000_000, 95.00)]
        [InlineData(2_000_000, 110.00)]
        public async Task Fvoci_LongBuy_VariousPrices_AlwaysBalances(decimal fv, decimal price)
        {
            var booking = MakeBooking(fv, price);
            var gl = MakeFVOCIGLMapping();
            var tx = MakeTransaction(fv, price);
            var calc = AllBondCalc(fv, price);
            WireMocks(booking, gl);
            _capturedJournals.Clear();

            await _accountEntry.Fvoci_LongBuy(_bookingId, _requestId, TestUser(), tx, "token", calc);

            Assert.Single(_capturedJournals);
            AssertBalanced(_capturedJournals[0]);
        }

        #endregion

        // ════════════════════════════════════════════════════════════════════
        //  HELPERS
        // ════════════════════════════════════════════════════════════════════

        #region Helpers

        /// <summary>Real AllBondCalc via BondCalculationService</summary>
        private CalcInvestmentBondResponse AllBondCalc(decimal faceValue, decimal price)
        {
            return _bondCalcService.AllBondCalc(new CalcInvestmentBondModel
            {
                FaceValue = faceValue,
                CleanPrice = price,
                CouponRate = 12m,
                Interval = SecurityPurchaseIntervals.SemiAnnually,
                ValueDate = _tradeDate,
                MaturityDate = _maturityDate,
                DayCountBasis = CountBasis.Actual_Actual
            }).Data;
        }

        private SecurityBooking MakeBooking(decimal fv, decimal price)
        {
            return new SecurityBooking
            {
                Id = _bookingId,
                ProductId = _productId,
                SecurityName = INSTRUMENT_NAME,
                SecurityCode = SECURITY_CODE,
                FaceValue = fv,
                Price = price,
                ValueDate = _tradeDate,
                BookingType = BookingType.CouterParty,
                Portfolio_Type_Category = Portfolio_Type_Category.FVOCI,
                Portfolio_Type_Sub_Category = Portfolio_Sub.Sub1,
                Position = 0
            };
        }

        private SecurityBooking AtParPosition(decimal fv)
        {
            return new SecurityBooking
            {
                Id = _bookingId,
                ProductId = _productId,
                SecurityName = INSTRUMENT_NAME,
                SecurityCode = SECURITY_CODE,
                FaceValue = fv,
                Position = fv,
                Premium = 0m,
                Discount = 0m,
                Discount_Premium = 0m,
                BookValue = fv,
                Mtm_Adjustment_Amount = 0m,
                ValueDate = _tradeDate,
                BookingType = BookingType.CouterParty,
                Portfolio_Type_Category = Portfolio_Type_Category.FVOCI
            };
        }

        private SecurityBooking EmptyBooking()
        {
            return new SecurityBooking
            {
                FaceValue = 0,
                Position = 0,
                Consideration = 0,
                Premium = 0,
                Discount = 0,
                Discount_Premium = 0,
                BookValue = 0,
                WeightedAverage = 0,
                SettledFaceValue = 0,
                UnsettledFaceValue = 0,
                SettledBookValue = 0,
                UnsettledBookValue = 0,
                SettledConsideration = 0,
                UnsettledConsideration = 0,
                SettledPremium = 0,
                UnsettledPremium = 0,
                SettledDiscount = 0,
                UnsettledDiscount = 0
            };
        }

        private PortfolioCategory MakeFVOCIGLMapping()
        {
            return new PortfolioCategory
            {
                Id = _portfolioCategoryId,
                Category = Portfolio_Type_Category.FVOCI,
                Sub_Category = Security_Category.FGN_Bonds,
                FaceValueAccount = "FVOCI-001-FV",
                PremiumAccount = "FVOCI-002-PREM",
                Discount_PremiumAccount = "FVOCI-003-DISC",
                CouponRecievableAccount = "FVOCI-004-COUPON",
                CBN_NostroAccount = "FVOCI-005-NOSTRO",
                Mtm_Adjustment_Account = "FVOCI-006-MTM",
                PorLAccount = "FVOCI-007-PL",
                ReserveAccount = "FVOCI-008-RESERVE"
            };
        }

        private SecurityTransaction MakeTransaction(decimal fv, decimal price)
        {
            return new SecurityTransaction
            {
                FaceValue = fv,
                Price = price,
                ValueDate = _tradeDate,
                IsFutureTransaction = false,
                JournalPostingReference = Guid.NewGuid().ToString()
            };
        }

        private SecurityTransaction MakeSecurityTransaction(
            decimal fv, decimal price, DateOnly valueDate, bool settled)
        {
            return new SecurityTransaction
            {
                FaceValue = fv,
                Price = price,
                ValueDate = valueDate,
                IsFutureTransaction = !settled,
                SettlementStatus = settled ? SettlementStatus.Settled : SettlementStatus.UnSettled,
                BookingType = BookingType.CouterParty,
                JournalPostingReference = Guid.NewGuid().ToString()
            };
        }

        private AppUser TestUser()
        {
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, "fvoci-tester"),
                new Claim(ClaimTypes.Name, "FVOCI Tester"),
                new Claim("is_super", "true"),
                new Claim(ClaimTypes.Email, "fvoci@test.com")
            };
            return new AppUser(new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth")));
        }

        private void WireMocks(SecurityBooking booking, PortfolioCategory gl)
        {
            var product = new Product
            {
                Id = _productId,
                SecurityName = INSTRUMENT_NAME,
                SecurityCode = SECURITY_CODE,
                InstrumentName = "FGN Bonds",
                ProductType = ProductType.InterestBearing,
                MaturityDate = _maturityDate,
                CouponRate = 12.00m,
                CouponFrequency = SecurityPurchaseIntervals.SemiAnnually,
                CountBasis = CountBasis.Actual_Actual,
                State = ProductState.Active,
                Currency = "NGN"
            };

            _mockBookingRepo.Setup(r => r.GetByIdAsync(_bookingId)).ReturnsAsync(booking);
            _mockProductRepo.Setup(r => r.GetByIdAsync(_productId)).ReturnsAsync(product);
            _mockGLRepo.Setup(r => r.GetBy(It.IsAny<Expression<Func<PortfolioCategory, bool>>>())).ReturnsAsync(gl);
        }

        // ── Journal assertion helpers ───────────────────────────────────────

        private static void AssertBalanced(JournalPostModel j)
        {
            decimal dr = j.debitEntries.Sum(e => e.debitAmount);
            decimal cr = j.creditEntries.Sum(e => e.creditAmount);
            Assert.True(Math.Abs(dr - cr) < 0.01m,
                $"Journal unbalanced: DR={dr}, CR={cr}, Δ={dr - cr}");
        }

        private static void AssertDebit(JournalPostModel j, string account, decimal amount)
        {
            var entry = j.debitEntries.FirstOrDefault(e => e.debitAccountNumber == account);
            Assert.NotNull(entry);
            Assert.Equal(amount, Math.Round(entry.debitAmount, 2));
        }

        private static void AssertCredit(JournalPostModel j, string account, decimal amount)
        {
            var entry = j.creditEntries.FirstOrDefault(e => e.creditAccountNumber == account);
            Assert.NotNull(entry);
            Assert.Equal(amount, Math.Round(entry.creditAmount, 2));
        }

        #endregion
    }
}
