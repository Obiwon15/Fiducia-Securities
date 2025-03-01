using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models
{
    public class JournalPostResponse
    {
        public Value value { get; set; }
        public string requestId { get; set; }
        public string ErrorMessage { get; set; }
        public IDictionary<string, string[]> errors { get; set; } = new Dictionary<string, string[]>();
        public bool hasError { get; set; }
        public string responseCode { get; set; }
        public string responseDescription { get; set; }
        public DateTime requestTime { get; set; }
        public DateTime responseTime { get; set; }
        public int activityTime { get; set; }
        public bool IsSuccess { get; set; }
    }

    public class Value
    {
        public string transactionId { get; set; }
    }
}
