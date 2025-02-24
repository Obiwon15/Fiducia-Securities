using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models
{
    public class GetProductRequestFilter
    {
        public string Filter_by { get; set; }
        public RequestStatus[] Status_In { get; set; }
        public RequestType[] RequestType_In { get; set; }
        public Guid[] Initiator_In { get; set; }
        //public string[] Approvers_In { get; set; }
        public string Search { get; set; }
        public DateTime? Start_Date { get; set; }
        public DateTime? End_Date { get; set; }
        [Range(1, int.MaxValue)]
        public int Page { get; set; } = 1;
        [Range(1, int.MaxValue)]
        public int Page_Size { get; set; } = 10;
        public RequestFilterParam? FilterParam { get; set; }
    }

    public enum RequestFilterParam
    {
        RequestName = 0,
        RequestId = 1,
        InitiatorName = 2
    }
}
