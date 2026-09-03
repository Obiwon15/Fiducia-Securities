using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace InterestBearingTrades.Tests.Models
{
    /// <summary>
    /// Represents a trade for an interest-bearing security
    /// </summary>
    public class Trade
    {
        public string InstrumentName { get; set; }
        public string SubPortfolio { get; set; }
        public TradeType Type { get; set; }
        public decimal FaceValue { get; set; }
        public decimal Price { get; set; }
        public DateTime TradeDate { get; set; }
        public DateTime ValueDate { get; set; }

        // Derived values (computed by calculator)
        public decimal CleanValue { get; set; }
        public decimal AccruedInterest { get; set; }
        public decimal DirtyValue { get; set; }
        public decimal Premium { get; set; }
        public decimal Discount { get; set; }
    }

    public enum TradeType
    {
        Buy,
        Sell
    }
}
