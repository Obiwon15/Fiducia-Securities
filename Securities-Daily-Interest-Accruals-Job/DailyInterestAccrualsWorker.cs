namespace Securities_Daily_Interest_Accruals_Job
{
    public class DailyInterestAccrualsWorker : BackgroundService
    {
        private readonly ILogger<DailyInterestAccrualsWorker> _logger;

        public DailyInterestAccrualsWorker(ILogger<DailyInterestAccrualsWorker> logger)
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
}
