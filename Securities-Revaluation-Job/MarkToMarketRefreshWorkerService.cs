using RetailCore_Securities_Management.Domain.Models;
using Securities_Revaluation_Job.Services;
using static System.Formats.Asn1.AsnWriter;

namespace Securities_Revaluation_Job
{
    public class MarketDataRefreshService : BackgroundService
    {
        private readonly ILogger<MarketDataRefreshService> _logger;
        private readonly IServiceProvider _services;

        public MarketDataRefreshService(ILogger<MarketDataRefreshService> logger, IServiceProvider services)
        {
            _logger = logger;
            _services = services;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("MarketDataRefreshService started.");

            using var scope = _services.CreateScope();

            var processor = scope.ServiceProvider.GetRequiredService<IMarkToMarketProcessor>();

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    EocRequestModel model = new EocRequestModel();

                    _logger.LogInformation("Starting MarkToMarketProcessor...");
                    model = new EocRequestModel
                    {
                        coreBankingDate = DateOnly.FromDateTime(DateTime.UtcNow).ToString(),
                        eocRunId = Guid.NewGuid(),
                        stageName = "MTM Processing",
                        totalNumberOfStages = 1,
                        activityName = "Mark to Market",
                        totalNumberOfActivities = 1,
                        branchName = "SYSTEM"
                    };
                    await processor.ProcessAsync(model);
                    await Task.Delay(TimeSpan.FromMinutes(30), stoppingToken); //run every 30 minutes
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Market data refresh failed.");
                }
            }
        }
    }
}
