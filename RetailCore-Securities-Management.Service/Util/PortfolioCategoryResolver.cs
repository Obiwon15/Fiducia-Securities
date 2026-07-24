using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Infrastructure;

namespace RetailCore_Securities_Management.Service.Util
{
    /// <summary>
    /// Shared GL sub-category resolution — previously duplicated (with slightly different
    /// parsing logic in each copy) across OciRecyclingService, InterestEngineService,
    /// MarkToMarketProcessor, and MaturityProcessorService.
    /// </summary>
    public static class PortfolioCategoryResolver
    {
        /// <summary>
        /// Resolves the Security_Category sub-category enum from an instrument's display name
        /// (e.g. "FGN Bonds" -&gt; Security_Category.FGN_Bonds). Null if unrecognised.
        /// </summary>
        public static Security_Category? ParseSubCategory(string? instrumentName)
        {
            var sanitized = instrumentName?.Replace(" ", "_");
            return !string.IsNullOrEmpty(sanitized) && Enum.TryParse<Security_Category>(sanitized, out var subCategory)
                ? subCategory
                : null;
        }

        /// <summary>
        /// Resolves the PortfolioCategory GL mapping row for a given portfolio type and
        /// instrument name. Set <paramref name="requireActive"/> to also require State == Active.
        /// </summary>
        public static async Task<PortfolioCategory?> ResolveAsync(
            IGenericRepository<PortfolioCategory> portfolioCategoryRepo,
            Portfolio_Type_Category portfolioType,
            string? instrumentName,
            bool requireActive = false)
        {
            var subCategory = ParseSubCategory(instrumentName);
            if (subCategory == null)
                return null;

            var matches = await portfolioCategoryRepo.GetAsync(c =>
                c.Category == portfolioType &&
                c.Sub_Category == subCategory &&
                !c.Deleted &&
                (!requireActive || c.State == ProductState.Active));

            return matches.FirstOrDefault();
        }
    }
}
