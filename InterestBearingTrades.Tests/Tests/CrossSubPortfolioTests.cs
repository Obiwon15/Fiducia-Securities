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
    /// Unit tests for TC-CSP-01: Cross Sub-Portfolio Burst Buys (10 Trades)
    /// Tests portfolio isolation, aggregation, and integrity across multiple sub-portfolios
    /// </summary>
    public class CrossSubPortfolioTests : IDisposable
    {
        private const string INSTRUMENT_NAME = "FGN 12.00% 2028 (TEST)";
        private const decimal AI_FACTOR = 0.0098630137m;
        private readonly InterestBearingTradeCalculator _calculator;
        private readonly PortfolioService _portfolioService;
        private readonly DateTime _tradeDate = new DateTime(2026, 1, 31);

        public CrossSubPortfolioTests()
        {
            _calculator = new InterestBearingTradeCalculator(AI_FACTOR, 2);
            _portfolioService = new PortfolioService();
        }

        public void Dispose()
        {
            _portfolioService.Clear();
        }

        #region Trade Burst Tests

        [Fact]
        public void Trade01_SubPortA_ParBuy_ComputesAndUpdatesCorrectly()
        {
            // Arrange
            var trade = CreateAndCalculateTrade("A", 5_000_000.00m, 100.00m);

            // Assert - Derived Values
            Assert.Equal(5_000_000.00m, trade.CleanValue);
            Assert.Equal(49_315.07m, trade.AccruedInterest);
            Assert.Equal(5_049_315.07m, trade.DirtyValue);
            Assert.Equal(0.00m, trade.Premium);
            Assert.Equal(0.00m, trade.Discount);

            // Act - Update Portfolio
            _portfolioService.UpdatePortfolio(trade.SubPortfolio, trade.InstrumentName, trade);

            // Assert - Accounting
            var entries = _calculator.GenerateAccountingEntries(trade);
            Assert.True(entries.IsBalanced());
            AssertAccountingEntry(entries, LedgerAccounts.InvestmentSecurities, EntryType.Debit, 5_000_000.00m);
            AssertAccountingEntry(entries, LedgerAccounts.AccruedInterestReceivable, EntryType.Debit, 49_315.07m);
            AssertAccountingEntry(entries, LedgerAccounts.CBNNostro, EntryType.Credit, 5_049_315.07m);

            // Assert - Portfolio Update
            var portfolio = _portfolioService.GetPortfolio("A", INSTRUMENT_NAME);
            Assert.Equal(5_000_000.00m, portfolio.FaceValue);
            Assert.Equal(5_000_000.00m, portfolio.BookValue);
            Assert.Equal(0.00m, portfolio.PremiumRemaining);
            Assert.Equal(0.00m, portfolio.DiscountRemaining);
            Assert.Equal(100.00m, portfolio.WAC);

            // Assert - Cross-Portfolio (B, C, D must be empty)
            AssertPortfolioEmpty("B");
            AssertPortfolioEmpty("C");
            AssertPortfolioEmpty("D");
        }

        [Fact]
        public void Trade02_SubPortB_ParBuy_DoesNotAffectPortfolioA()
        {
            // Arrange - Execute Trade 1
            ExecuteTrade(1);
            var portfolioABefore = _portfolioService.GetPortfolioSnapshot("A", INSTRUMENT_NAME);

            // Act - Execute Trade 2
            var trade = CreateAndCalculateTrade("B", 4_000_000.00m, 100.00m);
            _portfolioService.UpdatePortfolio(trade.SubPortfolio, trade.InstrumentName, trade);

            // Assert - Trade 2 Derived Values
            Assert.Equal(4_000_000.00m, trade.CleanValue);
            Assert.Equal(39_452.05m, trade.AccruedInterest);
            Assert.Equal(4_039_452.05m, trade.DirtyValue);

            // Assert - Accounting
            var entries = _calculator.GenerateAccountingEntries(trade);
            Assert.True(entries.IsBalanced());
            AssertAccountingEntry(entries, LedgerAccounts.InvestmentSecurities, EntryType.Debit, 4_000_000.00m);
            AssertAccountingEntry(entries, LedgerAccounts.AccruedInterestReceivable, EntryType.Debit, 39_452.05m);
            AssertAccountingEntry(entries, LedgerAccounts.CBNNostro, EntryType.Credit, 4_039_452.05m);

            // Assert - Portfolio B
            var portfolioB = _portfolioService.GetPortfolio("B", INSTRUMENT_NAME);
            Assert.Equal(4_000_000.00m, portfolioB.FaceValue);
            Assert.Equal(4_000_000.00m, portfolioB.BookValue);
            Assert.Equal(0.00m, portfolioB.PremiumRemaining);
            Assert.Equal(0.00m, portfolioB.DiscountRemaining);
            Assert.Equal(100.00m, portfolioB.WAC);

            // Assert - Portfolio A unchanged
            AssertPortfolioUnchanged("A", portfolioABefore);
        }

        [Fact]
        public void Trade03_SubPortC_DiscountBuy_ComputesDiscountCorrectly()
        {
            // Arrange
            ExecuteTrades(1, 2);

            // Act
            var trade = CreateAndCalculateTrade("C", 6_000_000.00m, 95.00m);
            _portfolioService.UpdatePortfolio(trade.SubPortfolio, trade.InstrumentName, trade);

            // Assert - Derived Values
            Assert.Equal(5_700_000.00m, trade.CleanValue);
            Assert.Equal(300_000.00m, trade.Discount);
            Assert.Equal(59_178.08m, trade.AccruedInterest);
            Assert.Equal(5_759_178.08m, trade.DirtyValue);

            // Assert - Accounting (includes Discount credit)
            var entries = _calculator.GenerateAccountingEntries(trade);
            Assert.True(entries.IsBalanced());
            AssertAccountingEntry(entries, LedgerAccounts.InvestmentSecurities, EntryType.Debit, 6_000_000.00m);
            AssertAccountingEntry(entries, LedgerAccounts.AccruedInterestReceivable, EntryType.Debit, 59_178.08m);
            AssertAccountingEntry(entries, LedgerAccounts.DiscountOnSecurities, EntryType.Credit, 300_000.00m);
            AssertAccountingEntry(entries, LedgerAccounts.CBNNostro, EntryType.Credit, 5_759_178.08m);

            // Assert - Portfolio C
            var portfolioC = _portfolioService.GetPortfolio("C", INSTRUMENT_NAME);
            Assert.Equal(6_000_000.00m, portfolioC.FaceValue);
            Assert.Equal(5_700_000.00m, portfolioC.BookValue);
            Assert.Equal(0.00m, portfolioC.PremiumRemaining);
            Assert.Equal(300_000.00m, portfolioC.DiscountRemaining);
            Assert.Equal(95.00m, portfolioC.WAC);
        }

        [Fact]
        public void Trade04_SubPortD_PremiumBuy_ComputesPremiumCorrectly()
        {
            // Arrange
            ExecuteTrades(1, 2, 3);

            // Act
            var trade = CreateAndCalculateTrade("D", 3_000_000.00m, 104.00m);
            _portfolioService.UpdatePortfolio(trade.SubPortfolio, trade.InstrumentName, trade);

            // Assert - Derived Values
            Assert.Equal(3_120_000.00m, trade.CleanValue);
            Assert.Equal(120_000.00m, trade.Premium);
            Assert.Equal(29_589.04m, trade.AccruedInterest);
            Assert.Equal(3_149_589.04m, trade.DirtyValue);

            // Assert - Accounting (includes Premium debit)
            var entries = _calculator.GenerateAccountingEntries(trade);
            Assert.True(entries.IsBalanced());
            AssertAccountingEntry(entries, LedgerAccounts.InvestmentSecurities, EntryType.Debit, 3_000_000.00m);
            AssertAccountingEntry(entries, LedgerAccounts.PremiumOnSecurities, EntryType.Debit, 120_000.00m);
            AssertAccountingEntry(entries, LedgerAccounts.AccruedInterestReceivable, EntryType.Debit, 29_589.04m);
            AssertAccountingEntry(entries, LedgerAccounts.CBNNostro, EntryType.Credit, 3_149_589.04m);

            // Assert - Portfolio D
            var portfolioD = _portfolioService.GetPortfolio("D", INSTRUMENT_NAME);
            Assert.Equal(3_000_000.00m, portfolioD.FaceValue);
            Assert.Equal(3_120_000.00m, portfolioD.BookValue);
            Assert.Equal(120_000.00m, portfolioD.PremiumRemaining);
            Assert.Equal(0.00m, portfolioD.DiscountRemaining);
            Assert.Equal(104.00m, portfolioD.WAC);
        }

        [Fact]
        public void Trade05_SubPortA_PremiumBuy_UpdatesWAC()
        {
            // Arrange
            ExecuteTrades(1, 2, 3, 4);
            var portfolioABefore = _portfolioService.GetPortfolioSnapshot("A", INSTRUMENT_NAME);

            // Act
            var trade = CreateAndCalculateTrade("A", 4_000_000.00m, 103.00m);
            _portfolioService.UpdatePortfolio(trade.SubPortfolio, trade.InstrumentName, trade);

            // Assert - Derived Values
            Assert.Equal(4_120_000.00m, trade.CleanValue);
            Assert.Equal(120_000.00m, trade.Premium);
            Assert.Equal(39_452.05m, trade.AccruedInterest);
            Assert.Equal(4_159_452.05m, trade.DirtyValue);

            // Assert - Portfolio A Running Totals
            var portfolioA = _portfolioService.GetPortfolio("A", INSTRUMENT_NAME);
            Assert.Equal(9_000_000.00m, portfolioA.FaceValue); // 5M + 4M
            Assert.Equal(9_120_000.00m, portfolioA.BookValue); // 5M + 4.12M
            Assert.Equal(120_000.00m, portfolioA.PremiumRemaining);
            Assert.Equal(0.00m, portfolioA.DiscountRemaining);
            Assert.Equal(101.33m, portfolioA.WAC); // (9.12M / 9M) * 100
        }

        [Fact]
        public void Trade06_SubPortB_DiscountBuy_UpdatesPortfolioB()
        {
            // Arrange
            ExecuteTrades(1, 2, 3, 4, 5);

            // Act
            var trade = CreateAndCalculateTrade("B", 2_000_000.00m, 97.00m);
            _portfolioService.UpdatePortfolio(trade.SubPortfolio, trade.InstrumentName, trade);

            // Assert - Derived Values
            Assert.Equal(1_940_000.00m, trade.CleanValue);
            Assert.Equal(60_000.00m, trade.Discount);
            Assert.Equal(19_726.03m, trade.AccruedInterest);
            Assert.Equal(1_959_726.03m, trade.DirtyValue);

            // Assert - Portfolio B Running Totals
            var portfolioB = _portfolioService.GetPortfolio("B", INSTRUMENT_NAME);
            Assert.Equal(6_000_000.00m, portfolioB.FaceValue); // 4M + 2M
            Assert.Equal(5_940_000.00m, portfolioB.BookValue); // 4M + 1.94M
            Assert.Equal(0.00m, portfolioB.PremiumRemaining);
            Assert.Equal(60_000.00m, portfolioB.DiscountRemaining);
            Assert.Equal(99.00m, portfolioB.WAC); // (5.94M / 6M) * 100
        }

        [Fact]
        public void Trade07_SubPortC_ParBuy_RecalculatesWAC()
        {
            // Arrange
            ExecuteTrades(1, 2, 3, 4, 5, 6);

            // Act
            var trade = CreateAndCalculateTrade("C", 3_000_000.00m, 100.00m);
            _portfolioService.UpdatePortfolio(trade.SubPortfolio, trade.InstrumentName, trade);

            // Assert - Derived Values
            Assert.Equal(3_000_000.00m, trade.CleanValue);
            Assert.Equal(29_589.04m, trade.AccruedInterest);
            Assert.Equal(3_029_589.04m, trade.DirtyValue);

            // Assert - Portfolio C Running Totals
            var portfolioC = _portfolioService.GetPortfolio("C", INSTRUMENT_NAME);
            Assert.Equal(9_000_000.00m, portfolioC.FaceValue); // 6M + 3M
            Assert.Equal(8_700_000.00m, portfolioC.BookValue); // 5.7M + 3M
            Assert.Equal(0.00m, portfolioC.PremiumRemaining);
            Assert.Equal(300_000.00m, portfolioC.DiscountRemaining); // Unchanged
            Assert.Equal(96.67m, portfolioC.WAC); // (8.7M / 9M) * 100
        }

        [Fact]
        public void Trade08_SubPortD_DiscountBuy_PremiumAndDiscountCoexist()
        {
            // Arrange
            ExecuteTrades(1, 2, 3, 4, 5, 6, 7);

            // Act
            var trade = CreateAndCalculateTrade("D", 5_000_000.00m, 96.00m);
            _portfolioService.UpdatePortfolio(trade.SubPortfolio, trade.InstrumentName, trade);

            // Assert - Derived Values
            Assert.Equal(4_800_000.00m, trade.CleanValue);
            Assert.Equal(200_000.00m, trade.Discount);
            Assert.Equal(49_315.07m, trade.AccruedInterest);
            Assert.Equal(4_849_315.07m, trade.DirtyValue);

            // Assert - Portfolio D (Premium and Discount coexist, NOT netted)
            var portfolioD = _portfolioService.GetPortfolio("D", INSTRUMENT_NAME);
            Assert.Equal(8_000_000.00m, portfolioD.FaceValue); // 3M + 5M
            Assert.Equal(7_920_000.00m, portfolioD.BookValue); // 3.12M + 4.8M
            Assert.Equal(120_000.00m, portfolioD.PremiumRemaining); // From Trade 4
            Assert.Equal(200_000.00m, portfolioD.DiscountRemaining); // From Trade 8
            Assert.Equal(99.00m, portfolioD.WAC); // (7.92M / 8M) * 100
        }

        [Fact]
        public void Trade09_SubPortA_ParBuy_AggregatesWithMixed()
        {
            // Arrange
            ExecuteTrades(1, 2, 3, 4, 5, 6, 7, 8);

            // Act
            var trade = CreateAndCalculateTrade("A", 6_000_000.00m, 100.00m);
            _portfolioService.UpdatePortfolio(trade.SubPortfolio, trade.InstrumentName, trade);

            // Assert - Derived Values
            Assert.Equal(6_000_000.00m, trade.CleanValue);
            Assert.Equal(59_178.08m, trade.AccruedInterest);
            Assert.Equal(6_059_178.08m, trade.DirtyValue);

            // Assert - Portfolio A Running Totals
            var portfolioA = _portfolioService.GetPortfolio("A", INSTRUMENT_NAME);
            Assert.Equal(15_000_000.00m, portfolioA.FaceValue); // 5M + 4M + 6M
            Assert.Equal(15_120_000.00m, portfolioA.BookValue); // 5M + 4.12M + 6M
            Assert.Equal(120_000.00m, portfolioA.PremiumRemaining);
            Assert.Equal(0.00m, portfolioA.DiscountRemaining);
            Assert.Equal(100.80m, portfolioA.WAC); // (15.12M / 15M) * 100
        }

        [Fact]
        public void Trade10_SubPortB_PremiumBuy_PremiumAndDiscountCoexist()
        {
            // Arrange
            ExecuteTrades(1, 2, 3, 4, 5, 6, 7, 8, 9);

            // Act
            var trade = CreateAndCalculateTrade("B", 3_000_000.00m, 102.00m);
            _portfolioService.UpdatePortfolio(trade.SubPortfolio, trade.InstrumentName, trade);

            // Assert - Derived Values
            Assert.Equal(3_060_000.00m, trade.CleanValue);
            Assert.Equal(60_000.00m, trade.Premium);
            Assert.Equal(29_589.04m, trade.AccruedInterest);
            Assert.Equal(3_089_589.04m, trade.DirtyValue);

            // Assert - Portfolio B (Premium and Discount coexist, NOT netted, WAC = 100%)
            var portfolioB = _portfolioService.GetPortfolio("B", INSTRUMENT_NAME);
            Assert.Equal(9_000_000.00m, portfolioB.FaceValue); // 4M + 2M + 3M
            Assert.Equal(9_000_000.00m, portfolioB.BookValue); // 4M + 1.94M + 3.06M
            Assert.Equal(60_000.00m, portfolioB.PremiumRemaining); // From Trade 10
            Assert.Equal(60_000.00m, portfolioB.DiscountRemaining); // From Trade 6
            Assert.Equal(100.00m, portfolioB.WAC); // (9M / 9M) * 100 - Perfect balance!
        }

        #endregion

        #region Final Portfolio Snapshot Tests

        [Fact]
        public void FinalSnapshot_PortfolioA_MatchesExpected()
        {
            // Arrange - Execute all 10 trades
            ExecuteAllTrades();

            // Assert
            var portfolio = _portfolioService.GetPortfolio("A", INSTRUMENT_NAME);
            Assert.Equal(15_000_000.00m, portfolio.FaceValue);
            Assert.Equal(15_120_000.00m, portfolio.BookValue);
            Assert.Equal(120_000.00m, portfolio.PremiumRemaining);
            Assert.Equal(0.00m, portfolio.DiscountRemaining);
            Assert.Equal(100.80m, portfolio.WAC);
        }

        [Fact]
        public void FinalSnapshot_PortfolioB_MatchesExpected()
        {
            // Arrange - Execute all 10 trades
            ExecuteAllTrades();

            // Assert
            var portfolio = _portfolioService.GetPortfolio("B", INSTRUMENT_NAME);
            Assert.Equal(9_000_000.00m, portfolio.FaceValue);
            Assert.Equal(9_000_000.00m, portfolio.BookValue);
            Assert.Equal(60_000.00m, portfolio.PremiumRemaining);
            Assert.Equal(60_000.00m, portfolio.DiscountRemaining);
            Assert.Equal(100.00m, portfolio.WAC);
        }

        [Fact]
        public void FinalSnapshot_PortfolioC_MatchesExpected()
        {
            // Arrange - Execute all 10 trades
            ExecuteAllTrades();

            // Assert
            var portfolio = _portfolioService.GetPortfolio("C", INSTRUMENT_NAME);
            Assert.Equal(9_000_000.00m, portfolio.FaceValue);
            Assert.Equal(8_700_000.00m, portfolio.BookValue);
            Assert.Equal(0.00m, portfolio.PremiumRemaining);
            Assert.Equal(300_000.00m, portfolio.DiscountRemaining);
            Assert.Equal(96.67m, portfolio.WAC);
        }

        [Fact]
        public void FinalSnapshot_PortfolioD_MatchesExpected()
        {
            // Arrange - Execute all 10 trades
            ExecuteAllTrades();

            // Assert
            var portfolio = _portfolioService.GetPortfolio("D", INSTRUMENT_NAME);
            Assert.Equal(8_000_000.00m, portfolio.FaceValue);
            Assert.Equal(7_920_000.00m, portfolio.BookValue);
            Assert.Equal(120_000.00m, portfolio.PremiumRemaining);
            Assert.Equal(200_000.00m, portfolio.DiscountRemaining);
            Assert.Equal(99.00m, portfolio.WAC);
        }

        #endregion

        #region Cross-Portfolio Integrity Assertions (CPI)

        [Fact]
        public void CPI01_PortfolioIsolation_EachPortfolioShowsOnlyItsOwnTrades()
        {
            // Arrange
            ExecuteAllTrades();

            // Assert - Verify each portfolio has distinct, non-overlapping face values
            var portfolioA = _portfolioService.GetPortfolio("A", INSTRUMENT_NAME);
            var portfolioB = _portfolioService.GetPortfolio("B", INSTRUMENT_NAME);
            var portfolioC = _portfolioService.GetPortfolio("C", INSTRUMENT_NAME);
            var portfolioD = _portfolioService.GetPortfolio("D", INSTRUMENT_NAME);

            Assert.Equal(15_000_000.00m, portfolioA.FaceValue);
            Assert.Equal(9_000_000.00m, portfolioB.FaceValue);
            Assert.Equal(9_000_000.00m, portfolioC.FaceValue);
            Assert.Equal(8_000_000.00m, portfolioD.FaceValue);

            // Total face value across all portfolios
            decimal totalFaceValue = portfolioA.FaceValue + portfolioB.FaceValue +
                                    portfolioC.FaceValue + portfolioD.FaceValue;
            Assert.Equal(41_000_000.00m, totalFaceValue);
        }

        [Fact]
        public void CPI02_NoAggregationLeakage_NoPortfolioShowsCombinedTotals()
        {
            // Arrange
            ExecuteAllTrades();

            // Assert - No portfolio should show the combined total of 41M
            var portfolioA = _portfolioService.GetPortfolio("A", INSTRUMENT_NAME);
            var portfolioB = _portfolioService.GetPortfolio("B", INSTRUMENT_NAME);
            var portfolioC = _portfolioService.GetPortfolio("C", INSTRUMENT_NAME);
            var portfolioD = _portfolioService.GetPortfolio("D", INSTRUMENT_NAME);

            Assert.NotEqual(41_000_000.00m, portfolioA.FaceValue);
            Assert.NotEqual(41_000_000.00m, portfolioB.FaceValue);
            Assert.NotEqual(41_000_000.00m, portfolioC.FaceValue);
            Assert.NotEqual(41_000_000.00m, portfolioD.FaceValue);

            // Each portfolio must be less than the total
            Assert.True(portfolioA.FaceValue < 41_000_000.00m);
            Assert.True(portfolioB.FaceValue < 41_000_000.00m);
            Assert.True(portfolioC.FaceValue < 41_000_000.00m);
            Assert.True(portfolioD.FaceValue < 41_000_000.00m);
        }

        [Fact]
        public void CPI03_InstrumentMultiPortfolioView_ShowsSeparateRowsPerPortfolio()
        {
            // Arrange
            ExecuteAllTrades();

            // Act - Get all portfolios for the instrument
            var allPortfolios = _portfolioService.GetAllPortfolios();
            var instrumentPortfolios = new List<Portfolio>();
            foreach (var p in allPortfolios)
            {
                if (p.InstrumentName == INSTRUMENT_NAME)
                {
                    instrumentPortfolios.Add(p);
                }
            }

            // Assert - Must have 4 separate portfolio rows
            Assert.Equal(4, instrumentPortfolios.Count);

            // Each sub-portfolio must appear exactly once
            Assert.Contains(instrumentPortfolios, p => p.SubPortfolioName == "A");
            Assert.Contains(instrumentPortfolios, p => p.SubPortfolioName == "B");
            Assert.Contains(instrumentPortfolios, p => p.SubPortfolioName == "C");
            Assert.Contains(instrumentPortfolios, p => p.SubPortfolioName == "D");
        }

        [Fact]
        public void CPI04_PremiumAndDiscountNotNetted_BothExistSeparately()
        {
            // Arrange
            ExecuteAllTrades();

            // Assert - Portfolio B: Has both premium and discount, NOT netted
            var portfolioB = _portfolioService.GetPortfolio("B", INSTRUMENT_NAME);
            Assert.True(portfolioB.PremiumRemaining > 0);
            Assert.True(portfolioB.DiscountRemaining > 0);
            Assert.Equal(60_000.00m, portfolioB.PremiumRemaining);
            Assert.Equal(60_000.00m, portfolioB.DiscountRemaining);

            // Assert - Portfolio D: Has both premium and discount, NOT netted
            var portfolioD = _portfolioService.GetPortfolio("D", INSTRUMENT_NAME);
            Assert.True(portfolioD.PremiumRemaining > 0);
            Assert.True(portfolioD.DiscountRemaining > 0);
            Assert.Equal(120_000.00m, portfolioD.PremiumRemaining);
            Assert.Equal(200_000.00m, portfolioD.DiscountRemaining);

            // If they were netted, one would be zero - verify they're NOT
            Assert.NotEqual(0.00m, portfolioB.PremiumRemaining);
            Assert.NotEqual(0.00m, portfolioB.DiscountRemaining);
            Assert.NotEqual(0.00m, portfolioD.PremiumRemaining);
            Assert.NotEqual(0.00m, portfolioD.DiscountRemaining);
        }

        [Fact]
        public void CPI05_TradeRecordIntegrity_SubPortfolioMetadataPreserved()
        {
            // This test verifies that trade metadata (sub-portfolio assignment) is preserved
            // In a real system, you would query the trade repository to verify stored metadata

            // Arrange
            var trades = new List<Trade>();

            // Execute and store all trades
            trades.Add(CreateAndCalculateTrade("A", 5_000_000.00m, 100.00m));
            trades.Add(CreateAndCalculateTrade("B", 4_000_000.00m, 100.00m));
            trades.Add(CreateAndCalculateTrade("C", 6_000_000.00m, 95.00m));
            trades.Add(CreateAndCalculateTrade("D", 3_000_000.00m, 104.00m));
            trades.Add(CreateAndCalculateTrade("A", 4_000_000.00m, 103.00m));
            trades.Add(CreateAndCalculateTrade("B", 2_000_000.00m, 97.00m));
            trades.Add(CreateAndCalculateTrade("C", 3_000_000.00m, 100.00m));
            trades.Add(CreateAndCalculateTrade("D", 5_000_000.00m, 96.00m));
            trades.Add(CreateAndCalculateTrade("A", 6_000_000.00m, 100.00m));
            trades.Add(CreateAndCalculateTrade("B", 3_000_000.00m, 102.00m));

            // Assert - Each trade preserves its original sub-portfolio assignment
            Assert.Equal("A", trades[0].SubPortfolio);
            Assert.Equal("B", trades[1].SubPortfolio);
            Assert.Equal("C", trades[2].SubPortfolio);
            Assert.Equal("D", trades[3].SubPortfolio);
            Assert.Equal("A", trades[4].SubPortfolio);
            Assert.Equal("B", trades[5].SubPortfolio);
            Assert.Equal("C", trades[6].SubPortfolio);
            Assert.Equal("D", trades[7].SubPortfolio);
            Assert.Equal("A", trades[8].SubPortfolio);
            Assert.Equal("B", trades[9].SubPortfolio);

            // Verify count of trades per sub-portfolio
            int countA = 0, countB = 0, countC = 0, countD = 0;
            foreach (var trade in trades)
            {
                if (trade.SubPortfolio == "A") countA++;
                if (trade.SubPortfolio == "B") countB++;
                if (trade.SubPortfolio == "C") countC++;
                if (trade.SubPortfolio == "D") countD++;
            }

            Assert.Equal(3, countA); // Trades 1, 5, 9
            Assert.Equal(3, countB); // Trades 2, 6, 10
            Assert.Equal(2, countC); // Trades 3, 7
            Assert.Equal(2, countD); // Trades 4, 8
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

        private void ExecuteTrade(int tradeNumber)
        {
            var tradeData = GetTradeData(tradeNumber);
            var trade = CreateAndCalculateTrade(tradeData.SubPortfolio, tradeData.FaceValue, tradeData.Price);
            _portfolioService.UpdatePortfolio(trade.SubPortfolio, trade.InstrumentName, trade);
        }

        private void ExecuteTrades(params int[] tradeNumbers)
        {
            foreach (var tradeNumber in tradeNumbers)
            {
                ExecuteTrade(tradeNumber);
            }
        }

        private void ExecuteAllTrades()
        {
            for (int i = 1; i <= 10; i++)
            {
                ExecuteTrade(i);
            }
        }

        private (string SubPortfolio, decimal FaceValue, decimal Price) GetTradeData(int tradeNumber)
        {
            return tradeNumber switch
            {
                1 => ("A", 5_000_000.00m, 100.00m),
                2 => ("B", 4_000_000.00m, 100.00m),
                3 => ("C", 6_000_000.00m, 95.00m),
                4 => ("D", 3_000_000.00m, 104.00m),
                5 => ("A", 4_000_000.00m, 103.00m),
                6 => ("B", 2_000_000.00m, 97.00m),
                7 => ("C", 3_000_000.00m, 100.00m),
                8 => ("D", 5_000_000.00m, 96.00m),
                9 => ("A", 6_000_000.00m, 100.00m),
                10 => ("B", 3_000_000.00m, 102.00m),
                _ => throw new ArgumentException($"Invalid trade number: {tradeNumber}")
            };
        }

        private void AssertAccountingEntry(AccountingEntries entries, string ledger, EntryType type, decimal expectedAmount)
        {
            var entry = entries.Entries.Find(e => e.LedgerAccount == ledger && e.Type == type);
            Assert.NotNull(entry);
            Assert.Equal(expectedAmount, entry.Amount);
        }

        private void AssertPortfolioEmpty(string subPortfolioName)
        {
            var portfolio = _portfolioService.GetPortfolio(subPortfolioName, INSTRUMENT_NAME);
            Assert.Equal(0.00m, portfolio.FaceValue);
            Assert.Equal(0.00m, portfolio.BookValue);
        }

        private void AssertPortfolioUnchanged(string subPortfolioName, Portfolio expectedState)
        {
            var portfolio = _portfolioService.GetPortfolio(subPortfolioName, INSTRUMENT_NAME);
            Assert.Equal(expectedState.FaceValue, portfolio.FaceValue);
            Assert.Equal(expectedState.BookValue, portfolio.BookValue);
            Assert.Equal(expectedState.PremiumRemaining, portfolio.PremiumRemaining);
            Assert.Equal(expectedState.DiscountRemaining, portfolio.DiscountRemaining);
        }

        #endregion
    }
}
