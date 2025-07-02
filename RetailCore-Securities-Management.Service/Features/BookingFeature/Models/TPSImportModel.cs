using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.BookingFeature.Models
{
    public class TPSImportModel
    {
        [Display(Name = "S/N")]
        public string SerialNumber { get; set; } = "0";

        [Display(Name = "Instrument")]
        public string Instrument { get; set; }

        [Display(Name = "Buy CounterParty")]
        public string BuyCounterParty { get; set; }
        [Display(Name = "Sell CounterParty")]
        public string SellCounterParty { get; set; }

        [Display(Name = "Customer Portfolio/ID")]
        public string CustomerPortfolio { get; set; }

        [Display(Name = "Trade Date")]
        public DateOnly TradeDate { get; set; }

        [Display(Name = "Value Date")]
        public DateOnly ValueDate { get; set; }

        [Display(Name = "Face Value")]
        public decimal FaceValue { get; set; }

        [Display(Name = "Buy Price")]
        public decimal? BuyPrice { get; set; }

        [Display(Name = "Sell Price")]
        public decimal? SellPrice { get; set; }

        [Display(Name = "Buy Consideration")]
        public decimal BuyConsideration { get; set; }

        [Display(Name = "Sell Consideration")]
        public decimal SellConsideration { get; set; }

        [Display(Name = "Net Settlement")]
        public decimal? NetSettlement { get; set; }

        [Display(Name = "Commission")]
        public decimal Commission { get; set; }

        [Display(Name = "Sec & FMDQ Charge")]
        public decimal FMDQCharge { get; set; }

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
