using RetailCore_Securities_Management.Infrastructure;
using Securities_Revaluation_Job.Data;
using System.Data;

namespace Securities_Revaluation_Job.Services
{
    public class MarkToMarketProcessor : IMarkToMarketProcessor
    {
        private readonly ILogger<MarkToMarketProcessor> _logger;
        private readonly IGenericRepository<MarkToMarketInstrument> _instrumentRepo;
        private readonly IGenericRepository<MarketDataSnapshot> _snapshotRepo;

        public MarkToMarketProcessor(ILogger<MarkToMarketProcessor> logger, IGenericRepository<MarkToMarketInstrument> repo, IGenericRepository<MarketDataSnapshot> snapshotRepo)
        {
            _logger = logger;
            _instrumentRepo = repo;
            _snapshotRepo = snapshotRepo;
        }

        public async Task<List<MarkToMarketValuationDto>> ProcessAsync()
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow.Date);

            // Fetch instruments requiring revaluation
            var instruments = await _instrumentRepo.GetAllAsync();
            var filtered = instruments
                .Where(x => x.RevaluationDate == today && !x.IsValidated)
                .Where(x => (x.NewPrice != null || x.NewYield != null) &&
                            (x.NewPrice != x.PreviousPrice || x.NewYield != x.PreviousYield))
                .ToList();

            var snapshots = new List<MarketDataSnapshot>();
            var valuationData = new List<MarkToMarketValuationDto>();

            foreach (var instrument in filtered)
            {
                snapshots.Add(new MarketDataSnapshot
                {
                    InstrumentId = instrument.Id,
                    InstrumentName = instrument.InstrumentName,
                    EffectiveDate = instrument.RevaluationDate,
                    LatestPrice = instrument.NewPrice,
                    Yield = instrument.NewYield
                });

                valuationData.Add(new MarkToMarketValuationDto
                {
                    InstrumentName = instrument.InstrumentName,
                    LatestPrice = instrument.NewPrice ?? 0,
                    Yield = instrument.NewYield ?? 0,
                    EffectiveDate = instrument.RevaluationDate.ToDateTime(TimeOnly.MinValue)
                });

                instrument.IsValidated = true;
            }

            if (snapshots.Any())
            {
                await _snapshotRepo.AddManyAsync(snapshots);
                await _instrumentRepo.UpdateRangeAsync(filtered);
            }

            return valuationData;
        }

        public class ValuationService : IMarkToMarketValuer
        {
            private readonly ILogger<ValuationService> _logger;
            public ValuationService(ILogger<ValuationService> logger) => _logger = logger;

            public Task ApplyValuationsAsync(List<MarkToMarketValuationDto> data)
            {
                foreach (var entry in data)
                {
                    _logger.LogInformation("Valuation applied - Instrument: {InstrumentName}, Price: {Price}, Yield: {Yield}, Date: {Date}",
                        entry.InstrumentName, entry.LatestPrice, entry.Yield, entry.EffectiveDate.ToString("yyyy-MM-dd"));
                }

                return Task.CompletedTask;
            }
        }
    }
}

