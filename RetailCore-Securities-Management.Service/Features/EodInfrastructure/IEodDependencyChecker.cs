using RetailCore_Securities_Management.Domain.Common;

namespace RetailCore_Securities_Management.Service.Features.EodInfrastructure
{
    public interface IEodDependencyChecker
    {
        /// <summary>
        /// Returns true when the Valuation Engine has completed successfully for the given business date.
        /// Interest Engine dependency is deferred to EOC orchestration ordering (Option 3).
        /// </summary>
        Task<bool> IsValuationCompleteAsync(DateOnly businessDate);
    }
}
