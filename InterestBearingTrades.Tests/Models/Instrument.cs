using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace InterestBearingTrades.Tests.Models
{
    /// <summary>
    /// Represents an interest-bearing instrument configuration
    /// </summary>
    public class Instrument
    {
        public string Name { get; set; }
        public decimal CouponRate { get; set; }
        public DateTime MaturityDate { get; set; }
        public DayCountConvention DayCount { get; set; }
        public bool IsActive { get; set; }
    }

    public enum DayCountConvention
    {
        Actual365,
        Actual360,
        Thirty360
    }

    /// <summary>
    /// Constants for ledger accounts
    /// </summary>
    public static class LedgerAccounts
    {
        public const string InvestmentSecurities = "Investment Securities";
        public const string PremiumOnSecurities = "Premium on Securities";
        public const string DiscountOnSecurities = "Discount on Securities";
        public const string AccruedInterestReceivable = "Accrued Interest Receivable";
        public const string CBNNostro = "CBN Nostro";
    }
}
