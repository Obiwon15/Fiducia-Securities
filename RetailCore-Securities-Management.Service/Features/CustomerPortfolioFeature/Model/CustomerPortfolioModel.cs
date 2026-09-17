using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature.Model
{
    public class CustomerPortfolioModel
    {
        public Guid Id { get; set; }
        public string FirstName { get; set; }
        public string LastName { get; set; }
        public string OtherName { get; set; }
        public string CustomerId { get; set; }
        public string CustomerNumber { get; set; }
        public string CustomerType { get; set; }
        public string CustomerBVN { get; set; }
        public string PhoneNumber { get; set; }
        public string KYCStatus { get; set; }
        public string Signature { get; set; }

        //Account Details
        public string CurrentBalance { get; set; }
        public string AccountName { get; set; }
        public string AccountNumber { get; set; }
        public string Status { get; set; }
        public bool IsDraft { get; set; }
        public Guid? RequestId { get; set; }
        public string AccountId { get; set; }
        public string SubName { get; set; }
        public string SubDescription { get; set; }
        public string Currency { get; set; }
        public decimal Amount { get; set; }
        public bool IsSubAccount { get; set; }
        public Guid SubAccountId { get; set; }
    }

    public class AddSubAccountModel
    {
        [Required(ErrorMessage = "Customer Portfolio is required")]
        public Guid CustomerPortfolioId { get; set; }

        [Required(ErrorMessage = "Sub-account name is required")]
        public string Name { get; set; }

        public string Description { get; set; }

        /// <summary>
        /// CASA account number selected from the drop-down during sub-account creation.
        /// Populated by querying the Account Enquiry Service for all accounts linked to the
        /// parent portfolio's Customer ID. Becomes the default debit/credit trade posting
        /// target once the sub-account request is approved.
        /// </summary>
        [Required(ErrorMessage = "Account Number is required")]
        public string AccountNumber { get; set; }

        public string Currency { get; set; }
        public decimal Amount { get; set; }
        public Guid? RequestId { get; set; }
    }

    public class SubAccountStatistics
    {
        public decimal TotalPortfolioHolding { get; set; }
        public int Approved { get; set; }
        public int InReview { get; set; }
        public int InIssue { get; set; }
    }

    /// <summary>
    /// Composed payload for the Customer Portfolio detail page: customer header, aggregate
    /// holdings total, and a paginated/searchable Customer Sub Accounts table in one response.
    /// </summary>
    public class CustomerPortfolioOverviewResponse
    {
        public Guid Id { get; set; }
        public string CustomerName { get; set; }
        public string CustomerId { get; set; }
        public string DefaultAccountNumber { get; set; }
        /// <summary>
        /// Sum of Amount across the customer's approved sub-accounts. This is a running face-value
        /// balance, not a market-valued NAV — see SubAccount.Amount for how it is maintained.
        /// </summary>
        public decimal TotalPortfolioHoldings { get; set; }
        public List<CustomerSubAccountRow> SubAccounts { get; set; } = new();
        public int TotalSubAccountCount { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
    }

    public class CustomerSubAccountRow
    {
        public Guid Id { get; set; }
        public string SubPortfolioName { get; set; }
        public string DefaultAccountNumber { get; set; }
        /// <summary>SubAccount.Amount — a running face-value balance, not a market-valued NAV.</summary>
        public decimal TotalHoldings { get; set; }
    }

    /// <summary>Flat CSV row for the "Download NAV Report" export — one row per sub-account.</summary>
    public class NavReportCsvRow
    {
        public string CustomerName { get; set; }
        public string CustomerId { get; set; }
        public string SubPortfolioName { get; set; }
        public string AccountNumber { get; set; }
        public decimal TotalHoldings { get; set; }
        public string Currency { get; set; }
    }
}
