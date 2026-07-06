using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Models
{
    public class EocRequestModel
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
        public int totalNumberOfStages { get; set; }
        public int totalNumberOfActivities { get; set; }
        public string sortCode { get; set; }
        public bool isRetry { get; set; }
        public string coreBankingDate { get; set; }
        public string id { get; set; }

        /// <summary>
        /// When true, bypasses the idempotency check and re-values holdings
        /// that were already valued for this business date.
        /// Use for EOD re-runs after GL posting failures.
        /// </summary>
        public bool ForceRerun { get; set; } = false;
    }
}
