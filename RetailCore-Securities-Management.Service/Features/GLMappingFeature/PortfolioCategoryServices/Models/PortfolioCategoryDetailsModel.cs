using RetailCore_Securities_Management.Domain.Common;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices.Models
{
   public class PortfolioCategoryDetailsModel
    {
        public Guid Id { get; set; }
        public Portfolio_Type_Category Category { get; set; }
        public Security_Category Sub_Category { get; set; }

        public string FaceValueAccount { get; set; }
        public string FaceValueAccountName { get; set; }
        public string CouponRecievableAccount { get; set; }
        public string CouponRecievableAccountName { get; set; }
        public string Discount_PremiumAccount { get; set; }
        public string Discount_PremiumAccountName { get; set; }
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

        public string ShortSaleHoldingAccount { get; set; }
        public string ShortSaleHoldingAccountName { get; set; }
        public string ShortSaleFaceValueAccount { get; set; }      // SEC-284: short face value GL (optional)
        public string ShortSaleFaceValueAccountName { get; set; }
        public string InterestExpenseAccount { get; set; }
        public string InterestExpenseAccountName { get; set; }
        public string AccruedInterestPayableAccount { get; set; }
        public string AccruedInterestPayableAccountName { get; set; }
        public string PremiumAccount { get; set; }
        public string PremiumAccountName { get; set; }
    }
}
