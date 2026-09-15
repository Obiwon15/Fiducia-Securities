using RetailCore_Securities_Management.Domain.Common;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Entities
{
    public class CustomerPortfolio : BaseEntity
    {
        public string FirstName { get; set; }
        public string LastName { get; set; }
        public string OtherName { get; set; }
        public string CustomerId { get; set; }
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
        public Guid RequestId { get; set; }
        public string AccountId { get; set; }
        public string SubName { get; set; }
        public string SubDescription { get; set; }
        public string Currency { get; set; }
        public decimal Amount { get; set; }
        public bool IsSubAccount { get; set; }
        public Guid SubAccountId { get; set; }
        public string PortfolioCode { get; set; }
        public string CustomerNumber { get; set; }
    }

    public class SubAccount: BaseEntity
    {
        public string Name { get; set; }
        public string Description { get; set; }
        public Guid? CustomerPortfolioId { get; set; }
        public Guid RequestId { get; set; }
        //public RequestStatus Status { get; set; }
        public string Currency { get; set; }
        public decimal Amount { get; set; }
        /// <summary>
        /// The CASA account number selected during sub-account creation.
        /// Used as the default debit/credit account for all trade executions under this sub-account.
        /// </summary>
        public string AccountNumber { get; set; }
    }

}
