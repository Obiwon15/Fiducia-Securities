using RetailCore_Securities_Management.Domain.Common;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices.Models
{
    public class GetPortfolioFilters
    {
        public string Search { get; set; }
        public string Filter_by { get; set; }
        public ProductState[] Status_In { get; set; }
        public DateTime? Start_Date { get; set; }
        public DateTime? End_Date { get; set; }
        [Range(1, int.MaxValue)]
        public int Page { get; set; } = 1;
        [Range(1, int.MaxValue)]
        public int Page_Size { get; set; } = 20;
        public PortfolioFilterParam? FilterParam { get; set; }
        public Portfolio_Type_Category? Category { get; set; }
        public Portfolio_Type_Sub_Category? Sub_Category { get; set; }
    }

    public enum PortfolioFilterParam
    {

        Portfolio_Type_Category = 0,
       
    }
}
