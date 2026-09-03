using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Models;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices.Models
{
    public class GetPortfolioFilters: BaseFilter
    {
        // Bound as "filterBy" for both JSON body (list endpoint, [FromBody]) and query string
        // (stats endpoint, [FromQuery]) — the frontend has always sent this field as "filterBy".
        [FromQuery(Name = "filterBy")]
        [JsonPropertyName("filterBy")]
        public string Filter_by { get; set; }
        public RequestStatus[] Status_In { get; set; }
        public DateTime? Start_Date { get; set; }
        public DateTime? End_Date { get; set; }
      
       
        public PortfolioFilterParam? FilterParam { get; set; }
        public Portfolio_Type_Category? Category { get; set; }
      //  public Security_Category? Sub_Category { get; set; }
    }

    public enum PortfolioFilterParam
    {

        Portfolio_Type_Category = 0,
       
    }
}
