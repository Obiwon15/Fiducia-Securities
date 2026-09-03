using InterestBearingTrades.Tests.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace InterestBearingTrades.Tests.Services
{
    /// <summary>
    /// Service for managing portfolio positions and updates
    /// </summary>
    public class PortfolioService
    {
        private readonly Dictionary<string, Portfolio> _portfolios;

        public PortfolioService()
        {
            _portfolios = new Dictionary<string, Portfolio>();
        }

        /// <summary>
        /// Gets a portfolio by sub-portfolio name, creating it if it doesn't exist
        /// </summary>
        public Portfolio GetPortfolio(string subPortfolioName, string instrumentName)
        {
            string key = $"{subPortfolioName}_{instrumentName}";

            if (!_portfolios.ContainsKey(key))
            {
                _portfolios[key] = new Portfolio
                {
                    SubPortfolioName = subPortfolioName,
                    InstrumentName = instrumentName,
                    FaceValue = 0m,
                    BookValue = 0m,
                    PremiumRemaining = 0m,
                    DiscountRemaining = 0m
                };
            }

            return _portfolios[key];
        }

        /// <summary>
        /// Updates a portfolio with a new trade
        /// </summary>
        public void UpdatePortfolio(string subPortfolioName, string instrumentName, Trade trade)
        {
            var portfolio = GetPortfolio(subPortfolioName, instrumentName);

            if (trade.Type == TradeType.Buy)
            {
                // Add to face value
                portfolio.FaceValue += trade.FaceValue;

                // Add to book value (clean value, which includes premium/discount)
                portfolio.BookValue += trade.CleanValue;

                // Add premium
                portfolio.PremiumRemaining += trade.Premium;

                // Add discount
                portfolio.DiscountRemaining += trade.Discount;
            }
            else if (trade.Type == TradeType.Sell)
            {
                // Subtract from face value
                portfolio.FaceValue -= trade.FaceValue;

                // Subtract from book value
                portfolio.BookValue -= trade.CleanValue;

                // Note: Premium/Discount handling for sells would require
                // proportional calculation based on WAC
            }

            // Round all values
            portfolio.FaceValue = Math.Round(portfolio.FaceValue, 2);
            portfolio.BookValue = Math.Round(portfolio.BookValue, 2);
            portfolio.PremiumRemaining = Math.Round(portfolio.PremiumRemaining, 2);
            portfolio.DiscountRemaining = Math.Round(portfolio.DiscountRemaining, 2);
        }

        /// <summary>
        /// Gets all portfolios for a specific sub-portfolio
        /// </summary>
        public IEnumerable<Portfolio> GetAllPortfoliosForSubPortfolio(string subPortfolioName)
        {
            return _portfolios.Values.Where(p => p.SubPortfolioName == subPortfolioName);
        }

        /// <summary>
        /// Gets all sub-portfolios
        /// </summary>
        public IEnumerable<Portfolio> GetAllPortfolios()
        {
            return _portfolios.Values;
        }

        /// <summary>
        /// Clears all portfolios (for testing)
        /// </summary>
        public void Clear()
        {
            _portfolios.Clear();
        }

        /// <summary>
        /// Gets a snapshot of a portfolio (clone)
        /// </summary>
        public Portfolio GetPortfolioSnapshot(string subPortfolioName, string instrumentName)
        {
            return GetPortfolio(subPortfolioName, instrumentName).Clone();
        }
    }
}
