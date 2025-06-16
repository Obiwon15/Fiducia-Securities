using Securities_Revaluation_Job.Services;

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

            while (!stoppingToken.IsCancellationRequested)
            {
                using var scope = _services.CreateScope();


                var trigger = scope.ServiceProvider.GetRequiredService<IMarkToMarketTriggerService>();
                var validator = scope.ServiceProvider.GetRequiredService<IMarkToMarketValidationService>();
                var processor = scope.ServiceProvider.GetRequiredService<IMarkToMarketProcessor>();
                var valuer = scope.ServiceProvider.GetRequiredService<IMarkToMarketValuer>();

                if (!await trigger.ShouldRunAsync())
                {
                    await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
                    continue;
                }

                if (!await validator.IsValidatedAsync())
                {
                    _logger.LogWarning("MTM data not validated.");
                    await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
                    continue;
                }

                try
                {
                    var valuations = await processor.ProcessAsync();

                    if (valuations.Any())
                    {
                        await valuer.ApplyValuationsAsync(valuations);
                        _logger.LogInformation("Market data refreshed and valuations applied.");
                    }
                    else
                    {
                        _logger.LogInformation("No market data updates found.");
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Market data refresh failed.");
                }

                await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
            }
        }
    }
}
