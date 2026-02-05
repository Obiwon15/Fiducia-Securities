using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace InterestBearingTrades.Tests.Models
{
    /// <summary>
    /// Represents an accounting journal entry
    /// </summary>
    public class AccountingEntry
    {
        public string LedgerAccount { get; set; }
        public EntryType Type { get; set; }
        public decimal Amount { get; set; }

        public override string ToString()
        {
            return $"{Type} {LedgerAccount} {Amount:N2}";
        }
    }

    public enum EntryType
    {
        Debit,
        Credit
    }

    /// <summary>
    /// Represents a complete set of accounting entries for a trade
    /// </summary>
    public class AccountingEntries
    {
        public List<AccountingEntry> Entries { get; set; } = new List<AccountingEntry>();

        public void AddDebit(string ledger, decimal amount)
        {
            if (amount > 0)
            {
                Entries.Add(new AccountingEntry
                {
                    LedgerAccount = ledger,
                    Type = EntryType.Debit,
                    Amount = amount
                });
            }
        }

        public void AddCredit(string ledger, decimal amount)
        {
            if (amount > 0)
            {
                Entries.Add(new AccountingEntry
                {
                    LedgerAccount = ledger,
                    Type = EntryType.Credit,
                    Amount = amount
                });
            }
        }

        /// <summary>
        /// Validates that debits equal credits
        /// </summary>
        public bool IsBalanced()
        {
            decimal totalDebits = 0;
            decimal totalCredits = 0;

            foreach (var entry in Entries)
            {
                if (entry.Type == EntryType.Debit)
                    totalDebits += entry.Amount;
                else
                    totalCredits += entry.Amount;
            }

            return totalDebits == totalCredits;
        }
    }
}
