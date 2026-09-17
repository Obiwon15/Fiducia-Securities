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

    public class SubAccountInstrumentTradeHistoryFilter : BaseFilter
    {
        public DateTime? Start_Date { get; set; }
        public DateTime? End_Date { get; set; }
    }

    public class SubAccountInstrumentTradeHistoryRow
    {
        /// <summary>The SecurityTransaction.Id — pass this to the Trade Details endpoint for the row's "View" action.</summary>
        public Guid TransactionId { get; set; }
        /// <summary>"Buy" | "Sell"</summary>
        public string TradeType { get; set; }
        /// <summary>Human/reference-facing transaction identifier shown in the "Transaction ID" column.</summary>
        public string Reference { get; set; }
        public string SecurityName { get; set; }
        public decimal TradeValue { get; set; }
        public DateTime TransactionDate { get; set; }
    }
}
