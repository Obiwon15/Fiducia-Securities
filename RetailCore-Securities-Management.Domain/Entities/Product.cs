using System.ComponentModel;

namespace RetailCore_Securities_Management.Domain.Entities
{
    public class Product : BaseEntity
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

        public ProductType ProductType { get; set; }
        public ProductState State { get; set; }
        public Guid? ProductRequestId { get; set; }

        public bool RecentlyUpdated { get; set; }
        public string RecentlyUpdatedMeta { get; set; }

        public  CountBasis CountBasis { get; set; }
    }

    public enum CouponFrequency
    {
        Daily = 0,
        Weekly=1,
        Monthly=2,
        Quaterly=3,
        ByAnnually=4



    }

    public enum CountBasis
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

    public enum ProductState
    {
        Pending = 0,
        Inactive = 1,
        Active = 2
    }
}
