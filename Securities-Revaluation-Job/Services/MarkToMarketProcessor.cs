using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Infrastructure;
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

        public async Task ProcessAsync()
        {
            _logger.LogInformation("MarkToMarketProcessor triggered at {Time}.", DateTime.UtcNow);

            try
            {
                // Fetch all instruments with new price or yield changes
                //var instruments = await _instrumentRepo.GetAsync(x =>
                //    (x.NewPrice != null || x.NewYield != null) &&
                //    (x.NewPrice != x.PreviousPrice || x.NewYield != x.PreviousYield)
                //);

                var instruments = await _instrumentRepo.GetAsync(x =>
                    (x.NewPrice != null && x.NewPrice != x.PreviousPrice) ||
                    (x.NewYield != null && x.NewYield != x.PreviousYield)
                );


                if (!instruments.Any())
                {
                    _logger.LogInformation("No instruments found with new price or yield changes.");
                    return;
                }

                var instrumentIds = instruments.Select(x => x.Id).ToList();
                var existingSnapshots = await _snapshotRepo.GetAsync(s =>
                    instrumentIds.Contains(s.InstrumentId)
                );

                var snapshotsToInsert = new List<MarketDataSnapshot>();
                var snapshotsToUpdate = new List<MarketDataSnapshot>();

                foreach (var instrument in instruments)
                {
                    var snapshot = existingSnapshots.FirstOrDefault(s => s.InstrumentId == instrument.Id);

                    if (snapshot != null)
                    {
                        snapshot.LatestPrice = instrument.NewPrice;
                        snapshot.Yield = instrument.NewYield;
                        snapshot.IsValidated = true;
                        snapshot.CreatedAt = DateTime.UtcNow;

                        snapshotsToUpdate.Add(snapshot);
                        _logger.LogInformation("Updated snapshot for {Instrument}", instrument.InstrumentName);
                    }
                    else
                    {
                        snapshotsToInsert.Add(new MarketDataSnapshot
                        {
                            InstrumentId = instrument.Id,
                            InstrumentName = instrument.InstrumentName,
                            EffectiveDate = DateOnly.FromDateTime(DateTime.UtcNow),
                            LatestPrice = instrument.NewPrice,
                            Yield = instrument.NewYield,
                            IsValidated = true,
                            CreatedAt = DateTime.UtcNow
                        });

                        _logger.LogInformation("Inserted new snapshot for {Instrument}", instrument.InstrumentName);
                    }
                }

                if (snapshotsToInsert.Any())
                    await _snapshotRepo.AddManyAsync(snapshotsToInsert);

                if (snapshotsToUpdate.Any())
                    await _snapshotRepo.UpdateRangeAsync(snapshotsToUpdate);

                _logger.LogInformation("MarkToMarketProcessor completed for {Count} instruments at {Time}.",
                    instruments.Count, DateTime.UtcNow);
            }
            catch (Exception ex)
            {
                var exception = ex.Message;
            }
           
        }
    }
}

