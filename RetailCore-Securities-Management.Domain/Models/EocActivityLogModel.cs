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
        /// <summary>
        /// Holdings that were touched but neither valued nor failed (e.g. already valued today,
        /// matured, or intentionally excluded). Included in totalCount so the published total
        /// covers the full population — totalCount = TotalSuccessful + TotalFailed + TotalSkipped.
        /// Defaults to 0, so engines that don't report skips are unaffected.
        /// </summary>
        public int TotalSkipped { get; set; }
        public string Errors { get; set; }
    }

}
