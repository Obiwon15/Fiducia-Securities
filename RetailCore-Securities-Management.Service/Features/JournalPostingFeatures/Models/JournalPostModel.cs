using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Models;
using System.ComponentModel.DataAnnotations;

namespace RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models
{

    public class JournalPostModel
    {
        public string requestId { get; set; } = Guid.NewGuid().ToString();
        public string currencyCode { get; set; }
        public string postedBy { get; set; }
        public string approvedBy { get; set; }
        public DateTime approvedDate { get; set; } = new DateTime(DateTime.UtcNow.Date.Year, DateTime.UtcNow.Date.Month, DateTime.UtcNow.Date.Day, 2, 0, 0, DateTimeKind.Utc);
        public DateTime postedDate { get; set; } = new DateTime(DateTime.UtcNow.Date.Year, DateTime.UtcNow.Date.Month, DateTime.UtcNow.Date.Day, 2, 0, 0, DateTimeKind.Utc);
        public int multipleDebit { get; set; }
        public DateOnly valueDate { get; set; } = DateOnly.FromDateTime(DateTime.Now);
        public string reconciliationRemarks { get; set; }
        public string ChannelId { get; set; }
        public bool isFuture { get; set; } = false;
        public TransactionCategory transactionCategory { get; set; }
        public TransactionSource transactionSource { get; set; } = TransactionSource.ThirdParty;
        public TransactionSubSource transactionSubSource { get; set; } = TransactionSubSource.WithinBankTransfer;
        public string thirdPartySource { get; set; } = "Internal posting";
        public List<Creditentry> creditEntries { get; set; } = new();
        public List<Debitentry> debitEntries { get; set; } = new();
        public string InitiatedBy { get; set; }
        public string InitiatedByBranchCode { get; set; }
        public string PostedByBranchCode { get; set; }
        public string ApprovedByBranchCode { get; set; }
        public DateTime InitiatedDate { get; set; } = new DateTime(DateTime.UtcNow.Date.Year, DateTime.UtcNow.Date.Month, DateTime.UtcNow.Date.Day, 2, 0, 0, DateTimeKind.Utc);

       

        //public JournalPostModel(string requestId)
        //{
        //    if (!string.IsNullOrEmpty(requestId))
        //        requestId = requestId.Trim();
        //}

    }


    public enum TransactionCategory
    {
        BI,
        CI,
        SI
    }

    public static class JournalPostModelExtensions
    {
        public static JournalPostModel AddCreditEntry(this JournalPostModel model, Creditentry creditentry)
        {
            model.creditEntries.Add(creditentry);
            return model;
        }

        public static JournalPostModel AddDebitEntry(this JournalPostModel model, Debitentry debitentry)
        {
            model.debitEntries.Add(debitentry);
            return model;
        }

        public static void ValidateJournal(this JournalPostModel journalPost, AppUser user)
        {
            // Validate that all debit amounts are greater than 0
            var invalidDebitEntries = journalPost.debitEntries.Where(d => d.debitAmount <= 0).ToList();
            if (invalidDebitEntries.Any())
            {
                var invalidEntries = string.Join(", ", invalidDebitEntries.Select(d => $"Account: {d.debitAccountNumber}, Amount: {d.debitAmount}, Narration: {d.debitNarration}"));
                throw new ValidationException($"Debit amount must be greater than 0. Invalid entries: {invalidEntries}");
            }

            // Validate that all credit amounts are greater than 0
            var invalidCreditEntries = journalPost.creditEntries.Where(c => c.creditAmount <= 0).ToList();
            if (invalidCreditEntries.Any())
            {
                var invalidEntries = string.Join(", ", invalidCreditEntries.Select(c => $"Account: {c.creditAccountNumber}, Amount: {c.creditAmount}, Narration: {c.creditNarration}"));
                throw new ValidationException($"Credit amount must be greater than 0. Invalid entries: {invalidEntries}");
            }

            var totalCredits = journalPost.creditEntries.Sum(c => c.creditAmount);
            var totalDebits = journalPost.debitEntries.Sum(c => c.debitAmount);
            decimal tolerance = 0.000001m;

            if (Math.Abs(totalCredits - totalDebits) > tolerance)
            // if (totalCredits != totalDebits)
            {
                throw new ValidationException($"Total Debits {totalDebits} not equal to total credits {totalCredits}");
            }
            JournalDefaults(journalPost, user);

        }
        public static void ValidateJournalEod(this JournalPostModel journalPost, string branchCode)
        {
            // Validate that all debit amounts are greater than 0
            var invalidDebitEntries = journalPost.debitEntries.Where(d => d.debitAmount <= 0).ToList();
            if (invalidDebitEntries.Any())
            {
                var invalidEntries = string.Join(", ", invalidDebitEntries.Select(d => $"Account: {d.debitAccountNumber}, Amount: {d.debitAmount}, Narration: {d.debitNarration}"));
                throw new ValidationException($"Debit amount must be greater than 0. Invalid entries: {invalidEntries}");
            }

            // Validate that all credit amounts are greater than 0
            var invalidCreditEntries = journalPost.creditEntries.Where(c => c.creditAmount <= 0).ToList();
            if (invalidCreditEntries.Any())
            {
                var invalidEntries = string.Join(", ", invalidCreditEntries.Select(c => $"Account: {c.creditAccountNumber}, Amount: {c.creditAmount}, Narration: {c.creditNarration}"));
                throw new ValidationException($"Credit amount must be greater than 0. Invalid entries: {invalidEntries}");
            }

            var totalCredits = journalPost.creditEntries.Sum(c => c.creditAmount);
            var totalDebits = journalPost.debitEntries.Sum(c => c.debitAmount);
            decimal tolerance = 0.000001m;

            if (Math.Abs(totalCredits - totalDebits) > tolerance)
            // if (totalCredits != totalDebits)
            {
                throw new ValidationException($"Total Debits {totalDebits} not equal to total credits {totalCredits}");
            }
            JournalDefaultsforEod(journalPost, branchCode);

        }


