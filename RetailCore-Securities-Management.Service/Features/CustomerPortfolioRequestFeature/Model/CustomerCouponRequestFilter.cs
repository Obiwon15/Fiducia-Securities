using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.CustomerPortfolioRequestFeature.Model
{
    public class CustomerCouponRequestFilter:BaseFilter
    {
        // Bound as "filterBy" for both JSON body (POST /requests, which historically used this
        // exact property name) and query string (GET stats endpoints) for backward compatibility.
        [FromQuery(Name = "filterBy")]
        [JsonPropertyName("filterBy")]
        public string Filter_by { get; set; }
        public RequestStatus[] Status_In { get; set; }
    
        public Guid[] Initiator_In { get; set; }
        //public string[] Approvers_In { get; set; }

        public DateTime? Start_Date { get; set; }
        public DateTime? End_Date { get; set; }
        public RequestFilterParam? FilterParam { get; set; }
    }
}
