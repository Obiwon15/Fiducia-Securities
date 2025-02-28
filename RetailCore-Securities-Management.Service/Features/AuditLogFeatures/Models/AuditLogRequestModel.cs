using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.AuditLogFeatures.Models
{
    public class AuditLogRequestModel : AuditLogDTO
    {
        public int auditID { get; set; }
        public string action { get; set; }
        public string sourceIP { get; set; }
        public string roleId { get; set; }
        public string fullName { get; set; }
        public string userActivityType { get; set; }
        public string microserviceName { get; set; }
        public string endpointName { get; set; }
        public string oldValuesJson { get; set; }
        public DateTime payloadCreatedDate { get; set; }
        public string newValuesJson { get; set; }
        public string affectedColumns { get; set; }
        public string role { get; set; }
        public string userName { get; set; }
        public string userID { get; set; }
        public DateTime createdDate { get; set; }
        public string ipAddress { get; set; }
        public DateTime startDate { get; set; }
        public DateTime endDate { get; set; }
        public string branchCode { get; set; }
        public string location { get; set; }
        public string branchName { get; set; }
        public string clientInfo { get; set; }
        public string actionStatus { get; set; }
        public DateTime lastLogin { get; set; }
        public string sessionID { get; set; }
        public string module { get; set; }
        public string moduleID { get; set; }
        public DateTime timestamp { get; set; }
    }

    public class AuditLogResponse
    {
        public string status { get; set; }
        public string message { get; set; }
        public AuditLogRequestModel data { get; set; }
    }
}
