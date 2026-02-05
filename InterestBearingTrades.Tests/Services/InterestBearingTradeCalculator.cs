using InterestBearingTrades.Tests.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace InterestBearingTrades.Tests.Services
{
    /// <summary>
    /// Calculator for interest-bearing trade computations
    /// </summary>
    public class InterestBearingTradeCalculator
    {
        private readonly decimal _accruedInterestFactor;
        private readonly int _decimalPlaces;

        public InterestBearingTradeCalculator(decimal accruedInterestFactor, int decimalPlaces = 2)
        {
            _accruedInterestFactor = accruedInterestFactor;
            _decimalPlaces = decimalPlaces;
        }

        /// <summary>
        /// Calculates all derived values for a trade
        /// Formula Reference:
        /// - Clean Value = Face Value × (Price / 100)
        /// - Accrued Interest (AI) = Face Value × AI Factor
        /// - Dirty / Settlement Amount = Clean Value + AI
        /// - Premium (if Price > 100) = Clean Value − Face Value
        /// - Discount (if Price < 100) = Face Value − Clean Value
        /// </summary>
        public Trade CalculateTrade(Trade trade)
        {
            // Clean Value = Face Value × (Price / 100)
            trade.CleanValue = Round(trade.FaceValue * (trade.Price / 100m));

            // Accrued Interest = Face Value × AI Factor
            trade.AccruedInterest = Round(trade.FaceValue * _accruedInterestFactor);

            // Dirty Value = Clean Value + Accrued Interest
            trade.DirtyValue = Round(trade.CleanValue + trade.AccruedInterest);

            // Premium or Discount
            if (trade.Price > 100m)
            {
                trade.Premium = Round(trade.CleanValue - trade.FaceValue);
                trade.Discount = 0m;
            }
            else if (trade.Price < 100m)
            {
                trade.Discount = Round(trade.FaceValue - trade.CleanValue);
                trade.Premium = 0m;
            }
            else
            {
                trade.Premium = 0m;
                trade.Discount = 0m;
            }

            return trade;
        }

        /// <summary>
        /// Generates accounting entries for a buy trade
        /// </summary>
        public AccountingEntries GenerateAccountingEntries(Trade trade)
        {
            var entries = new AccountingEntries();

            if (trade.Type == TradeType.Buy)
            {
                // Dr Investment Securities (always at face value)
                entries.AddDebit(LedgerAccounts.InvestmentSecurities, trade.FaceValue);

                // Dr Premium on Securities (if premium exists)
                if (trade.Premium > 0)
                {
                    entries.AddDebit(LedgerAccounts.PremiumOnSecurities, trade.Premium);
                }

                // Dr Accrued Interest Receivable
                entries.AddDebit(LedgerAccounts.AccruedInterestReceivable, trade.AccruedInterest);

                // Cr Discount on Securities (if discount exists)
                if (trade.Discount > 0)
                {
                    entries.AddCredit(LedgerAccounts.DiscountOnSecurities, trade.Discount);
                }

                // Cr CBN Nostro (cash payment)
                entries.AddCredit(LedgerAccounts.CBNNostro, trade.DirtyValue);
            }

            return entries;
        }

        private decimal Round(decimal value)
        {
            return Math.Round(value, _decimalPlaces);
        }
    }
}
