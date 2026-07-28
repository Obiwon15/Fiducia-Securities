using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Models;
using System.Text.Json.Serialization;

namespace RetailCore_Securities_Management.Service.Features.CustomerTradeGLMappingFeature.Models
{
    public class GetCustomerTradeGLMappingFilters : BaseFilter
    {
        // Bound as "filterBy" for both JSON body (list endpoint, [FromBody]) and query string
        // (stats endpoint, [FromQuery]) — the frontend has always sent this field as "filterBy".
        [FromQuery(Name = "filterBy")]
        [JsonPropertyName("filterBy")]
        public string Filter_by { get; set; }
        public RequestStatus[] Status_In { get; set; }
        public DateTime? Start_Date { get; set; }
        public DateTime? End_Date { get; set; }
        public Security_Category? SecurityCategory { get; set; }
    }
}
