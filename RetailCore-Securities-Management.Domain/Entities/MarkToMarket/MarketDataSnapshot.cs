using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Entities.MarkToMarket
{
    public class MarketDataSnapshot
    {
        public const string PendingEodStatus = "Pending EOD";
        public const string ProcessedStatus = "Processed";

        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid InstrumentId { get; set; }
        public string InstrumentName { get; set; }
        public DateOnly EffectiveDate { get; set; }
        public Guid? BatchId { get; set; }
        public decimal? LatestPrice { get; set; }
        public decimal? Yield { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public bool ReadyForEodProcessing { get; set; } = false;
        public string Status { get; set; } = PendingEodStatus;
        public bool IsValidated { get; set; } = false;
    }
}
