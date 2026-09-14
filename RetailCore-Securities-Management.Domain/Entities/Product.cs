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
        //Start point of coupon calendar
        public DateOnly IssueDate { get; set; }
        public DateOnly MaturityDate { get; set; }
        //First Settlement Date
        public DateOnly FirstSettlementDate { get; set; }

        public string Depository { get; set; }

        #region specific to interest bearing
        //Coupon Rate= Annual interest rate (e.g., 10% = 0.10)
        public decimal? CouponRate { get; set; }
        //Coupon Interval(CouponInterval)
        public SecurityPurchaseIntervals? CouponFrequency { get; set; }
        //Based on system-generated coupon calendar from Issue Date using frequency
        public DateOnly? LastCouponDate { get; set; }
        //Next entry in the same coupon calendar
        public DateOnly? NextCouponDate { get; set; }
        public decimal? WithouholdingTax { get; set; }

        #endregion

        public ProductType ProductType { get; set; }
        public ProductState State { get; set; }
        public Guid? ProductRequestId { get; set; }

        public bool RecentlyUpdated { get; set; }
        public string RecentlyUpdatedMeta { get; set; }
        //(Day Count Basis)Depends on security’s method (360, 365, or actual days in year)
        public CountBasis CountBasis { get; set; }

        //public string InterestAccount { get; set; }
        //public string ExpenseAccount { get; set; }
        public string SecurityName { get; set; }
        public string SecurityCode { get; set; }
        //The nominal amount of the bond/security
        //public decimal CurrentAccruedInterest { get; set; }
        public Guid SecAndFmdqCharge { get; set; }
        public Guid Commsission { get; set; }
        public Guid? FmdqCharge { get; set; }
        public Guid? CustodyCharge { get; set; }
    }

    public enum CountBasis
    {
        [Description("Actual/Actual")]
        Actual_Actual = 0,

        [Description("Actual/365")]
        Actual_365 = 1,

        [Description("30/360")]
        Thirty_360 = 2, // a.k.a. A360/360 or Bond Basis

        [Description("Actual/360")]
        Actual_360 = 3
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

    public class ProductCommissionAndFMDQChareges
    {
        public string LedgerCode { get; set; }
        public decimal Charge { get; set; }
    }
}
