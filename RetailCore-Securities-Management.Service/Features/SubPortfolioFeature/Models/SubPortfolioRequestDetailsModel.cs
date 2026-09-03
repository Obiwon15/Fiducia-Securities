using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using System;

namespace RetailCore_Securities_Management.Service.Features.SubPortfolioFeature.Models
{
    public class SubPortfolioRequestDetailsModel
    {
        public Guid Id { get; set; }
        public string RequestId { get; set; }
        public string Request { get; set; }
        public RequestType RequestType { get; set; }
        public Guid InitiatorId { get; set; }
        public string InitiatorName { get; set; }
        public RequestStatus RequestStatus { get; set; }
        public string MetaInfo { get; set; }
        public string LastComment { get; set; }
        public Guid? SubPortfolioId { get; set; }
        public bool RecentlyUpdated { get; set; }
        public string RecentlyUpdatedMeta { get; set; }
        public string Reason { get; set; }
        public DateTime Created_At { get; set; }
        public DateTime Updated_At { get; set; }
        public string Created_By { get; set; }
        public string Created_By_Id { get; set; }
        public string Created_By_Branch { get; set; }
        public string Created_By_BranchName { get; set; }
        public string Approved_By { get; set; }
        public string Approved_By_Id { get; set; }
        public string Approved_By_Branch_Id { get; set; }
        public string Approved_By_BranchName { get; set; }
        public DateTime? ApprovedOn { get; set; }
        public string Department { get; set; }
    }
}

