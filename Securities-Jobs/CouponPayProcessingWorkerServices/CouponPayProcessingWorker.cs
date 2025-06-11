using Microsoft.Extensions.DependencyInjection;
using Securities.Functions.Services;
using Securities.Functions.Domain;

namespace Securities_Coupon_Pay_Processing_Job
{
    public class CouponPayProcessingWorker : BackgroundService
    {
        private readonly ILogger<CouponPayProcessingWorker> _logger;
        private readonly IServiceProvider _serviceProvider;
        private readonly IConfiguration _configuration;
        private readonly bool _isDryRun;

        public CouponPayProcessingWorker(
            IServiceProvider serviceProvider,
            IConfiguration configuration,
            ILogger<CouponPayProcessingWorker> logger)
        {
            _logger = logger;
            _serviceProvider = serviceProvider;
            _configuration = configuration;
            _isDryRun = configuration.GetValue<bool>("CouponProcessing:DryRun");
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    _logger.LogInformation("Coupon Payment Processing job starting at: {time}", DateTimeOffset.Now);

                    // Get processing date (default to previous business day)
                    var processingDate = GetProcessingDate();

                    using (var scope = _serviceProvider.CreateScope())
                    {
                        var couponService = scope.ServiceProvider.GetRequiredService<CouponPaymentService>();

                        // Process coupon payments
                        var summary = await couponService.ProcessCouponPayments(
                            processingDate, 
                            _isDryRun,
                            stoppingToken);

                        // Log summary
                        LogProcessingSummary(summary, processingDate);
                    }

                    // Calculate time until next run (default to 1 AM next day)
                    var nextRun = CalculateNextRunTime();
                    var delay = nextRun - DateTime.Now;

                    _logger.LogInformation(
                        "Coupon Payment Processing completed. Next run scheduled for: {time}",
                        nextRun);

                    await Task.Delay(delay, stoppingToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error occurred in Coupon Payment Processing job");

                    // Wait 5 minutes before retrying on error
                    await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
                }
            }
        }

        private DateOnly GetProcessingDate()
        {
            // Check for override date in configuration (for reprocessing)
            var overrideDate = _configuration.GetValue<string>("CouponProcessing:OverrideDate");
            if (!string.IsNullOrEmpty(overrideDate) && 
                DateOnly.TryParse(overrideDate, out var date))
            {
                _logger.LogWarning("Using override processing date: {date}", date);
                return date;
            }

            // Default to previous business day
            return DateOnly.FromDateTime(DateTime.Now.AddDays(-1));
        }

        private DateTime CalculateNextRunTime()
        {
            // Get configured run time (default to 1 AM)
            var runHour = _configuration.GetValue("CouponProcessing:RunHour", 1);
            var runMinute = _configuration.GetValue("CouponProcessing:RunMinute", 0);

            var nextRun = DateTime.Now.Date.AddDays(1).AddHours(runHour).AddMinutes(runMinute);

            // If we're in catch-up mode, run again sooner
            if (_configuration.GetValue<bool>("CouponProcessing:CatchUpMode"))
            {
                var catchUpInterval = _configuration.GetValue("CouponProcessing:CatchUpIntervalMinutes", 60);
                nextRun = DateTime.Now.AddMinutes(catchUpInterval);
            }

            return nextRun;
        }

        private void LogProcessingSummary(CouponPaymentSummary summary, DateOnly processingDate)
        {
            _logger.LogInformation(
                "Coupon Payment Processing Summary for {date}:\n" +
                "Mode: {mode}\n" +
                "Total Customer Payments: {customerPayments:C}\n" +
                "Total Proprietary Income: {proprietaryIncome:C}\n" +
                "Processed Payments: {processed}\n" +
                "Skipped Payments: {skipped}\n" +
                "Errors: {errors}",
                processingDate,
                _isDryRun ? "Dry Run" : "Live",
                summary.TotalCustomerPayments,
                summary.TotalProprietaryIncome,
                summary.ProcessedPaymentsCount,
                summary.SkippedPaymentsCount,
                summary.ErrorCount);

            if (summary.ErrorCount > 0)
            {
                _logger.LogError(
                    "Processing Errors:\n{errors}",
                    string.Join("\n", summary.ProcessingErrors));
            }
        }
    }
}
