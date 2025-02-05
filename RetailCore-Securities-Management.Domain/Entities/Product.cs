using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Entities
{
    public class Product:BaseEntity
    {
        public string Issuer { get; set; }
        public string ProductName { get; set; }
        public string InstrumentName { get; set; }
        public string ISIN { get; set; }

        public string BloombergRefNo { get; set; }
        public string Description { get; set; }
        public string Currency { get; set; }
        public DateTime IssueDate { get; set; }
        public DateTime MaturityDate { get; set; }       
        public DateTime FirstSettlementDate { get; set; }   
        

        #region specific to interest bearing
        public decimal? CouponRate { get; set; }
        public CouponFrequency? CouponFrequency { get; set; }
        public DateTime? FirstCouponDate { get; set; }
        public DateTime? NextCouponDate { get; set; }
        public decimal? WithouholdingTax { get; set; }

        #endregion
    }

    public enum CouponFrequency
    {
        Daily,
    }

    public enum    CountBasis
    {
        [Description("Actual/Actual")]  
        Actual_Actual = 0,

        [Description("Actual/365")]
        Actual_365 = 1,

        [Description("Actual/365")]
        A360_360 = 2,

        [Description("Actual/360")]
        Actual_360 = 3,


    }

    public enum ProductType
    {
        [Description("Interest Bearing")]
        InterestBearing = 0,
        [Description("Non Interest Bearing")]
        NonInterestBearing = 1
    }
}
