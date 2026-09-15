using RetailCore_Securities_Management.Domain.Common;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Entities.GLMapping
{
    public class PortfolioCategory:BaseEntity
    {
        public Portfolio_Type_Category Category { get; set; }
        public Security_Category Sub_Category { get; set; }

        public string FaceValueAccount { get; set; }
        public string FaceValueAccountName { get; set; }
        public string CouponRecievableAccount { get; set; }
        public string CouponRecievableAccountName { get; set; }
        public string Discount_PremiumAccount { get; set; }
        public string Discount_PremiumAccountName { get; set; }
        //Profit or Loss Account
        public string PorLAccount { get; set; }
        public string PorLAccountName { get; set; }
        public string NewInvestmentAccount { get; set; }
        public string NewInvestmentAccountName { get; set; }
        public string Mtm_Adjustment_Account { get; set; }
        public string Mtm_Adjustment_AccountName { get; set; }
        public string CBN_NostroAccount { get; set; }
        public string CBN_NostroAccountName { get; set; }


        //fvoci
        public string ReserveAccount { get; set; }
        public string ReserveAccountName { get; set; }

        // Third Party Settlement GL Mapping
        public string InterestBearingNetSettlementAccount { get; set; }
        public string InterestBearingNetSettlementAccountName { get; set; }
        public string DiscountNetSettlementAccount { get; set; }
        public string DiscountNetSettlementAccountName { get; set; }
        // Third Party Solo Trade GL Mapping
        public string InterestBearingConsiderationAccount { get; set; }
        public string InterestBearingConsiderationAccountName { get; set; }
        public string DiscountConsiderationAccount { get; set; }
        public string DiscountConsiderationAccountName { get; set; }

        public Guid PortfolioRequestId { get; set; }

        public ProductState State { get; set; }
        public bool RecentlyUpdated { get; set; }
        public string RecentlyUpdatedMeta { get; set; }

        /// <summary>
        /// Short Sale Holding/Suspense Account
        /// Per Dome Doc: "Credit Short Sale Gain (temporary holding)"
        /// </summary>
        public string ShortSaleHoldingAccount { get; set; }
        public string ShortSaleHoldingAccountName { get; set; }
        // SEC-284: dedicated Short Sale Face Value GL — a short's face value posts here (Cr on creation,
        // Dr on cover), separate from the long NewInvestmentAccount. Optional; the accounting falls back
        // to NewInvestmentAccount when unset, so existing GL mappings keep working until it's configured.
        public string ShortSaleFaceValueAccount { get; set; }
        public string ShortSaleFaceValueAccountName { get; set; }

        /// <summary>
        /// Interest Expense Account for Short Sales
        /// Per Dome Doc: "Debit Interest Expense"
        /// </summary>
        public string InterestExpenseAccount { get; set; }
        public string InterestExpenseAccountName { get; set; }

        /// <summary>
        /// Accrued Interest Payable Account for Short Sales
        /// Per Dome Doc: "Credit Accrued Interest Payable"
        /// </summary>
        public string AccruedInterestPayableAccount { get; set; }
        public string AccruedInterestPayableAccountName { get; set; }
        public string PremiumAccount { get; set; }
        public string PremiumAccountName { get; set; }

        /// <summary>
        /// Interest Income Account for HTM (Amortised Cost)
        /// Per HTM Spec: EIR-based interest income is credited here during daily accrual.
        /// Journal: DR Accrued Interest Receivable, CR Interest Income (EIR-based)
        /// </summary>
        public string InterestIncomeAccount { get; set; }
        public string InterestIncomeAccountName { get; set; }

        #region Treasury Bill
        // FVPL
        public string TbillsHFTAlc { get; set; }
        #endregion

        /// <summary>
        /// Trading Securities Liability account for FVPL short position EOD valuation.
        /// Per spec §8.2: short position MTM entries debit/credit this account instead of
        /// the investment asset account used for long positions.
        /// Populated by operations once the GL account is set up in core banking.
        /// </summary>
        public string TradingSecuritiesLiabilityAccount { get; set; }
        public string TradingSecuritiesLiabilityAccountName { get; set; }
    }
}
