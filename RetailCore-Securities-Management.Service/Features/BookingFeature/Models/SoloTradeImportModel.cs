using System.ComponentModel.DataAnnotations.Schema;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;

namespace RetailCore_Securities_Management.Service.Features.BookingFeature.Models
{
    public class SoloTradeTemplateModel
    {
        [Column("TradeDate")]
        public DateOnly TradeDate { get; set; }

        [Column("ValueDate")]
        public DateOnly ValueDate { get; set; }

        [Column("FaceValue")]
        public decimal FaceValue { get; set; }

        [Column("Price")]
        public decimal Price { get; set; }

        [Column("Consideration")]
        public decimal Consideration { get; set; }

        [Column("Commission")]
        public decimal Commission { get; set; }

        [Column("FMDQCharge")]
        public decimal FMDQCharge { get; set; }

        [Column("Yield")]
        public decimal? Yield { get; set; }

        [Column("DiscountRate")]
        public decimal? DiscountRate { get; set; }

        [Column("Instrument")]
        public string Instrument { get; set; }

        [Column("Trade Direction")]
        public TradeDirection TradeDirection { get; set; }

        [Column("Counter Party")]
        public string CounterParty { get; set; }

        [Column("Customer Portfolio Id")]
        public Guid? CustomerPortfolioId { get; set; }

        [Column("Customer Sub Portfolio")]
        public string CustomerSubPortfolio { get; set; }

        [Column("Depository")]
        public string Depository { get; set; }
    }

    public class SoloTradeImportModel
    {
        public Guid ProductId { get; set; }

        [Column("TradeDate")]
        public DateOnly TradeDate { get; set; }

        [Column("ValueDate")]
        public DateOnly ValueDate { get; set; }

        [Column("FaceValue")]
        public decimal FaceValue { get; set; }

        [Column("Price")]
        public decimal Price { get; set; }

        [Column("Consideration")]
        public decimal Consideration { get; set; }

        [Column("Commission")]
        public decimal Commission { get; set; }

        [Column("FMDQCharge")]
        public decimal FMDQCharge { get; set; }

        [Column("Yield")]
        public decimal? Yield { get; set; }

        [Column("DiscountRate")]
        public decimal? DiscountRate { get; set; }

        public ProductType ProductType { get; set; }

        [Column("Instrument")]
        public string Instrument { get; set; }

        [Column("Trade Direction")]
        public TradeDirection TradeDirection { get; set; }

        [Column("Counter Party")]
        public string CounterParty { get; set; }

        [Column("Customer Portfolio Id")]
        public Guid? CustomerPortfolioId { get; set; }

        [Column("Customer Sub P")]
        public string CustomerSubPortfolio { get; set; }

        [Column("Depository")]
        public string Depository { get; set; }
        public Guid? CounterPartyId { get; set; }
        public Guid? SubAccountId { get; set; }

    }
    public class SoloTradeImportResponseModel
    {
        public bool Status { get; set; } = true;
        public List<string> Errors { get; set; } = new();
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Instrument { get; set; }
        public TradeDirection TradeDirection { get; set; }
        public string CounterParty { get; set; }
        public Guid? CustomerPortfolioId { get; set; }
        public string CustomerSubPortfolio { get; set; }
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
    }
    public class SoloTradeImportValidationSummary
    {
        public int Total { get; set; }
        public int Successful { get; set; }
        public int Failed { get; set; }
        public List<SoloTradeImportResponseModel> Results { get; set; }
    }
} 