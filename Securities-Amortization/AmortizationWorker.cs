namespace Securities_Amortization
{
    public class AmortizationWorker : BackgroundService
    {
        private readonly ILogger<AmortizationWorker> _logger;

        public AmortizationWorker(ILogger<AmortizationWorker> logger)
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
