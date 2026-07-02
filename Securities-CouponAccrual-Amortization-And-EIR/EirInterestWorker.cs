using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Securities_CouponAccrual_Amortization_And_EIR;

public class EirInterestWorker : BackgroundService
{
    private readonly ILogger<EirInterestWorker> _logger;

    public EirInterestWorker(ILogger<EirInterestWorker> logger)
    {
        _logger = logger;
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
