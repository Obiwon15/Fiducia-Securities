using RetailCore_Securities_Management.Domain.Models;

namespace Securities_Coupon_Pay_Processing_Job
{
    public class CouponPayProcessingWorker : BackgroundService
    {
        private readonly ILogger<CouponPayProcessingWorker> _logger;
        private readonly IServiceProvider _serviceProvider;
        private readonly IConfiguration _configuration;

        public CouponPayProcessingWorker(
            IServiceProvider serviceProvider,
            IConfiguration configuration,
            ILogger<CouponPayProcessingWorker> logger)
        {
            _logger = logger;
            _serviceProvider = serviceProvider;
            _configuration = configuration;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("CouponPayProcessingWorker started.");

            using var scope = _serviceProvider.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<ICouponPaymentEodService>();

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var processingDate = GetProcessingDate();

                    var model = new EocRequestModel
                    {
                        coreBankingDate = processingDate.ToString("yyyy-MM-dd"),
                        eocRunId = Guid.NewGuid(),
                        stageName = "Coupon Payment",
                        totalNumberOfStages = 1,
                        activityName = "Coupon Payment Processing",
                        totalNumberOfActivities = 1,
                        branchName = "SYSTEM"
                    };

                    _logger.LogInformation(
                        "Starting Coupon Payment EOD Engine — Date: {Date}, RunId: {RunId}",
                        processingDate, model.eocRunId);

                    await service.ProcessAsync(model, stoppingToken);

                    await Task.Delay(TimeSpan.FromHours(24), stoppingToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Coupon Payment EOD Engine failed. Retrying in 5 minutes.");
                    await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
                }
            }
        }

        private DateOnly GetProcessingDate()
        {
            var overrideDate = _configuration.GetValue<string>("CouponProcessing:OverrideDate");
            if (!string.IsNullOrEmpty(overrideDate) &&
                DateOnly.TryParse(overrideDate, out var date))
            {
                _logger.LogWarning("Using override processing date: {Date}", date);
                return date;
            }

            return DateOnly.FromDateTime(DateTime.UtcNow);
        }
    }
}
