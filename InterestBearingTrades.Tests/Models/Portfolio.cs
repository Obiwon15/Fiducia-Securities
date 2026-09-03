using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace InterestBearingTrades.Tests.Models
{
    /// <summary>
    /// Represents a sub-portfolio position for an instrument
    /// </summary>
    public class Portfolio
    {
        public string SubPortfolioName { get; set; }
        public string InstrumentName { get; set; }
        public decimal FaceValue { get; set; }
        public decimal BookValue { get; set; }
        public decimal PremiumRemaining { get; set; }
        public decimal DiscountRemaining { get; set; }

        /// <summary>
        /// Weighted Average Cost as a percentage
        /// WAC % = (BookValue / FaceValue) × 100
        /// </summary>
        public decimal WAC
        {
            get
            {
                if (FaceValue == 0) return 0;
                return Math.Round((BookValue / FaceValue) * 100, 2);
            }
        }

        public Portfolio Clone()
        {
            return new Portfolio
            {
                SubPortfolioName = this.SubPortfolioName,
                InstrumentName = this.InstrumentName,
                FaceValue = this.FaceValue,
                BookValue = this.BookValue,
                PremiumRemaining = this.PremiumRemaining,
                DiscountRemaining = this.DiscountRemaining
            };
        }
    }
}
