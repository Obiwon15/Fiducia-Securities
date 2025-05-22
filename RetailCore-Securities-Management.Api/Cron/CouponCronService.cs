using RetailCore_Securities_Management.Service.Features.CouporateActionFeatures;

namespace RetailCore_Securities_Management.Api.Cron
{
    public class CouponCronService: BackgroundService
    {
        
        private readonly ILogger<CouponCronService> _logger;
        private readonly IServiceScopeFactory _scopeFactory;
        public CouponCronService( ILogger<CouponCronService> logger, IServiceScopeFactory scopeFactory)
        {
           
            _logger = logger;
            _scopeFactory = scopeFactory;
        }
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
           await  Task.Yield();
            using var scope = _scopeFactory.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<IGenerateCouponService>();
            await service.GenerateCorporateCouponforAll();
            await service.GenerateCustomerCouponforAll();
        }
    }
   
}
