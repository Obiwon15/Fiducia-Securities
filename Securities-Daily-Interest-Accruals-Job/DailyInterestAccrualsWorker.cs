using Microsoft.Extensions.DependencyInjection;
using System.Threading.Channels;

namespace Securities_Daily_Interest_Accruals_Job
{
    public class DailyInterestAccrualsWorker : BackgroundService
    {
        private readonly ILogger<DailyInterestAccrualsWorker> _logger;
        private readonly IServiceProvider _serviceProvider;
        //private readonly Channel<(EocRequestModel model, string token)> _channel;

        public DailyInterestAccrualsWorker(IServiceProvider serviceProvider, ILogger<DailyInterestAccrualsWorker> logger)
        {
            _logger = logger;
            _serviceProvider = serviceProvider;
            //_channel = Channel.CreateUnbounded<(EocRequestModel, string)>();
        }

        //public async Task QueueBackgroundWorkItem(EocRequestModel eocRequestModel, string token)
        //{
        //    await _channel.Writer.WriteAsync((eocRequestModel, token));
        //}

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                if (_logger.IsEnabled(LogLevel.Information))
                {
                    _logger.LogInformation("Worker running at: {time}", DateTimeOffset.Now);
                }
                
                /*await foreach (var (eocRequestModel, token) in _channel.Reader.ReadAllAsync(stoppingToken))
                {
                    try
                    {
                        using (var scope = _serviceProvider.CreateScope())
                        {
                            _logger.LogInformation("Investment Daily Interest Accrual Processing initiated");

                            var eodService = scope.ServiceProvider.GetRequiredService<IEodService>();
                            await eodService.ProcessInterest(eocRequestModel, token);
                            _logger.LogInformation("Investment Daily Interest Accrual Processing completed successfully");
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error occurred while processing Investment Daily Interest Accrual");
                    }
                }*/
                await Task.Delay(1000, stoppingToken);
            }
        }
    }
}
