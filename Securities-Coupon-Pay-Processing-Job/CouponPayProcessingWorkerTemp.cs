namespace Securities_Coupon_Pay_Processing_Job
{
    public class CouponPayProcessingWorkerTemp : BackgroundService
    {
        private readonly ILogger<CouponPayProcessingWorkerTemp> _logger;

        public CouponPayProcessingWorkerTemp(ILogger<CouponPayProcessingWorkerTemp> logger)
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
