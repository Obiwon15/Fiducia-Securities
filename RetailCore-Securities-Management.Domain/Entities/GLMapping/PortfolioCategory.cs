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
        public Portfolio_Type_Sub_Category Sub_Category { get; set; }

        public string FaceValueAccount { get; set; }
        public string CouponRecievableAccount { get; set; }
        public string Discount_PremiumAccount { get; set; }
        public string PorLAccount { get; set; }
        public string NewInvestmentAccount { get; set; }
        public string Mtm_Adjustment_Account { get; set; }
        public string CBN_NostroAccount { get; set; }


        //fvoci
        public string ReserveAccount { get; set; }

        public Guid PortfolioRequestId { get; set; }

        public ProductState State { get; set; }
        public bool RecentlyUpdated { get; set; }
        public string RecentlyUpdatedMeta { get; set; }
    }
}
