using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.ProductFeature.Models
{
    public class GetProductFilters
    {
        public string Filter_by { get; set; }
        public ProductState[] Status_In { get; set; }
        public ProductType[] ProductType_In { get; set; }       
        public string Search { get; set; }
        public DateTime? Start_Date { get; set; }
        public DateTime? End_Date { get; set; }
        [Range(1, int.MaxValue)]
        public int Page { get; set; } = 1;
        [Range(1, int.MaxValue)]
        public int Page_Size { get; set; } = 20;
         
        public ProductFilterParam? FilterParam { get; set; }
       
    }

    public enum ProductFilterParam
    {
        Name = 0,
        Code = 1,
        ProductType = 2,
        CustomerCategory = 3
    }
}