        public static void JournalDefaults( JournalPostModel model, AppUser user)
        {
            model.approvedBy = user.UserId;
            model.postedBy = user.UserId;
            model.InitiatedBy = user.UserId;
            model.InitiatedByBranchCode = (string.IsNullOrEmpty(user.Branch)) ? Guid.Empty.ToString() : user.Branch;
            model.PostedByBranchCode = (string.IsNullOrEmpty(user.Branch)) ? Guid.Empty.ToString() : user.Branch;
            model.approvedBy = (string.IsNullOrEmpty(user.Branch)) ? Guid.Empty.ToString() : user.Branch;
            model.ApprovedByBranchCode = (string.IsNullOrEmpty(user.Branch)) ? Guid.Empty.ToString() : user.Branch;
        }
        public static void JournalDefaultsforEod(JournalPostModel model, string branchCode)
        {
            model.approvedBy = Environment.GetEnvironmentVariable(EnvNames.EodUser);
            model.postedBy = Environment.GetEnvironmentVariable(EnvNames.EodUser);
            model.InitiatedBy = Environment.GetEnvironmentVariable(EnvNames.EodUser);
            model.InitiatedByBranchCode = branchCode; 
            model.PostedByBranchCode = branchCode;
            model.approvedBy = Environment.GetEnvironmentVariable(EnvNames.EodUser);
            model.ApprovedByBranchCode = Guid.Empty.ToString();
            model.currencyCode = model.currencyCode;
            model.valueDate = model.valueDate;
            model.approvedDate = new DateTime(DateTime.UtcNow.Date.Year, DateTime.UtcNow.Date.Month, DateTime.UtcNow.Date.Day, 2, 0, 0, DateTimeKind.Utc);
            model.postedDate = new DateTime(DateTime.UtcNow.Date.Year, DateTime.UtcNow.Date.Month, DateTime.UtcNow.Date.Day, 2, 0, 0, DateTimeKind.Utc);
            model.InitiatedDate = new DateTime(DateTime.UtcNow.Date.Year, DateTime.UtcNow.Date.Month, DateTime.UtcNow.Date.Day, 2, 0, 0, DateTimeKind.Utc);

        }
    }

    public class Creditentry
    {
        public string creditAccountNumber { get; set; }
        [Range(0.01, double.MaxValue, ErrorMessage = "Credit amount must be greater than 0")]
        public decimal creditAmount { get; set; }
        public string creditNarration { get; set; }
    }

    public class Debitentry
    {
        public string debitAccountNumber { get; set; }
        [Range(0.01, double.MaxValue, ErrorMessage = "Debit amount must be greater than 0")]
        public decimal debitAmount { get; set; }
        public string debitNarration { get; set; }
    }

    public enum TransactionSource
    {
        OverTheCounter = 1,
        ThirdParty = 2
    }

    public enum TransactionSubSource
    {
        CashWithdrawal = 1,
        CashDeposit = 2,
        ChequeTransaction = 3,
        WithinBankTransfer = 4,
        OtherBankTransfer = 5,
        International = 6,
        BillPayment = 7,

