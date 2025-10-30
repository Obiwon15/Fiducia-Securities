//using Ganss.Excel;
using LinqToExcel.Attributes;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace RetailCore_Securities_Management.Service.Features.BookingFeature.Models
{
    public class TPSImportModel
    {
        [ExcelColumn("S/N")]
        public string SerialNumber { get; set; } = "0";

        [ExcelColumn("Security Code")]
        public string SecurityCode { get; set; }

        [ExcelColumn("Buy CounterParty")]
        public string BuyCounterParty { get; set; }
        [ExcelColumn("Sell CounterParty")]
        public string SellCounterParty { get; set; }

        [ExcelColumn("Customer Portfolio/ID")]
        public string CustomerPortfolioCode { get; set; }

        [ExcelColumn("Trade Date")]
        public DateOnly TradeDate { get; set; }

        [ExcelColumn("Value Date")]
        public DateOnly ValueDate { get; set; }

        [ExcelColumn("Face Value")]
        public decimal FaceValue { get; set; }

        [ExcelColumn("Buy Price")]
        public decimal? BuyPrice { get; set; }

        [ExcelColumn("Sell Price")]
        public decimal? SellPrice { get; set; }
        [ExcelColumn("Buy Discount Rate")]
        public decimal? BuyDiscountRate { get; set; } = 0;
        [ExcelColumn("Sell Discount Rate")]
        public decimal? SellDiscountRate { get; set; } = 0;

        [ExcelColumn("Tenor")]
        public int Tenor { get; set; }
        public string CustomerAccount { get; set; }
        public bool IsDraft { get; set; }

        [ExcelColumn("Commission Rate")]
        public decimal? CommissionRate { get; set; } = 0;

        [ExcelColumn("Apply Commission")]
        public string ApplyCommission { get; set; }

        [ExcelColumn("Apply FMDQ Charge")]
        public string ApplyFmdqCharge { get; set; }

        [ExcelColumn("Apply SEC & FMDQ Charge")]
        public string ApplySECAndFmdqCharge { get; set; }

        //public bool ApplyCommission => ApplyCommissionRaw?.Trim().ToUpper() == "Y";

        //public bool ApplyFmdqCharge => ApplyFmdqChargeRaw?.Trim().ToUpper() == "Y";

        //public bool ApplySECAndFmdqCharge => ApplySECAndFmdqChargeRaw?.Trim().ToUpper() == "Y";

    }

    public class TPSImportResponseModel : TPSImportModel
    {
        public decimal? NetSettlement { get; set; }
        public decimal? BuyConsideration { get; set; }
        public decimal? SellConsideration { get; set; }
        public decimal? Commission { get; set; }
        public decimal? FMDQCharge { get; set; } 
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
        public decimal? SecAndFmdqCharge { get; set; }
        public Guid Commsission { get; set; }
        public decimal? BuyYield { get; set; }
        public decimal? SellYield { get; set; }

        public bool Status { get; set; } = true;
        public List<string> Errors { get; set; } = new();
        public Guid Id { get; set; } = Guid.NewGuid();

    }

    public class TPSTradeImportValidationSummary
    {
        public int Total { get; set; }
        public int Successful { get; set; }
        public int Failed { get; set; }
        public List<TPSImportResponseModel> Results { get; set; }
    }


    public class TPSImportExcelModel
    {
        [Column("S/N")]
        public string SerialNumber { get; set; }

        [Column("Security Code")]
        public string SecurityCode { get; set; }

        [Column("Buy CounterParty")]
        public string BuyCounterParty { get; set; }

        [Column("Sell CounterParty")]
        public string SellCounterParty { get; set; }

        [Column("Customer Portfolio/ID")]
        public string CustomerPortfolioCode { get; set; }

        [Column("Customer Account")]
        public string CustomerAccount { get; set; }

        [Column("Trade Date")]
        public DateOnly TradeDate { get; set; }

        [Column("Value Date")]
        public DateOnly ValueDate { get; set; }

        [Column("Face Value")]
        public decimal FaceValue { get; set; }

        [Column("Buy Price")]
        public decimal? BuyPrice { get; set; }

        [Column("Sell Price")]
        public decimal? SellPrice { get; set; }

        [Column("Buy Discount Rate")]
        public decimal? BuyDiscountRate { get; set; }

        [Column("Sell Discount Rate")]
        public decimal? SellDiscountRate { get; set; }

        [Column("Tenor")]
        public int Tenor { get; set; }

        [Column("Commission Rate")]
        public decimal? CommissionRate { get; set; }

        // ✅ These will appear in Excel as "Y" or "N"
        [Column("Apply Commission")]
        public string ApplyCommission { get; set; }

        [Column("Apply SEC & FMDQ Charge")]
        public string ApplySECAndFmdqCharge { get; set; }

        [Column("Apply FMDQ Charge")]
        public string ApplyFmdqCharge { get; set; }

        //// ✅ These are used in code, not exported to Excel
        //public bool ApplyCommission => ApplyCommissionRaw?.Trim().ToUpper() == "Y";
        //public bool ApplySECAndFmdqCharge => ApplySECAndFmdqChargeRaw?.Trim().ToUpper() == "Y";
        //public bool ApplyFmdqCharge => ApplyFmdqChargeRaw?.Trim().ToUpper() == "Y";
    }
}


