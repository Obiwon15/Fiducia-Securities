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
                    await processor.ProcessAsync(model);
                    await Task.Delay(TimeSpan.FromHours(1), stoppingToken); //run hourly
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Market data refresh failed.");
                }
            }
        }
    }
}
