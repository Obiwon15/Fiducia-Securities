using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Models
{
    public class PublishActivityLogModel
    {
        public List<LogData> logData { get; set; } = new();
    }
    public class LogData
    {
        public Guid eocRunId { get; set; }
        public string eocRunName { get; set; }
        public Guid stageId { get; set; }
        public string stageName { get; set; }
        public Guid activityId { get; set; }
        public string activityName { get; set; }
        public string module { get; set; }
        public string branchCode { get; set; }
        public string branchName { get; set; }
        public List<string> impactedDatabaseTables { get; set; }
        public string logLevel { get; set; }
        public string logMessage { get; set; }
        public List<LogObject> logObjects { get; set; }
        public string activityStatus { get; set; }
        public string activityProgress { get; set; }
        public string timeStamp { get; set; }
        public bool? hasActivityRunEnded { get; set; }
        public bool? hasStageRunEnded { get; set; }
        public bool? hasEocRunEnded { get; set; }
        public bool? isRunning { get; set; }
        public int? totalNumberOfStages { get; set; }
        public int? totalNumberOfActivities { get; set; }
        public string sortCode { get; set; }
        public int? totalSuccessful { get; set; }
        public int? totalFailed { get; set; }
        public int? totalSkipped { get; set; }
        public int? totalCount { get; set; }
        public bool isRetry { get; set; }
    }

    public class LogObject
    {
        public string accountNumber { get; set; }
        public decimal? calculatedInterest { get; set; }
        public decimal? availableBalance { get; set; }
        public decimal? amountToAccrue { get; set; }
        public string interestAccrualLedgerCode { get; set; }
        public string reasonForFailure { get; set; }
        public string interestExpenseLedgerCode { get; set; }
        public string securityCode { get; set; }
        public string instrumentName { get; set; }
        public string bookingId { get; set; }
        public string transactionId { get; set; }
        public string processingStep { get; set; }
        public string recordStatus { get; set; }
        public decimal? amount { get; set; }
        public string journalReference { get; set; }
        public string journalRequest { get; set; }
        public string journalResponse { get; set; }
        // Full serialized EocRequestModel the caller (frontend/orchestrator) passed to ProcessAsync —
        // stamped on each engine's "Initiated" log so operations can see exactly what was sent
        // (e.g. the coreBankingDate format) and diagnose UI-vs-direct differences.
        public string requestPayload { get; set; }
    }

    /// <summary>
    /// Helpers for building activity-log detail objects consistently across all EOD engines.
    /// </summary>
    public static class LogObjectFactory
    {
        /// <summary>
        /// A single LogObject that captures the serialized request payload the frontend/orchestrator
        /// sent to an engine's ProcessAsync. Attach this to the engine's "Initiated" activity log.
        /// </summary>
        public static LogObject RequestPayload(EocRequestModel model) => new LogObject
        {
            processingStep = "Request received (frontend payload)",
            recordStatus = "Info",
            requestPayload = SafeSerialize(model)
        };

        /// <summary>
        /// Serialize the request model without ever throwing — payload logging often runs before/outside
        /// an engine's try/catch, so a serialization error must not become a new silent-death path.
        /// </summary>
        public static string SafeSerialize(EocRequestModel model)
        {
            if (model == null) return "null";
            try { return System.Text.Json.JsonSerializer.Serialize(model); }
            catch (Exception ex) { return $"<unserializable EocRequestModel: {ex.Message}>"; }
        }
    }
}
