using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.EocLogFeature;
using System.Data;

namespace Securities_Revaluation_Job.Services
{
    public class MarkToMarketProcessor : IMarkToMarketProcessor
    {
        private readonly ILogger<MarkToMarketProcessor> _logger;
        private readonly IGenericRepository<MarkToMarketInstrument> _instrumentRepo;
        private readonly IGenericRepository<MarketDataSnapshot> _snapshotRepo;
        private readonly IEocLogService _eocLogService;

        public MarkToMarketProcessor(ILogger<MarkToMarketProcessor> logger, IGenericRepository<MarkToMarketInstrument> repo, IGenericRepository<MarketDataSnapshot> snapshotRepo, IEocLogService eocLogService)
        {
            _logger = logger;
            _instrumentRepo = repo;
            _snapshotRepo = snapshotRepo;
            _eocLogService = eocLogService;
        }

        public async Task ProcessAsync(EocRequestModel model)
        {
            _logger.LogInformation(
                "Mark-to-Market Processing started - RunId: {RunId}, Stage: {Stage}/{TotalStages}, Activity: {Activity}/{TotalActivities}, Date: {Date}",
                model.eocRunId,
                model.stageName,
                model.totalNumberOfStages,
                model.activityName,
                model.totalNumberOfActivities,
                model.coreBankingDate);

            // EOC audit log for process start
            await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
            {
                RequestModel = model,
                ActivityStatus = "Initiated",
                LogMessage = $"Mark-to-Market EOC process has started for date {model.coreBankingDate}",
                LogLevel = LogLevel.Information.ToString(),
                AuditLogToken = "Null",
                ImpactedDatabaseTables = new List<string> { "MarkToMarketInstrument", "MarketDataSnapshot" },
                HasActivityRunEnded = false,
                TotalSuccessful = 0,
                TotalFailed = 0,
                IsSuccess = true,
                LogObjects = new List<LogObject>()
            });

            try
            {
                var instruments = await _instrumentRepo.GetAsync(x =>
                    (x.NewPrice != null && x.NewPrice != x.PreviousPrice) ||
                    (x.NewYield != null && x.NewYield != x.PreviousYield)
                );

                if (!instruments.Any())
                {
                    _logger.LogInformation(
                        "No instruments found requiring revaluation - RunId: {RunId}, Branch: {Branch}, Date: {Date}",
                        model.eocRunId, model.branchName, model.coreBankingDate);
                    // EOC log for no record found
                    await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                    {
                        RequestModel = model,
                        ActivityStatus = "NoRecord",
                        LogMessage = "No instruments found requiring revaluation.",
                        LogLevel = LogLevel.Information.ToString(),
                        AuditLogToken = "Null",
                        ImpactedDatabaseTables = new List<string> { "MarkToMarketInstrument" },
                        HasActivityRunEnded = true,
                        TotalSuccessful = 0,
                        TotalFailed = 0,
                        IsSuccess = true,
                        LogObjects = new List<LogObject>()
                    });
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
                        _logger.LogInformation(
                            "Updated price snapshot - Instrument: {Instrument}, NewPrice: {Price}, NewYield: {Yield}, RunId: {RunId}",
                            instrument.InstrumentName,
                            instrument.NewPrice,
                            instrument.NewYield,
                            model.eocRunId);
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

                        _logger.LogInformation(
                            "Created new price snapshot - Instrument: {Instrument}, Price: {Price}, Yield: {Yield}, RunId: {RunId}",
                            instrument.InstrumentName,
                            instrument.NewPrice,
                            instrument.NewYield,
                            model.eocRunId);
                    }
                }

                if (snapshotsToInsert.Any())
                {
                    await _snapshotRepo.AddManyAsync(snapshotsToInsert);
                    _logger.LogInformation(
                        "Inserted {Count} new price snapshots - RunId: {RunId}, Branch: {Branch}",
                        snapshotsToInsert.Count,
                        model.eocRunId,
                        model.branchName);
                }

                if (snapshotsToUpdate.Any())
                {
                    await _snapshotRepo.UpdateRangeAsync(snapshotsToUpdate);
                    _logger.LogInformation(
                        "Updated {Count} existing price snapshots - RunId: {RunId}, Branch: {Branch}",
                        snapshotsToUpdate.Count,
                        model.eocRunId,
                        model.branchName);
                }

                _logger.LogInformation(
                    "Mark-to-Market Processing completed - RunId: {RunId}, Stage: {Stage}, Activity: {Activity}, " +
                    "Total Instruments: {Count}, Updates: {Updates}, Inserts: {Inserts}, Date: {Date}",
                    model.eocRunId,
                    model.stageName,
                    model.activityName,
                    instruments.Count,
                    snapshotsToUpdate.Count,
                    snapshotsToInsert.Count,
                    model.coreBankingDate);

                // EOC log for successful completion
                await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                {
                    RequestModel = model,
                    ActivityStatus = "Successful",
                    LogMessage = $"Mark-to-Market Processing completed. Total Instruments: {instruments.Count}, Updates: {snapshotsToUpdate.Count}, Inserts: {snapshotsToInsert.Count}",
                    LogLevel = LogLevel.Information.ToString(),
                    AuditLogToken = "Null",
                    ImpactedDatabaseTables = new List<string> { "MarkToMarketInstrument", "MarketDataSnapshot" },
                    HasActivityRunEnded = true,
                    TotalSuccessful = instruments.Count,
                    TotalFailed = 0,
                    IsSuccess = true,
                    LogObjects = new List<LogObject>()
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Mark-to-Market Processing failed - RunId: {RunId}, Stage: {Stage}, Activity: {Activity}, Branch: {Branch}, Date: {Date}",
                    model.eocRunId,
                    model.stageName,
                    model.activityName,
                    model.branchName,
                    model.coreBankingDate);
                // EOC log for failure
                await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                {
                    RequestModel = model,
                    ActivityStatus = "Failed",
                    LogMessage = $"Mark-to-Market Processing failed: {ex.Message}",
                    LogLevel = LogLevel.Error.ToString(),
                    AuditLogToken = "Null",
                    ImpactedDatabaseTables = new List<string> { "MarkToMarketInstrument", "MarketDataSnapshot" },
                    HasActivityRunEnded = true,
                    TotalSuccessful = 0,
                    TotalFailed = 1,
                    IsSuccess = false,
                    LogObjects = new List<LogObject>()
                });
            }
        }
    }
}

