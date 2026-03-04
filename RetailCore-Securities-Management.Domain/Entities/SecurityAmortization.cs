using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using RetailCore_Securities_Management.Domain.Common;

namespace RetailCore_Securities_Management.Domain.Entities
{
    public class SecurityAmortization
    {
        public Guid Id { get; set; } 
        public string SecurityName { get; set; } // Products (SecurityName)
        public string SecurityCode { get; set; } // Products (SecurityCode)
        public decimal InitialFaceValue { get; set; } // (SecurityTransactions First FaceValue for a SecurityName)
        public decimal FaceValue { get; set; } // (SecurityTransactions Last FaceValue for a SecurityName)
        public decimal InitialPrice { get; set; } // (SecurityBookings First Price for a SecurityName)
        public decimal PurchasePriceOrInitailCarryingValue { get; set; } // (SecurityTransactions Last Price for a SecurityName)
        public decimal InitialPremiumOrDiscountAmount { get; set; } // (SecurityTransactions fisrt Discount_Premium for a SecurityName)
        public decimal PremiumOrDiscountAmount { get; set; } // (SecurityTransactions last Discount_Premium for a SecurityName)
        public decimal CouponRate { get; set; }
        public int CouponFrequency { get; set; }
        public string Currency { get; set; }
        public DateTime ValueDate { get; set; }
        public DateTime MaturityDate { get; set; }
        public DateTime FirstSettlementDate { get; set; }
        public DateTime LastAmortizationDate { get; set; } // Last Time Amortization is ran. Last EOC Date
        public decimal CurrentCarryingValue { get; set; } // Last consideration value
        public Portfolio_Type_Category Portfolio_Type_Category { get; set; }
        //public string SecurityAssetGl { get; set; } // NGN1LPL06A255 // to be added as env credit
        //public string InterestIncomeGl { get; set; } // PROD1NGNGT3XA126104A255  // to be addede as env debit
        public DateTime CreatedAt { get; set; }

        // HTM GL Accounts from PortfolioCategory (populated by stored procedure or service)
        public string PremiumAccount { get; set; }
        public string DiscountPremiumAccount { get; set; }
        public string InterestIncomeAccount { get; set; }
        public string PorLAccount { get; set; }
    }
}
