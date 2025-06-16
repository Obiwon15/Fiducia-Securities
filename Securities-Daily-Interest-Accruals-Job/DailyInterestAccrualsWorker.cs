using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Securities_Daily_Interest_Accruals_Job;

public class DailyInterestAccrualsWorker : BackgroundService
{
    private readonly ILogger<DailyInterestAccrualsWorker> _logger;
    private readonly IServiceProvider _serviceProvider;

    public DailyInterestAccrualsWorker(
        IServiceProvider serviceProvider,
        ILogger<DailyInterestAccrualsWorker> logger)
    {
        _logger = logger;
        _serviceProvider = serviceProvider;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                _logger.LogInformation("Daily Interest Accrual job starting at: {time}", DateTimeOffset.Now);

                // Process for previous business day
                var processingDate = DateOnly.FromDateTime(DateTime.Now.AddDays(-1));

                using (var scope = _serviceProvider.CreateScope())
                {
                    var accrualService = scope.ServiceProvider.GetRequiredService<InterestAccrualService>();
                    await accrualService.ProcessDailyAccruals(processingDate, stoppingToken);
                }

                _logger.LogInformation("Daily Interest Accrual job completed successfully at: {time}", DateTimeOffset.Now);

                // Calculate time until next run (1 AM next day)
                var nextRun = DateTime.Now.Date.AddDays(1).AddHours(1);
                var delay = nextRun - DateTime.Now;

                _logger.LogInformation("Next run scheduled for: {time}", nextRun);
                await Task.Delay(delay, stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred in Daily Interest Accrual job");

                // Wait 5 minutes before retrying on error
                await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
            }
        }
  }
}
