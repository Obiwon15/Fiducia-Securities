using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices.Models;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature.Model
{
    public class GetCustomerPortfolioFilter
    {
        public string Search { get; set; }
        // Bound as "filterBy" for both JSON body (list endpoint, [FromBody]) and query string
        // (stats endpoint, [FromQuery]) — the frontend has always sent this field as "filterBy".
        [FromQuery(Name = "filterBy")]
        [JsonPropertyName("filterBy")]
        public string Filter_by { get; set; }
        public RequestStatus? RequestStatus { get; set; }
        public RequestStatus[] Status_In { get; set; }
        public DateTime? Start_Date { get; set; }
        public DateTime? End_Date { get; set; }
        [Range(1, int.MaxValue)]
        public int Page { get; set; } = 1;
        [Range(1, int.MaxValue)]
        public int Page_Size { get; set; } = 20;
        public CustomerPortfolioFilterParam? FilterParam { get; set; }
    }

    public enum CustomerPortfolioFilterParam
    {
        CustomerName = 0,
        InitiatorName = 1,
        ReviewerName = 2,
        PortfolioId = 3,
        CustomerId = 4,
        RequestNumber = 5,
    }
}
