using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Domain.Common;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.CorporateRedemptionFeature.Model
{

    public class GetCorpRedemptionFilter
    {
        public string Search { get; set; }
        // Bound as "filterBy" for both JSON body (list endpoint, [FromBody]) and query string
        // (stats endpoint, [FromQuery]) — the frontend has always sent this field as "filterBy".
        [FromQuery(Name = "filterBy")]
        [JsonPropertyName("filterBy")]
        public string Filter_by { get; set; }
        //public RedemptionApprovalStatus? RedemptionStatus { get; set; }
        // Preserves the old stats-only "maturedate" exact-match query param so existing callers don't need to change.
        [FromQuery(Name = "maturedate")]
        public DateOnly? MaturityDate { get; set; }
        public DateOnly? Start_Date { get; set; }
        public DateOnly? End_Date { get; set; }
        [Range(1, int.MaxValue)]
        public int Page { get; set; } = 1;
        [Range(1, int.MaxValue)]
        public int Page_Size { get; set; } = 20;
    }

}
