namespace RetailCore_Securities_Management.Domain.Models
{
    public class EocActivityLogModel
    {
        required public EocRequestModel RequestModel { get; set; }
        required public string AuditLogToken { get; set; }
        required public string LogLevel { get; set; }
        required public List<string> ImpactedDatabaseTables { get; set; } = [];
        required public string ActivityStatus { get; set; }
        required public string LogMessage { get; set; }
        public bool IsSuccess { get; set; }
        public bool HasActivityRunEnded { get; set; }
        public List<LogObject> LogObjects { get; set; } = [];
        public int TotalSuccessful { get; set; }
        public int TotalFailed { get; set; }
        public string Errors { get; set; }
    }

}
