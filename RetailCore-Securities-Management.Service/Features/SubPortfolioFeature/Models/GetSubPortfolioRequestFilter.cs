using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using System;
using System.Collections.Generic;

namespace RetailCore_Securities_Management.Service.Features.SubPortfolioFeature.Models
{
    public class GetSubPortfolioRequestFilter : BaseFilter
    {
        public string Filter_by { get; set; }
        public RequestStatus[] Status_In { get; set; }
        public RequestType[] RequestType_In { get; set; }
        public Guid[] Initiator_In { get; set; }
        public DateTime? Start_Date { get; set; }
        public DateTime? End_Date { get; set; }
        public SubPortfolioRequestFilterParam? FilterParam { get; set; }
    }

    public enum SubPortfolioRequestFilterParam
    {
        RequestName = 0,
        RequestId = 1,
        InitiatorName = 2,
        SubPortfolioName = 3
    }
}