        DEPOSITBOOKING = 47,
        DEPOSITINTERESTACCRUAL = 48,
        DEPOSITINTERESTPAID = 49,
        DEPOSITEARLYLIQUIDATION = 50,
        DEPOSITPARTLIQUIDATION = 51,
        DEPOSITLIQUIDATION = 52,
        CASAINTERESTACCRUAL = 53,
        CASAINTERESTCAPITALISATION = 54,
        PURCHASEOFSECURITIES = 55,
        SALEOFSECURITIES = 56,
        INVESTMENTLIQUIDATION = 57,
        PLACEMENT = 58,
        REVERSALS = 66,
        FX_TAKINGS = 71

    }

    


    //    const TransactionSubSourceEnum = {
    //  CASHWITHDRAWAL: 1,
    //  CASHDEPOSIT: 2,
    //  CHEQUETRANSACTION: 3,
    //  WITHINBANKTRANSFER: 4,
    //  OTHERBANKTRANSFER: 5,
    //  INTERNATIONAL: 6,
    //  BILLPAYMENT: 7,
    //  OUTWARDCHEQUE: 8,
    //  OWNACCOUNTTRANSFER: 9,
    //  INTERNATIONALBANKTRANSFER: 10,
    //  BULKTRANSFER: 11,
    //  ONUSCHEQUEDEPOSIT: 12,
    //  ONUSCHEQUEWITHDRAWAL: 13,
    //  CLEARINGCHEQUERETURNINWARD: 14,
    //  CLEARINGCHEQUEOUTWARDCHEQUES: 15,
    //  MANAGERSCHEQUEISSUANCEFEE: 16,
    //  MANAGERSCHEQUEDEPOSIT: 17,
    //  SAMECURRENCYJOURNALPOSTING: 18,
    //  CROSSCURRENCYJOURNALPOSTING: 19,
    //  BULKJOURNALPOSTING: 20,
    //  OTCCASHDEPOSIT: 21,
    //  OTCCASHWITHDRAWAL: 22,
    //  OTCCURRENCYSWAP: 23,
    //  ATMCASHWITHDRAWAL: 24,
    //  ATMCASHDEPOSIT: 25,
    //  POSCASHWITHDRAWAL: 26,
    //  POSCASHDEPOSIT: 27,
    //  BILLPAYMENTS: 28,
    //  POSPAYMENTS: 29,
    //  ONLINECARDBASEDPAYMENTS: 30,
    //  LOANDISBURSEMENTS: 31,
    //  LOANPRINCIPALREPAYMENTS: 32,
    //  LOANINTERESTACCRUAL: 33,
    //  LOANINTERESTREPAYMENT: 34,
    //  PENALINTERESTACCRUAL: 35,
    //  PENALINTERESTREPAYMENT: 36,
    //  LOANPREPAYMENT: 37,
    //  FULLANDFINAL: 38,
    //  LOANWRITEOFF: 39,
    //  LOANRESTRUCTURING: 40,
    //  OVERDRAFTAVAILMENT: 41,
    //  OVERDRAFTPRINCIPALREPAYMENTS: 42,
    //  OVERDRAFTINTERESTACCRUALS: 43,
    //  OVERDRAFTINTERESTREPAYMENT: 44,
    //  OVERDRAFTPENALINTERESTACCRUAL: 45,
    //  OVERDRAFTPENALINTERESTREPAYMENT: 46,
    //  DEPOSITBOOKING: 47,
    //  DEPOSITINTERESTACCRUAL: 48,
    //  DEPOSITINTERESTPAID: 49,
    //  DEPOSITEARLYLIQUIDATION: 50,
    //  DEPOSITPARTLIQUIDATION: 51,
    //  DEPOSITLIQUIDATION: 52,
    //  CASAINTERESTACCRUAL: 53,
    //  CASAINTERESTCAPITALISATION: 54,
    //  PURCHASEOFSECURITIES: 55,
    //  SALEOFSECURITIES: 56,
    //  INVESTMENTLIQUIDATION: 57,
    //  PLACEMENT: 58,
    //  TAKINGS: 59,
    //  TRANSACTIONCHARGES: 60,
    //  TRANSACTIONTAXES: 61,
    //  DIRECTDEBITS: 62,
    //  RECURRINGTRANSACTIONS: 63,
    //  ACCOUNTSWEEPS: 64,
    //  CORRECTIONENTRIES: 65,
    //  REVERSALS: 66,
    //};

}
