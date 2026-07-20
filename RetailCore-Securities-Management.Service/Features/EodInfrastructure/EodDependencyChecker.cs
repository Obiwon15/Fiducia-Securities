using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Infrastructure;

namespace RetailCore_Securities_Management.Service.Features.EodInfrastructure
{
    public class EodDependencyChecker : IEodDependencyChecker
    {
        private readonly IGenericRepository<SecurityValuationEodEntry> _valuationRepo;

        public EodDependencyChecker(IGenericRepository<SecurityValuationEodEntry> valuationRepo)
        {
            _valuationRepo = valuationRepo;
        }

        public async Task<bool> IsValuationCompleteAsync(DateOnly businessDate)
        {
            var entry = await _valuationRepo.GetBy(x =>
                x.BusinessDate == businessDate &&
                x.IsSuccessful == true &&
                x.Status == Status.Completed);

            return entry != null;
        }
    }
}
