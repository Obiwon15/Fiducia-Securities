using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.MarkToMarketFeature.Model
{
    public class MarkToMarketFilter : BaseFilter
    {
        public ProductType ProductType { get; set; }
        public Guid? BatchId { get; set; }
        public DateTime? Start_Date { get; set; }
        public DateTime? End_Date { get; set; }
        public Guid? SubPortfolioId { get; set; }
        public string Instrument { get; set; }
    }
}
