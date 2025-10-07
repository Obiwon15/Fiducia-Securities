using Ganss.Excel;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;

namespace RetailCore_Securities_Management.Service.Features.BookingFeature.Models
{
    public class SoloTradeTemplateModel
    {
        [Column("Trade Date")]
        public DateOnly TradeDate { get; set; }

        [Column("Value Date")]
        public DateOnly ValueDate { get; set; }

        [Column("Face Value")]
        public decimal FaceValue { get; set; }

        [Column("Price")]
        public decimal Price { get; set; }

        [Column("Consideration")]
        public decimal Consideration { get; set; }

        [Column("Commission")]
        public decimal Commission { get; set; }

        [Column("FMDQ Charge")]
        public decimal FMDQCharge { get; set; }

        [Column("Yield")]
        public decimal? Yield { get; set; }

        [Column("Discount Rate")]
        public decimal? DiscountRate { get; set; }

        [Column("Security Code")]
        public string SecurityCode { get; set; }

        [Column("Trade Direction")]
        public TradeDirection TradeDirection { get; set; }

        [Column("Counter Party")]
        public string CounterParty { get; set; }

        [Column("Customer Portfolio Code")]
        public string CustomerPortfolioCode { get; set; }

        [Column("Depository")]
        public string Depository { get; set; }

        [Column("Customer Account")]
        public string CustomerAccount  { get; set; }
    }

    public class SoloTradeImportModel
    {

        [Column("Trade Date")]
        public DateOnly TradeDate { get; set; }

        [Column("Value Date")]
        public DateOnly ValueDate { get; set; }

        [Column("Face Value")]
        public decimal FaceValue { get; set; }

        [Column("Price")]
        public decimal Price { get; set; }

        [Column("Consideration")]
        public decimal Consideration { get; set; }

        [Column("Commission")]
        public decimal Commission { get; set; }

        [Column("FMDQ Charge")]
        public decimal FMDQCharge { get; set; }

        [Column("Yield")]
        public decimal? Yield { get; set; }

        [Column("Discount Rate")]
        public decimal? DiscountRate { get; set; }

        public ProductType ProductType { get; set; }

        [Column("Security Code")]
        public string SecurityCode { get; set; }

        [Column("Trade Direction")]
        public TradeDirection TradeDirection { get; set; }

        [Column("Counter Party")]
        public string CounterParty { get; set; }

        [Column("Customer Portfolio Code")]
        public string CustomerPortfolioCode { get; set; }

        [Column("Depository")]
        public string Depository { get; set; }

        [Column("Customer Account")]
        public string CustomerAccountNo { get; set; }

        public bool IsDraft { get; set; } = false;
       

    }

    public class ProductDetailsModel
    {
        public Guid Id { get; set; }
        public string SecurityName { get; set; }
        public string SecurityCode { get; set; }
        public string Issuer { get; set; }
        public string ProductName { get; set; }
        public string InstrumentName { get; set; }
        public string ISIN { get; set; }
        public string BloombergRefNo { get; set; }
        public string Description { get; set; }
        public string Currency { get; set; }
        public DateOnly IssueDate { get; set; }
        public DateOnly MaturityDate { get; set; }
        public DateOnly FirstSettlementDate { get; set; }
        public decimal? CouponRate { get; set; }
        public SecurityPurchaseIntervals? CouponFrequency { get; set; }
        public DateOnly? LastCouponDate { get; set; }
        public DateOnly? NextCouponDate { get; set; }
        public decimal? WithouholdingTax { get; set; }
        public ProductType ProductType { get; set; }
        public ProductState State { get; set; }
        public CountBasis CountBasis { get; set; }
        public Security_Category? InterestBearingInstrumentType { get; set; }
        public string CustomerAccount { get; set; }
    }

    public class SoloTradeImportResponseModel
    {
        public bool Status { get; set; } = true;
        public List<string> Errors { get; set; } = new();
        public Guid Id { get; set; } = Guid.NewGuid();
        public string SecurityCode { get; set; }
        public TradeDirection TradeDirection { get; set; }
        public string CounterParty { get; set; }
        public string CounterPartyId { get; set; }
        public string CustomerPortfolioCode { get; set; }
        public DateOnly TradeDate { get; set; }
        public DateOnly ValueDate { get; set; }
        public string Depository { get; set; }
        public decimal FaceValue { get; set; }
        public decimal Price { get; set; }
        public decimal Consideration { get; set; }
        public decimal Commission { get; set; }
        public decimal FMDQCharge { get; set; }
        public decimal? Yield { get; set; }
        public decimal? DiscountRate { get; set; }
        public string CustomerAccount { get; set; }
        public ProductDetailsModel ProductDetails { get; set; }
    }
    public class SoloTradeImportValidationSummary
    {
        public int Total { get; set; }
        public int Successful { get; set; }
        public int Failed { get; set; }
        public List<SoloTradeImportResponseModel> Results { get; set; }
    }

    public class BulkSoloTradeImportModel
    {

        [Column("Trade Date")]
        public DateOnly TradeDate { get; set; }

        [Column("Value Date")]
        public DateOnly ValueDate { get; set; }

        [Column("Face Value")]
        public decimal FaceValue { get; set; }

        [Column("Price")]
        public decimal Price { get; set; }

        [Column("Discount Rate")]
        public decimal? DiscountRate { get; set; }

        public ProductType ProductType { get; set; }

        [Column("Security Code")]
        public string SecurityCode { get; set; }

        [Column("Trade Direction")]
        public TradeDirection TradeDirection { get; set; }

        [Column("Counter Party")]
        public string CounterParty { get; set; }

        [Column("Customer Portfolio Code")]
        public string CustomerPortfolioCode { get; set; }

        [Column("Depository")]
        public string Depository { get; set; }

        [Column("Customer Account")]
        public string CustomerAccountNo { get; set; }

        public bool IsDraft { get; set; } = false;


    }
} 