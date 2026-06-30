using RetailCore_Securities_Management.Domain.Models;
using Securities_OCI_Recycling_Job.Services;

namespace Securities_OCI_Recycling_Job
{
    public class OciRecyclingWorker : BackgroundService
    {
        private readonly ILogger<OciRecyclingWorker> _logger;
        private readonly IServiceProvider _services;

        public OciRecyclingWorker(ILogger<OciRecyclingWorker> logger, IServiceProvider services)
        {
            _logger = logger;
            _services = services;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("OciRecyclingWorker started.");

            using var scope = _services.CreateScope();
            var processor = scope.ServiceProvider.GetRequiredService<IOciRecyclingService>();

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var model = new EocRequestModel
                    {
                        coreBankingDate = DateOnly.FromDateTime(DateTime.UtcNow).ToString(),
                        eocRunId = Guid.NewGuid(),
                        stageName = "OCI Recycling",
                        totalNumberOfStages = 1,
                        activityName = "OCI Recycling",
                        totalNumberOfActivities = 1,
                        branchName = "SYSTEM"
                    };

                    _logger.LogInformation("Starting OCI Recycling Engine...");
                    await processor.ProcessAsync(model);
                    await Task.Delay(TimeSpan.FromHours(24), stoppingToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "OCI Recycling Engine failed.");
                }
            }
        }
    }
}
