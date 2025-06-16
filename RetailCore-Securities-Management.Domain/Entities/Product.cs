using RetailCore_Securities_Management.Domain.Common;
using System.ComponentModel;

namespace RetailCore_Securities_Management.Domain.Entities
{
    public class Product : BaseEntity
    {
        public string Issuer { get; set; }
        public string ProductName { get; set; }
        public string InstrumentName { get; set; }

        //TODO: Rename to instrument type
        public Security_Category? InterestBearingInstrumentType { get; set; }
        public string ISIN { get; set; }

        public string BloombergRefNo { get; set; }
        public string Description { get; set; }
        public string Currency { get; set; }
        public DateOnly IssueDate { get; set; }
        public DateOnly MaturityDate { get; set; }
        public DateOnly FirstSettlementDate { get; set; }


        #region specific to interest bearing
        public decimal? CouponRate { get; set; }
        public SecurityPurchaseIntervals? CouponFrequency { get; set; }
        public DateOnly? LastCouponDate { get; set; }
        public DateOnly? NextCouponDate { get; set; }
        public decimal? WithouholdingTax { get; set; }

        #endregion

        public ProductType ProductType { get; set; }
        public ProductState State { get; set; }
        public Guid? ProductRequestId { get; set; }

        public bool RecentlyUpdated { get; set; }
        public string RecentlyUpdatedMeta { get; set; }

        public  CountBasis CountBasis { get; set; }

        public string SecurityName { get; set; }
        public string SecurityCode { get; set; }
        //newly added
        public decimal FaceValue { get; set; }
        public int CouponInterval { get; set; }
        public string DayCountBasis { get; set; }
    }

    //public enum CouponFrequency
    //{
    //    Daily = 0,
    //    Weekly=1,
    //    Monthly=2,
    //    Quaterly=3,
    //    ByAnnually=4
    //}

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

 

    public enum DiscountInstrubmentType
    {
        NGOMOB=0,
        NIGTB=1,
        NIGPN=2,
        CP=3,
        NGSPEG
    }

    //public enum InterestBearingInstrumentType
    //{
    //    FGN_BOND=0,
    //    FGN_EURO_BOND=1,
    //    EURO_BOND=2,
    //    STATE_BOND=3,
    //    PROMISSORY_BOND=4,
    //    CORP_BOND=5,
    //    CORP_EURO_BOND=6,
    //}
}
