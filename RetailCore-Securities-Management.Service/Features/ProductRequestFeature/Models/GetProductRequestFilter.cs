using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models
{
    public class GetProductRequestFilter: BaseFilter
    {
        // Bound as "filterBy" for both JSON body (list endpoint, [FromBody]) and query string
        // (stats endpoint, [FromQuery]) — the frontend has always sent this field as "filterBy".
        [FromQuery(Name = "filterBy")]
        [JsonPropertyName("filterBy")]
        public string Filter_by { get; set; }
        public RequestStatus[] Status_In { get; set; }
        public RequestType[] RequestType_In { get; set; }
        public Guid[] Initiator_In { get; set; }
        //public string[] Approvers_In { get; set; }
       
        public DateTime? Start_Date { get; set; }
        public DateTime? End_Date { get; set; }       
        public RequestFilterParam? FilterParam { get; set; }
    }

    public enum RequestFilterParam
    {
        RequestName = 0,
        RequestId = 1,
        InitiatorName = 2
    }
}
