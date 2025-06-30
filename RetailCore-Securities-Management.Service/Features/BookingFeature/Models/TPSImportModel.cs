using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.BookingFeature.Models
{
    public class TPSImportModel
    {
        [Column("ProductId")]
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
        public decimal BuyConsideration { get; set; }
        public decimal SellConsideration { get; set; }
        [Column("Instrument")]
        public string Instrument { get; set; }

        [Column("Counter Party")]
        public string CounterParty { get; set; }

        [Column("Customer Portf")]
        public string CustomerPortfolio { get; set; }

        [Column("Customer Sub P")]
        public string CustomerSubPortfolio { get; set; }

        [Column("Depository")]
        public string Depository { get; set; }
        public Guid? CounterPartyId { get; set; }
        public Guid? CustomerPortfolioId { get; set; }
        public Guid? SubAccountId { get; set; }
        public Portfolio_Type_Category? Portfolio_Type_Category { get; set; }
        public decimal? DirtyPrice { get; set; }
        public string BuyCounterParty { get; set; }
        public string SellCounterParty { get; set; }
        public decimal? BuyPrice { get; set; }
        public decimal? SellPrice { get; set; }
        public decimal? BuyYield { get; set; }
        public decimal? SellYield { get; set; }
        public decimal? NetSettlement { get; set; }
        public bool IsDraft { get; set; }

    }

    public class TPSImportResponseModel : TPSImportModel
    {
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


}
