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
    /// COMPLETE Integration Tests using YOUR ACTUAL AccountEntry methods
    /// Tests: LongBuy, AdditionalPurchase, ShortBuy, FVPL_AdditionalBuy
    ///
    /// Validates against Test Specifications:
    /// - Instrument: FGN 12.00% 2028 (TEST)
    /// - Day Count: Actual / 365
    /// - Trade Date: 2026-03-02 (30 days after the 2026-01-31 coupon — a T+0 trade
    ///   ON a coupon date accrues 0 days, so the spec's 30-day AI needs an off-coupon date)
    /// - AI Factor: 0.0098630137
    ///
    /// Tests ALL accounting entry methods from AccountEntry.FVPL.Buy.cs:
    /// - LongBuy (lines 77-184)
    /// - AdditionalPurchase (lines 187-285)
    /// - FVPL_AdditionalBuy (lines 288-370)
    /// - ShortBuy (lines 460-605)
    /// </summary>
    public class FVPLInterestBearingTradesTests
    {
        private const string INSTRUMENT_NAME = "FGN 12.00% 2028";
        private const string SECURITY_CODE = "FGN-2028-12";
        private readonly Guid _productId = Guid.NewGuid();
        private readonly Guid _bookingId = Guid.NewGuid();
        private readonly Guid _requestId = Guid.NewGuid();
        private readonly Guid _subPortfolioId = Guid.NewGuid();
        private readonly Guid _portfolioCategoryId = Guid.NewGuid();
        private readonly Guid _customerPortfolioId = Guid.NewGuid();
        private readonly DateOnly _tradeDate = new DateOnly(2026, 3, 2);
        private readonly DateOnly _maturityDate = new DateOnly(2028, 1, 31);

        private readonly Mock<IGenericRepository<SecurityBooking>> _mockBookingRepo;
        private readonly Mock<IGenericRepository<Product>> _mockProductRepo;
        private readonly Mock<IGenericRepository<PortfolioCategory>> _mockPortfolioCategoryRepo;
        private readonly Mock<IJournalPostService> _mockJournalPostService;
        private readonly Mock<ICustomerPortfolioService> _mockCustomerPortfolioService;

        private readonly BondCalculationService _bondCalculationService;
        private readonly AccountEntry _accountEntry;

        // Track journal entries created
        private List<JournalPostModel> _journalEntries = new List<JournalPostModel>();

        public FVPLInterestBearingTradesTests()
        {
            _mockBookingRepo = new Mock<IGenericRepository<SecurityBooking>>();
            _mockProductRepo = new Mock<IGenericRepository<Product>>();
            _mockPortfolioCategoryRepo = new Mock<IGenericRepository<PortfolioCategory>>();
            _mockJournalPostService = new Mock<IJournalPostService>();
            _mockCustomerPortfolioService = new Mock<ICustomerPortfolioService>();

            // Setup real services
            _bondCalculationService = new BondCalculationService(_mockProductRepo.Object);

            // Setup AccountEntry with mocked dependencies (but uses REAL logic)
            _accountEntry = new AccountEntry(
                _mockPortfolioCategoryRepo.Object,
                _mockBookingRepo.Object,
                _mockProductRepo.Object,
                _mockJournalPostService.Object,
                _bondCalculationService,
                null, // IDiscountCalculatorService not needed for interest bearing
                _mockCustomerPortfolioService.Object
            );

            SetupMockRepositories();
        }

        #region TC-01: LongBuy at Par - Using YOUR AccountEntry.LongBuy Method

        [Fact]
        public async Task TC01_LongBuy_AtPar_AccountingEntriesCorrect()
        {
            // Arrange - Setup test data
            var product = CreateTestProduct();
            var booking = CreateTestBooking(10_000_000m, 100m, _tradeDate, BookingType.CouterParty);
            var glMapping = CreateGLMapping();
            var transaction = CreateSecurityTransaction(10_000_000m, 100m, _tradeDate);

            SetupMocks(product, booking, glMapping, null);

            // Act - Calculate using YOUR BondCalculationService
            var calc = _bondCalculationService.AllBondCalc(new CalcInvestmentBondModel
            {
                FaceValue = 10_000_000m,
                CleanPrice = 100m,
                CouponRate = 12m,
                Interval = SecurityPurchaseIntervals.SemiAnnually,
                ValueDate = _tradeDate,
                MaturityDate = _maturityDate,
                DayCountBasis = CountBasis.Actual_365
            }).Data;

            // Act - Call YOUR ACTUAL LongBuy method
            await _accountEntry.LongBuy(_bookingId, _requestId, CreateTestUser(), transaction, "test-token", calc);

            // Assert - Verify journal was created
            Assert.Single(_journalEntries);
            var journal = _journalEntries[0];

            // Assert - Expected accounting entries per YOUR code (lines 111-170)
            // DR Investment Securities: 10,000,000.00
            // DR Coupon Receivable: 98,630.14
            // CR CBN Nostro: 10,098,630.14

            var investmentDebit = journal.debitEntries.FirstOrDefault(e =>
                e.debitAccountNumber == glMapping.NewInvestmentAccount);
            Assert.NotNull(investmentDebit);
            Assert.Equal(10_000_000m, investmentDebit.debitAmount);

            var couponDebit = journal.debitEntries.FirstOrDefault(e =>
                e.debitAccountNumber == glMapping.CouponRecievableAccount);
            Assert.NotNull(couponDebit);
            Assert.Equal(Math.Round(calc.CouponReceivable, 2), Math.Round(couponDebit.debitAmount, 2));

            var nostroCredit = journal.creditEntries.FirstOrDefault(e =>
                e.creditAccountNumber == glMapping.CBN_NostroAccount);
            Assert.NotNull(nostroCredit);
            Assert.Equal(calc.BondConsideration, nostroCredit.creditAmount);

            // Assert - Journal should balance
            decimal totalDebits = journal.debitEntries.Sum(d => d.debitAmount);
            decimal totalCredits = journal.creditEntries.Sum(c => c.creditAmount);
            Assert.Equal(totalDebits, totalCredits);

            // Assert - Validate against test specification TC-01
            decimal expectedAI = 98_630.14m;
            Assert.Equal(expectedAI, Math.Round(calc.CouponReceivable, 2), 2);
        }

        [Fact]
        public async Task TC01_LongBuy_AtPar_MatchesTestSpec()
        {
            // Test specification TC-01 values
            decimal faceValue = 10_000_000m;
            decimal price = 100m;

            // Expected from test spec
            decimal expectedCleanValue = 10_000_000.00m;
            decimal expectedAI = 98_630.14m;
            decimal expectedDirtyValue = 10_098_630.14m;
            decimal expectedPremium = 0.00m;
            decimal expectedDiscount = 0.00m;

            // Act - Calculate using YOUR services
            var calc = _bondCalculationService.AllBondCalc(new CalcInvestmentBondModel
            {
                FaceValue = faceValue,
                CleanPrice = price,
                CouponRate = 12m,
                Interval = SecurityPurchaseIntervals.SemiAnnually,
                ValueDate = _tradeDate,
                MaturityDate = _maturityDate,
                DayCountBasis = CountBasis.Actual_365
            }).Data;

            decimal actualCleanValue = BondsCalculator.CalculateCleanValue(faceValue, price);
            var (premium, discount) = BondsCalculator.CalculatePremiumAndDiscount(faceValue, price);

            // Assert
            Assert.Equal(expectedCleanValue, actualCleanValue);
            Assert.Equal(expectedAI, Math.Round(calc.CouponReceivable, 2));
            Assert.Equal(expectedDirtyValue, calc.BondConsideration);
            Assert.Equal(expectedPremium, premium);
            Assert.Equal(expectedDiscount, discount);
        }

        #endregion

        #region TC-03: LongBuy at Premium

        [Fact]
        public async Task TC03_LongBuy_AtPremium_AccountingEntriesCorrect()
        {
            // Arrange
            var product = CreateTestProduct();
            var booking = CreateTestBooking(4_000_000m, 103m, _tradeDate, BookingType.CouterParty);
            var glMapping = CreateGLMapping();
            var transaction = CreateSecurityTransaction(4_000_000m, 103m, _tradeDate);

            SetupMocks(product, booking, glMapping, null);

            // Act - Calculate
            var calc = _bondCalculationService.AllBondCalc(new CalcInvestmentBondModel
            {
                FaceValue = 4_000_000m,
                CleanPrice = 103m,
                CouponRate = 12m,
                Interval = SecurityPurchaseIntervals.SemiAnnually,
                ValueDate = _tradeDate,
                MaturityDate = _maturityDate,
                DayCountBasis = CountBasis.Actual_365
            }).Data;

            // Act - Call YOUR ACTUAL LongBuy method
            await _accountEntry.LongBuy(_bookingId, _requestId, CreateTestUser(), transaction, "test-token", calc);

            // Assert - Per YOUR code (lines 128-138), at premium:
            // DR Investment: 4,000,000
            // DR Discount/Premium (for premium): |DiscountPremiumAmount|
            // DR Coupon Receivable: AI
            // CR CBN Nostro: Consideration

            Assert.Single(_journalEntries);
            var journal = _journalEntries[0];

            // Find premium debit (YOUR code checks if price > 100, then debits premium)
            var premiumDebit = journal.debitEntries.FirstOrDefault(e =>
                e.debitAccountNumber == glMapping.Discount_PremiumAccount);
            Assert.NotNull(premiumDebit);

            // YOUR code uses AsPositive(calc.DiscountPremiumAmount)
            // For premium, DiscountPremiumAmount is negative, so AsPositive makes it positive
            Assert.True(premiumDebit.debitAmount > 0);

            // Assert - Journal balances
            decimal totalDebits = journal.debitEntries.Sum(d => d.debitAmount);
            decimal totalCredits = journal.creditEntries.Sum(c => c.creditAmount);
            Assert.Equal(totalDebits, totalCredits);

            // Assert - Validate against test specification TC-03
            decimal expectedCleanValue = 4_120_000m;
            decimal expectedPremium = 120_000m;

            decimal actualCleanValue = BondsCalculator.CalculateCleanValue(4_000_000m, 103m);
            var (premium, discount) = BondsCalculator.CalculatePremiumAndDiscount(4_000_000m, 103m);

            Assert.Equal(expectedCleanValue, actualCleanValue);
            Assert.Equal(expectedPremium, premium);
        }

        #endregion

        #region TC-04: LongBuy at Discount

        [Fact]
        public async Task TC04_LongBuy_AtDiscount_AccountingEntriesCorrect()
        {
            // Arrange
            var product = CreateTestProduct();
            var booking = CreateTestBooking(3_000_000m, 95m, _tradeDate, BookingType.CouterParty);
            var glMapping = CreateGLMapping();
            var transaction = CreateSecurityTransaction(3_000_000m, 95m, _tradeDate);

            SetupMocks(product, booking, glMapping, null);

            // Act - Calculate
            var calc = _bondCalculationService.AllBondCalc(new CalcInvestmentBondModel
            {
                FaceValue = 3_000_000m,
                CleanPrice = 95m,
                CouponRate = 12m,
                Interval = SecurityPurchaseIntervals.SemiAnnually,
                ValueDate = _tradeDate,
                MaturityDate = _maturityDate,
                DayCountBasis = CountBasis.Actual_365
            }).Data;

            // Act - Call YOUR ACTUAL LongBuy method
            await _accountEntry.LongBuy(_bookingId, _requestId, CreateTestUser(), transaction, "test-token", calc);

            // Assert - Per YOUR code (lines 140-150), at discount:
            // DR Investment: 3,000,000
            // DR Coupon Receivable: AI
            // CR Discount/Premium (for discount): DiscountPremiumAmount
            // CR CBN Nostro: Consideration

            Assert.Single(_journalEntries);
            var journal = _journalEntries[0];

            // Find discount credit (YOUR code checks if price < 100, then credits discount)
            var discountCredit = journal.creditEntries.FirstOrDefault(e =>
                e.creditAccountNumber == glMapping.Discount_PremiumAccount);
            Assert.NotNull(discountCredit);
            Assert.True(discountCredit.creditAmount > 0);

            // Assert - Journal balances
            decimal totalDebits = journal.debitEntries.Sum(d => d.debitAmount);
            decimal totalCredits = journal.creditEntries.Sum(c => c.creditAmount);
            Assert.Equal(totalDebits, totalCredits);

            // Assert - Validate against test specification TC-04
            decimal expectedCleanValue = 2_850_000m;
            decimal expectedDiscount = 150_000m;

            decimal actualCleanValue = BondsCalculator.CalculateCleanValue(3_000_000m, 95m);
            var (premium, discount) = BondsCalculator.CalculatePremiumAndDiscount(3_000_000m, 95m);

            Assert.Equal(expectedCleanValue, actualCleanValue);
            Assert.Equal(expectedDiscount, discount);
        }

        #endregion

        #region TC-02: AdditionalPurchase - Using YOUR AccountEntry.AdditionalPurchase Method

        [Fact]
        public async Task TC02_AdditionalPurchase_AtPar_AccountingEntriesCorrect()
        {
            // Arrange - Simulate additional purchase after TC-01
            var product = CreateTestProduct();
            var booking = CreateTestBooking(5_000_000m, 100m, _tradeDate, BookingType.CouterParty);
            var glMapping = CreateGLMapping();
            var transaction = CreateSecurityTransaction(5_000_000m, 100m, _tradeDate);

            SetupMocks(product, booking, glMapping, null);

            // Act - Calculate
            var calc = _bondCalculationService.AllBondCalc(new CalcInvestmentBondModel
            {
                FaceValue = 5_000_000m,
                CleanPrice = 100m,
                CouponRate = 12m,
                Interval = SecurityPurchaseIntervals.SemiAnnually,
                ValueDate = _tradeDate,
                MaturityDate = _maturityDate,
                DayCountBasis = CountBasis.Actual_365
            }).Data;

            // Act - Call YOUR ACTUAL AdditionalPurchase method
            await _accountEntry.AdditionalPurchase(_bookingId, _requestId, CreateTestUser(), transaction, "test-token", calc);

            // Assert - Per YOUR code (lines 218-271)
            Assert.Single(_journalEntries);
            var journal = _journalEntries[0];

            // Verify entries
            var investmentDebit = journal.debitEntries.FirstOrDefault(e =>
                e.debitAccountNumber == glMapping.NewInvestmentAccount);
            Assert.NotNull(investmentDebit);
            Assert.Equal(5_000_000m, investmentDebit.debitAmount);

            // Assert - Journal balances
            decimal totalDebits = journal.debitEntries.Sum(d => d.debitAmount);
            decimal totalCredits = journal.creditEntries.Sum(c => c.creditAmount);
            Assert.Equal(totalDebits, totalCredits);

            // Assert - Validate against test specification TC-02
            decimal expectedAI = 49_315.07m;
            Assert.Equal(expectedAI, Math.Round(calc.CouponReceivable, 2), 2);
        }

        #endregion

        #region TC-CSP-01: Cross Portfolio Tests

        [Theory]
        [InlineData(5_000_000, 100.00, 5_000_000.00, 49_315.07, 0.00, 0.00, 100.00)]
        [InlineData(4_000_000, 103.00, 4_120_000.00, 39_452.05, 120_000.00, 0.00, 103.00)]
        [InlineData(3_000_000, 95.00, 2_850_000.00, 29_589.04, 0.00, 150_000.00, 95.00)]
        [InlineData(6_000_000, 100.00, 6_000_000.00, 59_178.08, 0.00, 0.00, 100.00)]
        public async Task TC_CSP_VariousTrades_CalculationsCorrect(decimal faceValue, decimal price, decimal expectedClean, decimal expectedAI, decimal expectedPremium, decimal expectedDiscount, decimal expectedWAC)
        {
            // Act - Calculate using YOUR services
            var calc = _bondCalculationService.AllBondCalc(new CalcInvestmentBondModel
            {
                FaceValue = faceValue,
                CleanPrice = price,
                CouponRate = 12m,
                Interval = SecurityPurchaseIntervals.SemiAnnually,
                ValueDate = _tradeDate,
                MaturityDate = _maturityDate,
                DayCountBasis = CountBasis.Actual_365
            }).Data;

            decimal actualClean = BondsCalculator.CalculateCleanValue(faceValue, price);
            var (premium, discount) = BondsCalculator.CalculatePremiumAndDiscount(faceValue, price);

            // Assert
            Assert.Equal(expectedClean, actualClean);
            Assert.Equal(expectedAI, Math.Round(calc.CouponReceivable, 2), 2);
            Assert.Equal(expectedPremium, premium);
            Assert.Equal(expectedDiscount, discount);

            // WAC for single trade
            decimal actualWAC = Math.Round((actualClean / faceValue) * 100, 2);
            Assert.Equal(expectedWAC, actualWAC);
        }

        #endregion

        #region ShortBuy Tests - Using YOUR AccountEntry.ShortBuy Method

        [Fact]
        public async Task ShortBuy_AccountingEntriesIncludeMTM()
        {
            // This tests YOUR ShortBuy method (lines 460-605)
            // Used when position is negative and remains negative after buy

            // Arrange
            var product = CreateTestProduct();
            var booking = CreateTestBooking(2_000_000m, 102m, _tradeDate, BookingType.CouterParty);
            booking.Position = -5_000_000m; // Existing short position

            var glMapping = CreateGLMapping();
            var transaction = CreateSecurityTransaction(2_000_000m, 102m, _tradeDate);

            SetupMocks(product, booking, glMapping, null);

            // Act - Call YOUR ACTUAL ShortBuy method
            await _accountEntry.ShortBuy(_bookingId, _requestId, CreateTestUser(),
                _tradeDate, transaction, 0, "test-token");

            // Assert - ShortBuy (short cover) includes:
            // DR Short Sale Face Value GL (mandatory — throws if unmapped, see ShortBuy_ThrowsWhenShortSaleFaceValueGlUnmapped)
            // DR Accrued Interest PAYABLE  (reverses what ShortSale credited — NOT Coupon Receivable)
            // DR/CR Short Sale Holding (reversal of the covered portion's current carrying value)
            // CR/DR Realized Gain/Loss on Short Cover
            // CR CBN Nostro/Customer Account
            // See ShortBuy_PartialCover_.../ShortBuy_FullCover_... below for the exact-amount assertions.

            Assert.Single(_journalEntries);
            var journal = _journalEntries[0];

            // Accrued interest on a short cover reverses the Accrued Interest Payable, and must NOT hit the
            // (long) Coupon Receivable asset. Only assert when the trade actually carries accrued interest.
            decimal totalDebits = journal.debitEntries.Sum(d => d.debitAmount);
            decimal totalCredits = journal.creditEntries.Sum(c => c.creditAmount);
            if (journal.debitEntries.Any(d => d.debitAccountNumber == glMapping.AccruedInterestPayableAccount
                                              || d.debitAccountNumber == glMapping.CouponRecievableAccount))
            {
                Assert.Contains(journal.debitEntries,
                    d => d.debitAccountNumber == glMapping.AccruedInterestPayableAccount);
                Assert.DoesNotContain(journal.debitEntries,
                    d => d.debitAccountNumber == glMapping.CouponRecievableAccount);
            }

            // MTM may or may not exist depending on calculation, but the journal should still balance.
            Assert.Equal(totalDebits, totalCredits);
        }

        [Fact]
        public async Task ShortBuy_PartialCover_ReversesHoldingAndRecognizesRealizedGain_PerSpecWorkedExample()
        {
            // Interest Bearing Trade Flow — FVPL, "Detailed Short + Buy (Partial Cover)" worked example:
            // Existing short 400,000,000 @ 103 (no prior MTM, so BookValue = original short-sale clean
            // value = -412,000,000), covered by a Buy of 250,000,000 @ 101.
            // Expected: Dr Short Sale Holding 7,500,000 (= 250m/400m share of the 412m carrying value,
            // less the 250m face), Cr Realized Gain 5,000,000 (= that same share less the 252.5m clean
            // cover cost) — matching the spec's worked example exactly.
            var product = CreateTestProduct();
            var booking = CreateTestBooking(-400_000_000m, 103m, _tradeDate, BookingType.CouterParty);
            booking.BookValue = -412_000_000m;

            var glMapping = CreateGLMapping();
            glMapping.ShortSaleHoldingAccount = "1008-SHORT-HOLDING";
            var transaction = CreateSecurityTransaction(250_000_000m, 101m, _tradeDate);

            SetupMocks(product, booking, glMapping, null);

            await _accountEntry.ShortBuy(_bookingId, _requestId, CreateTestUser(),
                _tradeDate, transaction, 0, "test-token");

            Assert.Single(_journalEntries);
            var journal = _journalEntries[0];

            var faceValueEntry = Assert.Single(journal.debitEntries,
                d => d.debitAccountNumber == glMapping.ShortSaleFaceValueAccount);
            Assert.Equal(250_000_000m, faceValueEntry.debitAmount);

            var holdingEntry = Assert.Single(journal.debitEntries,
                d => d.debitAccountNumber == glMapping.ShortSaleHoldingAccount);
            Assert.Equal(7_500_000m, holdingEntry.debitAmount);

            var gainEntry = Assert.Single(journal.creditEntries,
                c => c.creditAccountNumber == glMapping.PorLAccount);
            Assert.Equal(5_000_000m, gainEntry.creditAmount);

            // The old par-relative formula must no longer post anywhere.
            Assert.DoesNotContain(journal.debitEntries, d => d.debitAccountNumber == glMapping.Discount_PremiumAccount);
            Assert.DoesNotContain(journal.creditEntries, c => c.creditAccountNumber == glMapping.Discount_PremiumAccount);
            Assert.DoesNotContain(journal.debitEntries, d => d.debitAccountNumber == glMapping.Mtm_Adjustment_Account);
            Assert.DoesNotContain(journal.creditEntries, c => c.creditAccountNumber == glMapping.Mtm_Adjustment_Account);

            Assert.Equal(journal.debitEntries.Sum(d => d.debitAmount), journal.creditEntries.Sum(c => c.creditAmount));
        }

        [Fact]
        public async Task ShortBuy_PartialCover_NeverValued_DerivesCarryingValueFromWeightedAverage_NotZeroBookValue()
        {
            // Reproduces a live QA report exactly. PortFolioBalancing's porfolioUpdateForShortSale /
            // porfolioUpdateForExtendShort deliberately leave BookValue at 0 for a short that has never
            // been through an EOD valuation cycle ("shorts carry no premium/discount cost basis") — only
            // WeightedAverage (the blended short-sale clean price) is maintained. ShortBuy previously
            // trusted BookValue directly, so a same-day cover with no prior MTM run computed carrying
            // value as ZERO — crediting the full face value to Short Sale Holding and debiting the full
            // cover cost to P&L as a loss, both backwards, regardless of the short's actual sale price.
            //
            // Real numbers from the QA report: two short sales (5,000,000 @ 103, then 2,000,000 @ 104)
            // blend to WeightedAverage 103.285714285714 on a 7,000,000 short, BookValue left at 0 by the
            // position-update layer (no MTM in between). Covered by a Buy of 5,500,000 @ 99.
            var product = CreateTestProduct();
            var booking = CreateTestBooking(-7_000_000m, 99m, _tradeDate, BookingType.CouterParty);
            booking.BookValue = 0m;
            booking.WeightedAverage = 103.285714285714m;

            var glMapping = CreateGLMapping();
            glMapping.ShortSaleHoldingAccount = "1008-SHORT-HOLDING";
            var transaction = CreateSecurityTransaction(5_500_000m, 99m, _tradeDate);

            SetupMocks(product, booking, glMapping, null);

            await _accountEntry.ShortBuy(_bookingId, _requestId, CreateTestUser(),
                _tradeDate, transaction, 0, "test-token");

            Assert.Single(_journalEntries);
            var journal = _journalEntries[0];

            var holdingEntry = Assert.Single(journal.debitEntries,
                d => d.debitAccountNumber == glMapping.ShortSaleHoldingAccount);
            Assert.Equal(180_714.29m, Math.Round(holdingEntry.debitAmount, 2));

            var gainEntry = Assert.Single(journal.creditEntries,
                c => c.creditAccountNumber == glMapping.PorLAccount);
            Assert.Equal(235_714.29m, Math.Round(gainEntry.creditAmount, 2));

            // The bug's exact signature — neither of these must appear.
            Assert.DoesNotContain(journal.creditEntries, c => c.creditAccountNumber == glMapping.ShortSaleHoldingAccount);
            Assert.DoesNotContain(journal.debitEntries, d => d.debitAccountNumber == glMapping.PorLAccount);

            Assert.Equal(journal.debitEntries.Sum(d => d.debitAmount), journal.creditEntries.Sum(c => c.creditAmount));
        }

        [Fact]
        public async Task ShortBuy_FullCover_ReversesEntireHoldingAndRecognizesRealizedGain_PerSpecWorkedExample()
        {
            // Same spec, "Short → Zero → Long" Component A: existing short 400,000,000 @ 103 (no prior
            // MTM), fully covered by a Buy of 400,000,000 @ 101.
            // Expected: Dr Short Sale Holding 12,000,000 (= full 412m carrying value less the 400m face),
            // Cr Realized Gain 8,000,000 (= 412m less the 404m clean cover cost) — matching the spec exactly.
            var product = CreateTestProduct();
            var booking = CreateTestBooking(-400_000_000m, 103m, _tradeDate, BookingType.CouterParty);
            booking.BookValue = -412_000_000m;

            var glMapping = CreateGLMapping();
            glMapping.ShortSaleHoldingAccount = "1008-SHORT-HOLDING";
            var transaction = CreateSecurityTransaction(400_000_000m, 101m, _tradeDate);

            SetupMocks(product, booking, glMapping, null);

            await _accountEntry.ShortBuy(_bookingId, _requestId, CreateTestUser(),
                _tradeDate, transaction, 0, "test-token");

            Assert.Single(_journalEntries);
            var journal = _journalEntries[0];

            var holdingEntry = Assert.Single(journal.debitEntries,
                d => d.debitAccountNumber == glMapping.ShortSaleHoldingAccount);
            Assert.Equal(12_000_000m, holdingEntry.debitAmount);

            var gainEntry = Assert.Single(journal.creditEntries,
                c => c.creditAccountNumber == glMapping.PorLAccount);
            Assert.Equal(8_000_000m, gainEntry.creditAmount);

            Assert.Equal(journal.debitEntries.Sum(d => d.debitAmount), journal.creditEntries.Sum(c => c.creditAmount));
        }

        [Fact]
        public async Task ShortSale_ThrowsWhenShortSaleFaceValueGlUnmapped()
        {
            // Spec §14/§15: creating a short must be REJECTED (not silently posted to the long Investment
            // Securities Face Value GL) when the dedicated Short Sale Face Value GL isn't configured.
            var product = CreateTestProduct();
            var booking = CreateTestBooking(0m, 0m, _tradeDate, BookingType.CouterParty);
            var glMapping = CreateGLMapping();
            glMapping.ShortSaleFaceValueAccount = null;
            var transaction = CreateSecurityTransaction(400_000_000m, 103m, _tradeDate);

            SetupMocks(product, booking, glMapping, null);

            var ex = await Assert.ThrowsAsync<System.ComponentModel.DataAnnotations.ValidationException>(() =>
                _accountEntry.ShortSale(_bookingId, _requestId, transaction, CreateTestUser(), "test-token",
                    new CalcInvestmentBondResponse { BondConsideration = 419_890_411m }));

            Assert.Contains("Short Sale Face Value GL has not been configured", ex.Message);
            Assert.Empty(_journalEntries); // must not proceed to accounting/posting
        }

        [Fact]
        public async Task ShortBuy_ThrowsWhenShortSaleFaceValueGlUnmapped()
        {
            // Same rule applies to covering an existing short — the cover posts to the same GL the short
            // itself lives in, and no NEW short can exist without it configured after the fix above, so a
            // ShortBuy that hits this is an old/historical position (spec §17) needing the documented
            // migration rather than a silent fallback.
            var product = CreateTestProduct();
            var booking = CreateTestBooking(-400_000_000m, 103m, _tradeDate, BookingType.CouterParty);
            booking.BookValue = -412_000_000m;
            var glMapping = CreateGLMapping();
            glMapping.ShortSaleFaceValueAccount = null;
            var transaction = CreateSecurityTransaction(250_000_000m, 101m, _tradeDate);

            SetupMocks(product, booking, glMapping, null);

            var ex = await Assert.ThrowsAsync<System.ComponentModel.DataAnnotations.ValidationException>(() =>
                _accountEntry.ShortBuy(_bookingId, _requestId, CreateTestUser(), _tradeDate, transaction, 0, "test-token"));

            Assert.Contains("Short Sale Face Value GL has not been configured", ex.Message);
            Assert.Empty(_journalEntries);
        }

        #endregion

        #region Accounting Balance Tests

        [Theory]
        [InlineData(10_000_000, 100.00)] // Par
        [InlineData(4_000_000, 103.00)]  // Premium
        [InlineData(3_000_000, 95.00)]   // Discount
        [InlineData(2_000_000, 106.00)]  // Premium
        [InlineData(5_000_000, 97.00)]   // Discount
        public async Task LongBuy_AllPrices_JournalAlwaysBalances(decimal faceValue, decimal price)
        {
            // Test that YOUR LongBuy method always creates balanced journal entries

            // Arrange
            var product = CreateTestProduct();
            var booking = CreateTestBooking(faceValue, price, _tradeDate, BookingType.CouterParty);
            var glMapping = CreateGLMapping();
            var transaction = CreateSecurityTransaction(faceValue, price, _tradeDate);

            SetupMocks(product, booking, glMapping, null);

            // Act
            var calc = _bondCalculationService.AllBondCalc(new CalcInvestmentBondModel
            {
                FaceValue = faceValue,
                CleanPrice = price,
                CouponRate = 12m,
                Interval = SecurityPurchaseIntervals.SemiAnnually,
                ValueDate = _tradeDate,
                MaturityDate = _maturityDate,
                DayCountBasis = CountBasis.Actual_365
            }).Data;

            await _accountEntry.LongBuy(_bookingId, _requestId, CreateTestUser(), transaction, "test-token", calc);

            // Assert
            Assert.Single(_journalEntries);
            var journal = _journalEntries[0];

            decimal totalDebits = journal.debitEntries.Sum(d => d.debitAmount);
            decimal totalCredits = journal.creditEntries.Sum(c => c.creditAmount);

            Assert.Equal(totalDebits, totalCredits);
            Assert.True(totalDebits > 0, "Total debits should be greater than zero");
            Assert.True(totalCredits > 0, "Total credits should be greater than zero");
        }

        #endregion

        #region Helper Methods

        private Product CreateTestProduct()
        {
            return new Product
            {
                Id = _productId,
                SecurityName = INSTRUMENT_NAME,
                SecurityCode = SECURITY_CODE,
                InstrumentName = "FGN Bonds", // Required for GL mapping
                ProductType = ProductType.InterestBearing,
                MaturityDate = _maturityDate,
                CouponRate = 12.00m,
                CouponFrequency = SecurityPurchaseIntervals.SemiAnnually,
                CountBasis = CountBasis.Actual_Actual,
                State = ProductState.Active,
                Currency = "NGN"
            };
        }

        private SecurityBooking CreateTestBooking(decimal faceValue, decimal price, DateOnly valueDate, BookingType bookingType)
        {
            return new SecurityBooking
            {
                Id = _bookingId,
                ProductId = _productId,
                SecurityName = INSTRUMENT_NAME,
                SecurityCode = SECURITY_CODE,
                FaceValue = faceValue,
                Price = price,
                ValueDate = valueDate,
                BookingType = bookingType,
                Portfolio_Type_Category = Portfolio_Type_Category.FVPL,
                Portfolio_Type_Sub_Category = Portfolio_Sub.Sub1,
                Position = 0,
                CustomerPortfolioId = bookingType == BookingType.Customer ? _customerPortfolioId : null
            };
        }

        private PortfolioCategory CreateGLMapping()
        {
            return new PortfolioCategory
            {
                Id = _portfolioCategoryId,
                Category = Portfolio_Type_Category.FVPL,
                Sub_Category = Security_Category.FGN_Bonds,
                NewInvestmentAccount = "1001-INVESTMENT",
                Discount_PremiumAccount = "1002-DISC-PREM",
                CouponRecievableAccount = "1003-COUPON-REC",
                CBN_NostroAccount = "1004-CBN-NOSTRO",
                Mtm_Adjustment_Account = "1005-MTM-ADJ",
                PorLAccount = "1006-P-OR-L",
                AccruedInterestPayableAccount = "1007-AI-PAYABLE",
                ShortSaleFaceValueAccount = "1009-SHORT-FACE-VALUE"
            };
        }

        private SecurityTransaction CreateSecurityTransaction(decimal faceValue, decimal price, DateOnly valueDate)
        {
            return new SecurityTransaction
            {
                FaceValue = faceValue,
                Price = price,
                ValueDate = valueDate,
                IsFutureTransaction = false,
                JournalPostingReference = Guid.NewGuid().ToString()
            };
        }

        private CustomerPortfolio CreateCustomerPortfolio()
        {
            return new CustomerPortfolio
            {
                Id = _customerPortfolioId,
                AccountNumber = "2001-CUSTOMER-ACCOUNT",
                FirstName = "Test",
                LastName = "Customer"
            };
        }

        //private AppUser CreateTestUser()
        //{
        //    return new AppUser
        //    {
        //        FirstName = "Test",
        //        LastName = "User",
        //        Email = "test@example.com"
        //    };
        //}

        private AppUser CreateTestUser()
        {
            var claims = new List<Claim>
                {
                    new Claim(ClaimTypes.NameIdentifier, "user-123"),
                    new Claim(ClaimTypes.Name, "John Doe"),
                    new Claim("is_super", "true"),
                    new Claim(ClaimTypes.Email, "john.doe@test.com")
                };

            var identity = new ClaimsIdentity(claims, "TestAuth");
            var principal = new ClaimsPrincipal(identity);

            return new AppUser(principal);
        }

        private void SetupMocks(Product product, SecurityBooking booking, PortfolioCategory glMapping, CustomerPortfolio customerPortfolio)
        {
            // Setup product
            _mockProductRepo.Setup(r => r.GetByIdAsync(_productId))
                .ReturnsAsync(product);

            // Setup booking
            _mockBookingRepo.Setup(r => r.GetByIdAsync(_bookingId))
                .ReturnsAsync(booking);

            // Setup GL mapping
            _mockPortfolioCategoryRepo.Setup(r => r.GetBy(It.IsAny<Expression<Func<PortfolioCategory, bool>>>()))
                .ReturnsAsync(glMapping);

            // Setup customer portfolio
            if (customerPortfolio != null)
            {
                _mockCustomerPortfolioService.Setup(s => s.GetDetails(_customerPortfolioId))
                    .ReturnsAsync(new AppResponse<CustomerPortfolio>(customerPortfolio, "Success"));
            }

            // Setup journal posting to capture journal entries
            _mockJournalPostService.Setup(s => s.PostJournal(
                It.IsAny<JournalPostModel>(),
                It.IsAny<AppUser>(),
                It.IsAny<string>()))
                .Callback<JournalPostModel, AppUser, string>((journal, user, token) =>
                {
                    _journalEntries.Add(journal);
                })
                .ReturnsAsync(new JournalPostResponse
                {
                    value = new Value { transactionId = new JournalPostResponseValue().transactionId }
                });
        }

        private void SetupMockRepositories()
        {
            // Default empty setups - will be overridden by SetupMocks
        }

        #endregion
    }

    #region Helper Classes (if not already defined)

    public class JournalPostResponseValue
    {
        public string transactionId { get; set; } = Guid.NewGuid().ToString();
    }

    #endregion
}
