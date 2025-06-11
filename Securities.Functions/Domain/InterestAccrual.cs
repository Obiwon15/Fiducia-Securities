using System;

namespace Securities.Functions.Domain
{
    public class InterestAccrual
    {
        public Guid Id { get; set; }
        public string SecurityCode { get; set; }
        public DateOnly AccrualDate { get; set; }
        public decimal DailyAccrualAmount { get; set; }
        public decimal CumulativeAccruedInterest { get; set; }
        public decimal FaceValue { get; set; }
        public decimal CouponRate { get; set; }
        public DateOnly NextCouponDate { get; set; }
        public DateOnly MaturityDate { get; set; }
        public string Portfolio { get; set; }
        public string TransactionReference { get; set; }
        public string DayCountBasis { get; set; }
        public string Currency { get; set; }
        public Portfolio_Type_Category PortfolioTypeCategory { get; set; }
        public bool IsActive { get; set; }
    }

    public class SecurityInstrument
    {
        public Guid Id { get; set; }
        public string SecurityCode { get; set; }
        public string SecurityName { get; set; }
        public string Issuer { get; set; }
        public decimal FaceValue { get; set; }
        public decimal CouponRate { get; set; }
        public DateOnly IssueDate { get; set; }
        public DateOnly MaturityDate { get; set; }
        public DateOnly FirstSettlementDate { get; set; }
        public int CouponInterval { get; set; }
        public string DayCountBasis { get; set; }
        public string Currency { get; set; }
        public decimal? WithholdingTaxRate { get; set; }
        public DateOnly? LastCouponDate { get; set; }
        public DateOnly NextCouponDate { get; set; }
        public decimal CurrentAccruedInterest { get; set; }
        public string Portfolio { get; set; }
        public Portfolio_Type_Category PortfolioTypeCategory { get; set; }
        public Security_Category SecurityType { get; set; }
        public ProductType ProductType { get; set; }
        public bool IsActive => IssueDate <= DateOnly.FromDateTime(DateTime.Now) && 
                              MaturityDate > DateOnly.FromDateTime(DateTime.Now);
    }

    public enum Portfolio_Type_Category
    {
        FVPL = 0,
        FVOCI = 1,
        Amortized_Cost = 2
    }

    public enum ProductType
    {
        InterestBearing = 0,
        NonInterestBearing = 1
    }

    public enum Security_Category
    {
        NIGTB = 0,
        FGN_Bonds = 1,
        Euro_Bonds = 2,
        FGN_Euro_Bonds = 3,
        Corporate_Euro_Bond = 4,
        Corporate_Bond = 5,
        State_Bond = 6,
        Other_Bond = 7,
        Prommisory_Bond = 8,
        NGOMOB = 9,
        NIGPN = 10,
        CP = 11,
        NGSPEB = 12
    }
}