using RetailCore_Securities_Management.Domain.Models;
using Securities_Snapshot_Freeze_Job.Services;

namespace Securities_Snapshot_Freeze_Job
{
    public class SnapshotFreezeWorker : BackgroundService
    {
        private readonly ILogger<SnapshotFreezeWorker> _logger;
        private readonly IServiceProvider _services;

        public SnapshotFreezeWorker(ILogger<SnapshotFreezeWorker> logger, IServiceProvider services)
        {
            _logger = logger;
            _services = services;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("SnapshotFreezeWorker started.");

            using var scope = _services.CreateScope();
            var processor = scope.ServiceProvider.GetRequiredService<ISnapshotFreezeService>();

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var model = new EocRequestModel
                    {
                        coreBankingDate = DateOnly.FromDateTime(DateTime.UtcNow).ToString(),
                        eocRunId = Guid.NewGuid(),
                        stageName = "Snapshot & Freeze",
                        totalNumberOfStages = 1,
                        activityName = "Snapshot & Freeze",
                        totalNumberOfActivities = 1,
                        branchName = "SYSTEM"
                    };

                    _logger.LogInformation("Starting Snapshot & Freeze Engine...");
                    await processor.ProcessAsync(model);
                    await Task.Delay(TimeSpan.FromHours(24), stoppingToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Snapshot & Freeze Engine failed.");
                }
            }
        }
    }
}
