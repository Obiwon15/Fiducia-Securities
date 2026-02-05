using InterestBearingTrades.Tests.Models;
using InterestBearingTrades.Tests.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace InterestBearingTrades.Tests.Tests
{
    /// <summary>
    /// Unit tests for Interest Bearing Trades (TC-01 through TC-08)
    /// Instrument: FGN 12.00% 2028 (TEST)
    /// Day Count: Actual / 365
    /// Trade Date / Value Date: 2026-01-31 (T+0)
    /// Accrued Interest Factor: 0.0098630137
    /// </summary>
    public class InterestBearingTradeTests : IDisposable
    {
        private const string INSTRUMENT_NAME = "FGN 12.00% 2028 (TEST)";
        private const decimal AI_FACTOR = 0.0098630137m;
        private readonly InterestBearingTradeCalculator _calculator;
        private readonly PortfolioService _portfolioService;
        private readonly DateTime _tradeDate = new DateTime(2026, 1, 31);

        public InterestBearingTradeTests()
        {
            _calculator = new InterestBearingTradeCalculator(AI_FACTOR, 2);
            _portfolioService = new PortfolioService();
        }

        public void Dispose()
        {
            _portfolioService.Clear();
        }

        #region TC-01: Purchase at Par into Sub-Portfolio A

        [Fact]
        public void TC01_PurchaseAtPar_ComputesCorrectValues()
        {
            // Arrange
            var trade = new Trade
            {
                InstrumentName = INSTRUMENT_NAME,
                SubPortfolio = "A",
                Type = TradeType.Buy,
                FaceValue = 10_000_000.00m,
                Price = 100.00m,
                TradeDate = _tradeDate,
                ValueDate = _tradeDate
            };

            // Act
            _calculator.CalculateTrade(trade);

            // Assert - Computation
            Assert.Equal(10_000_000.00m, trade.CleanValue);
            Assert.Equal(98_630.14m, trade.AccruedInterest);
            Assert.Equal(10_098_630.14m, trade.DirtyValue);
            Assert.Equal(0.00m, trade.Premium);
            Assert.Equal(0.00m, trade.Discount);
        }

        [Fact]
        public void TC01_PurchaseAtPar_GeneratesCorrectAccountingEntries()
        {
            // Arrange
            var trade = CreateAndCalculateTrade("A", 10_000_000.00m, 100.00m);

            // Act
            var entries = _calculator.GenerateAccountingEntries(trade);

            // Assert
            Assert.True(entries.IsBalanced());
            Assert.Equal(3, entries.Entries.Count);

            var investmentDebit = entries.Entries.Single(e =>
                e.LedgerAccount == LedgerAccounts.InvestmentSecurities && e.Type == EntryType.Debit);
            Assert.Equal(10_000_000.00m, investmentDebit.Amount);

            var accruedInterestDebit = entries.Entries.Single(e =>
                e.LedgerAccount == LedgerAccounts.AccruedInterestReceivable && e.Type == EntryType.Debit);
            Assert.Equal(98_630.14m, accruedInterestDebit.Amount);

            var nostroCredit = entries.Entries.Single(e =>
                e.LedgerAccount == LedgerAccounts.CBNNostro && e.Type == EntryType.Credit);
            Assert.Equal(10_098_630.14m, nostroCredit.Amount);
        }

        [Fact]
        public void TC01_PurchaseAtPar_UpdatesPortfolioCorrectly()
        {
            // Arrange
            var trade = CreateAndCalculateTrade("A", 10_000_000.00m, 100.00m);

            // Act
            _portfolioService.UpdatePortfolio(trade.SubPortfolio, trade.InstrumentName, trade);
            var portfolio = _portfolioService.GetPortfolio("A", INSTRUMENT_NAME);

            // Assert - Portfolio Update
            Assert.Equal(10_000_000.00m, portfolio.FaceValue);
            Assert.Equal(10_000_000.00m, portfolio.BookValue);
            Assert.Equal(0.00m, portfolio.PremiumRemaining);
            Assert.Equal(0.00m, portfolio.DiscountRemaining);
            Assert.Equal(100.00m, portfolio.WAC);
        }

        [Fact]
        public void TC01_PurchaseAtPar_DoesNotAffectOtherPortfolios()
        {
            // Arrange
            var trade = CreateAndCalculateTrade("A", 10_000_000.00m, 100.00m);

            // Act
            _portfolioService.UpdatePortfolio(trade.SubPortfolio, trade.InstrumentName, trade);

            // Assert - Other portfolios remain empty
            var portfolioB = _portfolioService.GetPortfolio("B", INSTRUMENT_NAME);
            Assert.Equal(0.00m, portfolioB.FaceValue);

            var portfolioC = _portfolioService.GetPortfolio("C", INSTRUMENT_NAME);
            Assert.Equal(0.00m, portfolioC.FaceValue);

            var portfolioD = _portfolioService.GetPortfolio("D", INSTRUMENT_NAME);
            Assert.Equal(0.00m, portfolioD.FaceValue);
        }

        #endregion

        #region TC-02: Additional Purchase at Par into Same Sub-Portfolio

        [Fact]
        public void TC02_AdditionalPurchaseAtPar_AggregatesCorrectly()
        {
            // Arrange - Execute TC-01 first
            var trade1 = CreateAndCalculateTrade("A", 10_000_000.00m, 100.00m);
            _portfolioService.UpdatePortfolio(trade1.SubPortfolio, trade1.InstrumentName, trade1);

            // Act - Execute TC-02
            var trade2 = CreateAndCalculateTrade("A", 5_000_000.00m, 100.00m);
            _portfolioService.UpdatePortfolio(trade2.SubPortfolio, trade2.InstrumentName, trade2);

            // Assert - Computation for trade2
            Assert.Equal(5_000_000.00m, trade2.CleanValue);
            Assert.Equal(49_315.07m, trade2.AccruedInterest);
            Assert.Equal(5_049_315.07m, trade2.DirtyValue);

            // Assert - Portfolio aggregation
            var portfolio = _portfolioService.GetPortfolio("A", INSTRUMENT_NAME);
            Assert.Equal(15_000_000.00m, portfolio.FaceValue);
            Assert.Equal(15_000_000.00m, portfolio.BookValue);
            Assert.Equal(0.00m, portfolio.PremiumRemaining);
            Assert.Equal(0.00m, portfolio.DiscountRemaining);
            Assert.Equal(100.00m, portfolio.WAC);
        }

        #endregion

        #region TC-03: Purchase at Premium into Sub-Portfolio A

        [Fact]
        public void TC03_PurchaseAtPremium_ComputesCorrectValues()
        {
            // Arrange
            var trade = new Trade
            {
                InstrumentName = INSTRUMENT_NAME,
                SubPortfolio = "A",
                Type = TradeType.Buy,
                FaceValue = 4_000_000.00m,
                Price = 103.00m,
                TradeDate = _tradeDate,
                ValueDate = _tradeDate
            };

            // Act
            _calculator.CalculateTrade(trade);

            // Assert
            Assert.Equal(4_120_000.00m, trade.CleanValue);
            Assert.Equal(120_000.00m, trade.Premium);
            Assert.Equal(0.00m, trade.Discount);
            Assert.Equal(39_452.05m, trade.AccruedInterest);
            Assert.Equal(4_159_452.05m, trade.DirtyValue);
        }

        [Fact]
        public void TC03_PurchaseAtPremium_GeneratesCorrectAccountingEntries()
        {
            // Arrange
            var trade = CreateAndCalculateTrade("A", 4_000_000.00m, 103.00m);

            // Act
            var entries = _calculator.GenerateAccountingEntries(trade);

            // Assert
            Assert.True(entries.IsBalanced());
            Assert.Equal(4, entries.Entries.Count);

            var investmentDebit = entries.Entries.Single(e =>
                e.LedgerAccount == LedgerAccounts.InvestmentSecurities && e.Type == EntryType.Debit);
            Assert.Equal(4_000_000.00m, investmentDebit.Amount);

            var premiumDebit = entries.Entries.Single(e =>
                e.LedgerAccount == LedgerAccounts.PremiumOnSecurities && e.Type == EntryType.Debit);
            Assert.Equal(120_000.00m, premiumDebit.Amount);

            var accruedInterestDebit = entries.Entries.Single(e =>
                e.LedgerAccount == LedgerAccounts.AccruedInterestReceivable && e.Type == EntryType.Debit);
            Assert.Equal(39_452.05m, accruedInterestDebit.Amount);

            var nostroCredit = entries.Entries.Single(e =>
                e.LedgerAccount == LedgerAccounts.CBNNostro && e.Type == EntryType.Credit);
            Assert.Equal(4_159_452.05m, nostroCredit.Amount);
        }

        [Fact]
        public void TC03_PurchaseAtPremium_UpdatesWACCorrectly()
        {
            // Arrange - Execute TC-02 first (Face: 15M, Book: 15M)
            ExecuteTC02();

            // Act - Execute TC-03
            var trade3 = CreateAndCalculateTrade("A", 4_000_000.00m, 103.00m);
            _portfolioService.UpdatePortfolio(trade3.SubPortfolio, trade3.InstrumentName, trade3);

            // Assert
            var portfolio = _portfolioService.GetPortfolio("A", INSTRUMENT_NAME);
            Assert.Equal(19_000_000.00m, portfolio.FaceValue);
            Assert.Equal(19_120_000.00m, portfolio.BookValue);
            Assert.Equal(120_000.00m, portfolio.PremiumRemaining);
            Assert.Equal(0.00m, portfolio.DiscountRemaining);
            Assert.Equal(100.63m, portfolio.WAC);
        }

        #endregion

        #region TC-04: Purchase at Discount into Sub-Portfolio A

        [Fact]
        public void TC04_PurchaseAtDiscount_ComputesCorrectValues()
        {
            // Arrange
            var trade = new Trade
            {
                InstrumentName = INSTRUMENT_NAME,
                SubPortfolio = "A",
                Type = TradeType.Buy,
                FaceValue = 3_000_000.00m,
                Price = 95.00m,
                TradeDate = _tradeDate,
                ValueDate = _tradeDate
            };

            // Act
            _calculator.CalculateTrade(trade);

            // Assert
            Assert.Equal(2_850_000.00m, trade.CleanValue);
            Assert.Equal(0.00m, trade.Premium);
            Assert.Equal(150_000.00m, trade.Discount);
            Assert.Equal(29_589.04m, trade.AccruedInterest);
            Assert.Equal(2_879_589.04m, trade.DirtyValue);
        }

        [Fact]
        public void TC04_PurchaseAtDiscount_GeneratesCorrectAccountingEntries()
        {
            // Arrange
            var trade = CreateAndCalculateTrade("A", 3_000_000.00m, 95.00m);

            // Act
            var entries = _calculator.GenerateAccountingEntries(trade);

            // Assert
            Assert.True(entries.IsBalanced());
            Assert.Equal(4, entries.Entries.Count);

            var investmentDebit = entries.Entries.Single(e =>
                e.LedgerAccount == LedgerAccounts.InvestmentSecurities && e.Type == EntryType.Debit);
            Assert.Equal(3_000_000.00m, investmentDebit.Amount);

            var accruedInterestDebit = entries.Entries.Single(e =>
                e.LedgerAccount == LedgerAccounts.AccruedInterestReceivable && e.Type == EntryType.Debit);
            Assert.Equal(29_589.04m, accruedInterestDebit.Amount);

            var discountCredit = entries.Entries.Single(e =>
                e.LedgerAccount == LedgerAccounts.DiscountOnSecurities && e.Type == EntryType.Credit);
            Assert.Equal(150_000.00m, discountCredit.Amount);

            var nostroCredit = entries.Entries.Single(e =>
                e.LedgerAccount == LedgerAccounts.CBNNostro && e.Type == EntryType.Credit);
            Assert.Equal(2_879_589.04m, nostroCredit.Amount);
        }

        [Fact]
        public void TC04_PurchaseAtDiscount_UpdatesWACCorrectly()
        {
            // Arrange - Execute TC-03 first (Face: 19M, Book: 19.12M)
            ExecuteTC03();

            // Act - Execute TC-04
            var trade4 = CreateAndCalculateTrade("A", 3_000_000.00m, 95.00m);
            _portfolioService.UpdatePortfolio(trade4.SubPortfolio, trade4.InstrumentName, trade4);

            // Assert
            var portfolio = _portfolioService.GetPortfolio("A", INSTRUMENT_NAME);
            Assert.Equal(22_000_000.00m, portfolio.FaceValue);
            Assert.Equal(21_970_000.00m, portfolio.BookValue);
            Assert.Equal(120_000.00m, portfolio.PremiumRemaining);
            Assert.Equal(150_000.00m, portfolio.DiscountRemaining);
            Assert.Equal(99.86m, portfolio.WAC);
        }

        #endregion

        #region TC-05: Premium Purchase After Discount Exists

        [Fact]
        public void TC05_PremiumAndDiscountCoexist_NotNetted()
        {
            // Arrange - Execute TC-04 first
            ExecuteTC04();

            // Act - Execute TC-05
            var trade5 = CreateAndCalculateTrade("A", 2_000_000.00m, 106.00m);
            _portfolioService.UpdatePortfolio(trade5.SubPortfolio, trade5.InstrumentName, trade5);

            // Assert - Computation
            Assert.Equal(2_120_000.00m, trade5.CleanValue);
            Assert.Equal(120_000.00m, trade5.Premium);
            Assert.Equal(19_726.03m, trade5.AccruedInterest);
            Assert.Equal(2_139_726.03m, trade5.DirtyValue);

            // Assert - Portfolio (Premium and Discount are NOT netted)
            var portfolio = _portfolioService.GetPortfolio("A", INSTRUMENT_NAME);
            Assert.Equal(24_000_000.00m, portfolio.FaceValue);
            Assert.Equal(24_090_000.00m, portfolio.BookValue);
            Assert.Equal(240_000.00m, portfolio.PremiumRemaining); // 120k + 120k
            Assert.Equal(150_000.00m, portfolio.DiscountRemaining); // Unchanged
            Assert.Equal(100.38m, portfolio.WAC);
        }

        #endregion

        #region TC-06: Cross Sub-Portfolio Buy (Par)

        [Fact]
        public void TC06_CrossPortfolioBuyAtPar_IsolatesPortfolios()
        {
            // Arrange - Execute TC-05 to populate portfolio A
            ExecuteTC05();
            var portfolioABefore = _portfolioService.GetPortfolioSnapshot("A", INSTRUMENT_NAME);

            // Act - Buy into Portfolio B
            var tradeB = CreateAndCalculateTrade("B", 5_000_000.00m, 100.00m);
            _portfolioService.UpdatePortfolio(tradeB.SubPortfolio, tradeB.InstrumentName, tradeB);

            // Assert - Portfolio B
            var portfolioB = _portfolioService.GetPortfolio("B", INSTRUMENT_NAME);
            Assert.Equal(5_000_000.00m, portfolioB.FaceValue);
            Assert.Equal(5_000_000.00m, portfolioB.BookValue);
            Assert.Equal(0.00m, portfolioB.PremiumRemaining);
            Assert.Equal(0.00m, portfolioB.DiscountRemaining);
            Assert.Equal(100.00m, portfolioB.WAC);

            // Assert - Portfolio A remains unchanged
            var portfolioA = _portfolioService.GetPortfolio("A", INSTRUMENT_NAME);
            Assert.Equal(portfolioABefore.FaceValue, portfolioA.FaceValue);
            Assert.Equal(portfolioABefore.BookValue, portfolioA.BookValue);
            Assert.Equal(portfolioABefore.PremiumRemaining, portfolioA.PremiumRemaining);
            Assert.Equal(portfolioABefore.DiscountRemaining, portfolioA.DiscountRemaining);
        }

        #endregion

        #region TC-07: Cross Sub-Portfolio Buy (Discount)

        [Fact]
        public void TC07_CrossPortfolioBuyAtDiscount_IndependentLogic()
        {
            // Arrange - Setup
            ExecuteTC06();

            // Act - Buy into Portfolio C at discount
            var tradeC = CreateAndCalculateTrade("C", 6_000_000.00m, 95.00m);
            _portfolioService.UpdatePortfolio(tradeC.SubPortfolio, tradeC.InstrumentName, tradeC);

            // Assert - Portfolio C
            var portfolioC = _portfolioService.GetPortfolio("C", INSTRUMENT_NAME);
            Assert.Equal(6_000_000.00m, portfolioC.FaceValue);
            Assert.Equal(5_700_000.00m, portfolioC.BookValue);
            Assert.Equal(0.00m, portfolioC.PremiumRemaining);
            Assert.Equal(300_000.00m, portfolioC.DiscountRemaining);
            Assert.Equal(95.00m, portfolioC.WAC);
        }

        #endregion

        #region TC-08: Cross Sub-Portfolio Buy (Premium)

        [Fact]
        public void TC08_CrossPortfolioBuyAtPremium_IndependentLogic()
        {
            // Arrange - Setup
            ExecuteTC07();

            // Act - Buy into Portfolio D at premium
            var tradeD = CreateAndCalculateTrade("D", 4_000_000.00m, 104.00m);
            _portfolioService.UpdatePortfolio(tradeD.SubPortfolio, tradeD.InstrumentName, tradeD);

            // Assert - Portfolio D
            var portfolioD = _portfolioService.GetPortfolio("D", INSTRUMENT_NAME);
            Assert.Equal(4_000_000.00m, portfolioD.FaceValue);
            Assert.Equal(4_160_000.00m, portfolioD.BookValue);
            Assert.Equal(160_000.00m, portfolioD.PremiumRemaining);
            Assert.Equal(0.00m, portfolioD.DiscountRemaining);
            Assert.Equal(104.00m, portfolioD.WAC);
        }

        #endregion

        #region Final Cross-Portfolio Integrity Tests

        [Fact]
        public void FinalAssertion_EachPortfolioShowsOnlyItsOwnTrades()
        {
            // Arrange - Execute all test cases
            ExecuteTC08();

            // Assert - Verify each portfolio independently
            var portfolioA = _portfolioService.GetPortfolio("A", INSTRUMENT_NAME);
            Assert.Equal(24_000_000.00m, portfolioA.FaceValue);

            var portfolioB = _portfolioService.GetPortfolio("B", INSTRUMENT_NAME);
            Assert.Equal(5_000_000.00m, portfolioB.FaceValue);

            var portfolioC = _portfolioService.GetPortfolio("C", INSTRUMENT_NAME);
            Assert.Equal(6_000_000.00m, portfolioC.FaceValue);

            var portfolioD = _portfolioService.GetPortfolio("D", INSTRUMENT_NAME);
            Assert.Equal(4_000_000.00m, portfolioD.FaceValue);
        }

        [Fact]
        public void FinalAssertion_WACDiffersCorrectlyAcrossPortfolios()
        {
            // Arrange - Execute all test cases
            ExecuteTC08();

            // Assert - WAC is different for each portfolio
            var portfolioA = _portfolioService.GetPortfolio("A", INSTRUMENT_NAME);
            Assert.Equal(100.38m, portfolioA.WAC);

            var portfolioB = _portfolioService.GetPortfolio("B", INSTRUMENT_NAME);
            Assert.Equal(100.00m, portfolioB.WAC);

            var portfolioC = _portfolioService.GetPortfolio("C", INSTRUMENT_NAME);
            Assert.Equal(95.00m, portfolioC.WAC);

            var portfolioD = _portfolioService.GetPortfolio("D", INSTRUMENT_NAME);
            Assert.Equal(104.00m, portfolioD.WAC);
        }

        [Fact]
        public void FinalAssertion_PremiumAndDiscountTrackedPerPortfolio()
        {
            // Arrange - Execute all test cases
            ExecuteTC08();

            // Assert
            var portfolioA = _portfolioService.GetPortfolio("A", INSTRUMENT_NAME);
            Assert.Equal(240_000.00m, portfolioA.PremiumRemaining);
            Assert.Equal(150_000.00m, portfolioA.DiscountRemaining);

            var portfolioB = _portfolioService.GetPortfolio("B", INSTRUMENT_NAME);
            Assert.Equal(0.00m, portfolioB.PremiumRemaining);
            Assert.Equal(0.00m, portfolioB.DiscountRemaining);

            var portfolioC = _portfolioService.GetPortfolio("C", INSTRUMENT_NAME);
            Assert.Equal(0.00m, portfolioC.PremiumRemaining);
            Assert.Equal(300_000.00m, portfolioC.DiscountRemaining);

            var portfolioD = _portfolioService.GetPortfolio("D", INSTRUMENT_NAME);
            Assert.Equal(160_000.00m, portfolioD.PremiumRemaining);
            Assert.Equal(0.00m, portfolioD.DiscountRemaining);
        }

        #endregion

        #region Helper Methods

        private Trade CreateAndCalculateTrade(string subPortfolio, decimal faceValue, decimal price)
        {
            var trade = new Trade
            {
                InstrumentName = INSTRUMENT_NAME,
                SubPortfolio = subPortfolio,
                Type = TradeType.Buy,
                FaceValue = faceValue,
                Price = price,
                TradeDate = _tradeDate,
                ValueDate = _tradeDate
            };

            return _calculator.CalculateTrade(trade);
        }

        private void ExecuteTC01()
        {
            var trade = CreateAndCalculateTrade("A", 10_000_000.00m, 100.00m);
            _portfolioService.UpdatePortfolio(trade.SubPortfolio, trade.InstrumentName, trade);
        }

        private void ExecuteTC02()
        {
            ExecuteTC01();
            var trade = CreateAndCalculateTrade("A", 5_000_000.00m, 100.00m);
            _portfolioService.UpdatePortfolio(trade.SubPortfolio, trade.InstrumentName, trade);
        }

        private void ExecuteTC03()
        {
            ExecuteTC02();
            var trade = CreateAndCalculateTrade("A", 4_000_000.00m, 103.00m);
            _portfolioService.UpdatePortfolio(trade.SubPortfolio, trade.InstrumentName, trade);
        }

        private void ExecuteTC04()
        {
            ExecuteTC03();
            var trade = CreateAndCalculateTrade("A", 3_000_000.00m, 95.00m);
            _portfolioService.UpdatePortfolio(trade.SubPortfolio, trade.InstrumentName, trade);
        }

        private void ExecuteTC05()
        {
            ExecuteTC04();
            var trade = CreateAndCalculateTrade("A", 2_000_000.00m, 106.00m);
            _portfolioService.UpdatePortfolio(trade.SubPortfolio, trade.InstrumentName, trade);
        }

        private void ExecuteTC06()
        {
            ExecuteTC05();
            var trade = CreateAndCalculateTrade("B", 5_000_000.00m, 100.00m);
            _portfolioService.UpdatePortfolio(trade.SubPortfolio, trade.InstrumentName, trade);
        }

        private void ExecuteTC07()
        {
            ExecuteTC06();
            var trade = CreateAndCalculateTrade("C", 6_000_000.00m, 95.00m);
            _portfolioService.UpdatePortfolio(trade.SubPortfolio, trade.InstrumentName, trade);
        }

        private void ExecuteTC08()
        {
            ExecuteTC07();
            var trade = CreateAndCalculateTrade("D", 4_000_000.00m, 104.00m);
            _portfolioService.UpdatePortfolio(trade.SubPortfolio, trade.InstrumentName, trade);
        }

        #endregion
    }
}
