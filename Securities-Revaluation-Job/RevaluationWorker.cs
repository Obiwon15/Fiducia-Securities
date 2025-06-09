namespace Securities_Revaluation_Job
{
    public class RevaluationWorker : BackgroundService
    {
        private readonly ILogger<RevaluationWorker> _logger;

        public RevaluationWorker(ILogger<RevaluationWorker> logger)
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
