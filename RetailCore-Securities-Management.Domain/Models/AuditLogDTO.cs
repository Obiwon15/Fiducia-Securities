using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using RetailCore_Securities_Management.Domain.Entities;

namespace RetailCore_Securities_Management.Domain.Models
{
    public class AuditLogDTO
    {
        public string productId { get; set; }
        public string productType { get; set; }
        public string productName { get; set; }
        public string reasonForFailure { get; set; }
        public string otherInformation { get; set; }
        public string authorizationDetails { get; set; }
        public string ledgerId { get; set; }
        public string ledgerName { get; set; }
        public string ledgerType { get; set; }
        public string ledgerClass { get; set; }
        public string customerId { get; set; }
        public string customerType { get; set; }
        public string customerName { get; set; }
        public string journalEntryInformation { get; set; }
        public string transactionValue { get; set; }
        public string exchangeRate { get; set; }
        public string debitAccounts { get; set; }
        public string creditAccounts { get; set; }
        public string chargeCode { get; set; }
        public string chargeName { get; set; }
        public string taxCode { get; set; }
        public string taxName { get; set; }
        public string recordId { get; set; }
        public string recordName { get; set; }
        public string transactionEntryInformation { get; set; }
        public string customerMandateView { get; set; }
        public string modifiedParameter { get; set; }
        public string periodCode { get; set; }
        public string currencyCode { get; set; }
        public string auditModuleAccessed { get; set; }
        public string investmentEntryInformation { get; set; }
        public string investmentProduct { get; set; }
        public string investmentAmount { get; set; }
        public string debitAccountLedger { get; set; }
        public string creditAccountLedger { get; set; }
        public string loanEntryInformation { get; set; }
        public string loanProduct { get; set; }
        public string loanAmount { get; set; }
        public string eocRunInformation { get; set; }
        public string eocRunLog { get; set; }
        public LogData eodLog { get; set; }
        public SecurityAmortization SecurityAmortization { get; set; }

    }
}
