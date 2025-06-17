using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Entities.MarkToMarket
{
    public class MarketDataSnapshot
    {
        public Guid Id { get; set; }                 // Maps to UUID PRIMARY KEY
        public Guid InstrumentId { get; set; }       // NOT NULL UUID
        public string InstrumentName { get; set; } = string.Empty; // NOT NULL VARCHAR(200)
        public DateOnly EffectiveDate { get; set; }  // NOT NULL DATE
        public decimal? LatestPrice { get; set; }    // DECIMAL(18,4)
        public decimal? Yield { get; set; }          // DECIMAL(18,4)
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow; // DEFAULT CURRENT_TIMESTAMP
    }
}
