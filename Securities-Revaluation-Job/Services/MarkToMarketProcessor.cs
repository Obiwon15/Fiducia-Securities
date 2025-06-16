using Securities.Shared.infrastructure.Persistence.RepoDb;
using Securities_Revaluation_Job.Data;
using Securities_Revaluation_Job.Services;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Securities_Revaluation_Job.Services
{
    public class MarkToMarketProcessor : IMarkToMarketProcessor
    {
        private readonly ILogger<MarkToMarketProcessor> _logger;
        private readonly IGenericRepoDb<MarkToMarketInstrument> _instrumentRepo;
        private readonly IGenericRepoDb<MarketDataSnapshot> _snapshotRepo;

        public MarkToMarketProcessor(ILogger<MarkToMarketProcessor> logger, IGenericRepoDb<MarkToMarketInstrument> repo, IGenericRepoDb<MarketDataSnapshot> snapshotRepo)
        {
            _logger = logger;
            _instrumentRepo = repo;
            _snapshotRepo = snapshotRepo;
        }

        public async Task<List<MarkToMarketValuationDto>> ProcessAsync()
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow.Date);

            var instruments = await _instrumentRepo.GetWhereAsync(new
            {
                IsValidated = false,
                RevaluationDate = today
            });

            var filtered = instruments.Where(x =>
                (x.NewPrice != null || x.NewYield != null) &&
                (x.NewPrice != x.PreviousPrice || x.NewYield != x.PreviousYield)).ToList();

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
                foreach (var snapshot in snapshots)
                    await _snapshotRepo.InsertAsync(snapshot);

                foreach (var instrument in filtered)
                    await _instrumentRepo.UpdateAsync(instrument);
            }

            return valuationData;
        }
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

