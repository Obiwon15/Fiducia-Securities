using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Entities
{
    public class JournalTransactionReversal : BaseEntity
    {
        public string Description { get; set; }
        public int RetryCount { get; set; }
        public string ReverseJournalPayload { get; set; }
        public string ErrorMessage { get; set; }
        public string TransactionResponse { get; set; }
        public string RefId { get; set; }
        public string JournalTransactionId { get; set; }

        public ReversalMethod? ReversalMethodUsed { get; set; }
        public InterventionMethod? InterventionMethodUsed { get; set; }
        public ReverselStatus ReverselStatus { get; set; } = ReverselStatus.Pending;


    }

    public enum ReversalMethod
    {
        CamsTransaction = 0,
        ReversePosting = 1
    }

    public enum ReverselStatus
    {
        Pending = 0,
        Success = 1,
        Failed = 2
    }
    public enum InterventionMethod
    {
        Manual = 0,
        Auto = 1
    }

    public enum Group
    {
        Investments = 0,
        Securities = 1
    }
}
