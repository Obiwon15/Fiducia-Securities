using RetailCore_Securities_Management.Domain.Models;
using Securities_Interest_Engine.Services;

namespace Securities_Interest_Engine
{
    public class InterestEngineWorker : BackgroundService
    {
        private readonly ILogger<InterestEngineWorker> _logger;
        private readonly IServiceProvider _services;

        public InterestEngineWorker(ILogger<InterestEngineWorker> logger, IServiceProvider services)
        {
            _logger = logger;
            _services = services;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("InterestEngineWorker started.");

            using var scope = _services.CreateScope();
            var processor = scope.ServiceProvider.GetRequiredService<IInterestEngineService>();

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var model = new EocRequestModel
                    {
                        coreBankingDate = DateOnly.FromDateTime(DateTime.UtcNow).ToString(),
                        eocRunId = Guid.NewGuid(),
                        stageName = "Interest Engine",
                        totalNumberOfStages = 1,
                        activityName = "Interest Engine",
                        totalNumberOfActivities = 1,
                        branchName = "SYSTEM"
                    };

                    _logger.LogInformation("Starting Interest Engine...");
                    await processor.ProcessAsync(model);
                    await Task.Delay(TimeSpan.FromHours(24), stoppingToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Interest Engine failed.");
                }
            }
        }
    }
}
