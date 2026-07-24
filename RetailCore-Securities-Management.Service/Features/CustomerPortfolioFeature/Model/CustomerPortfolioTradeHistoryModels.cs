using RetailCore_Securities_Management.Domain.Models;
using System;

namespace RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature.Model
{
    public class CustomerPortfolioTradeHistoryFilter : BaseFilter
    {
        public DateTime? Start_Date { get; set; }
        public DateTime? End_Date { get; set; }
    }

    public class CustomerPortfolioTradeHistoryRow
    {
        /// <summary>"Buy" | "Sell"</summary>
        public string TradeType { get; set; }
        public string TransactionId { get; set; }
        public string SecurityName { get; set; }
        public decimal Holdings { get; set; }
        public DateOnly TransactionDate { get; set; }
    }
}
