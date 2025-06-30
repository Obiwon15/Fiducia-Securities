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
            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation("Worker running at: {time}", DateTimeOffset.Now);
            }
            await Task.Delay(1000, stoppingToken);
        }
    }
}