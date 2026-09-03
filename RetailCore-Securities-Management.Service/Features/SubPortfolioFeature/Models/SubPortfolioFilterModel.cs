using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using System;
using System.Text.Json.Serialization;

namespace RetailCore_Securities_Management.Service.Features.SubPortfolioFeature.Models
{
    public class SubPortfolioFilterModel : BaseFilter
    {
        public Portfolio_Type_Category? PortfolioCategory { get; set; }
        public string SubPortfolioCurrency { get; set; }
        public SubPortfolioStatus? Status { get; set; }
        public SubPortfolioStatus[] Status_In { get; set; }
        public string SubPortfolioCode { get; set; }
        public string SubPortfolioName { get; set; }
        // Bound as "filterBy" for both JSON body ([FromBody]) and query string ([FromQuery]) —
        // the frontend has always sent this field as "filterBy".
        [FromQuery(Name = "filterBy")]
        [JsonPropertyName("filterBy")]
        public string Filter_by { get; set; }
        public DateTime? Start_Date { get; set; }
        public DateTime? End_Date { get; set; }
        public SubPortfolioFilterParam? FilterParam { get; set; }
    }

    public enum SubPortfolioFilterParam
    {
        SubPortfolioName = 0,
        SubPortfolioCode = 1,
        Description = 2
    }
}

