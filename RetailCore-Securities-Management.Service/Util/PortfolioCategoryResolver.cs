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
        /// (e.g. "FGN Bonds", "FGN-BONDS", "fgn bonds" -&gt; Security_Category.FGN_Bonds). Null if unrecognised.
        ///
        /// NOTE: instrument names are free-text (Product.InstrumentName), so this parse is a
        /// best-effort fallback only. Prefer the typed Product.InterestBearingInstrumentType via the
        /// sub-category overload of <see cref="ResolveAsync(IGenericRepository{PortfolioCategory}, Portfolio_Type_Category, Security_Category?, string?, bool)"/>.
        /// </summary>
        public static Security_Category? ParseSubCategory(string? instrumentName)
        {
            if (string.IsNullOrWhiteSpace(instrumentName))
                return null;

            // Security_Category members use underscores (e.g. FGN_Bonds). Instrument names in the
            // wild use spaces or hyphens and arbitrary casing ("FGN-BONDS", "FGN Bonds"), so normalise
            // both separators to underscore and parse case-insensitively.
            var sanitized = instrumentName.Trim().Replace(" ", "_").Replace("-", "_");
            return Enum.TryParse<Security_Category>(sanitized, ignoreCase: true, out var subCategory)
                ? subCategory
                : null;
        }

        /// <summary>
        /// Resolves the PortfolioCategory GL mapping row for a given portfolio type and typed
        /// sub-category. <paramref name="subCategory"/> is the authoritative key (from
        /// Product.InterestBearingInstrumentType); <paramref name="instrumentName"/> is only parsed as a
        /// fallback when the typed value is null (e.g. non-interest-bearing discount instruments).
        /// Set <paramref name="requireActive"/> to also require State == Active.
        /// </summary>
        public static async Task<PortfolioCategory?> ResolveAsync(
            IGenericRepository<PortfolioCategory> portfolioCategoryRepo,
            Portfolio_Type_Category portfolioType,
            Security_Category? subCategory,
            string? instrumentName,
            bool requireActive = false)
        {
            var resolved = subCategory ?? ParseSubCategory(instrumentName);
            if (resolved == null)
                return null;

            var matches = await portfolioCategoryRepo.GetAsync(c =>
                c.Category == portfolioType &&
                c.Sub_Category == resolved &&
                !c.Deleted &&
                (!requireActive || c.State == ProductState.Active));

            return matches.FirstOrDefault();
        }

        /// <summary>
        /// Backward-compatible name-only resolution. Parses <paramref name="instrumentName"/> into the
        /// sub-category. Prefer the typed overload above wherever Product.InterestBearingInstrumentType
        /// is available.
        /// </summary>
        public static Task<PortfolioCategory?> ResolveAsync(
            IGenericRepository<PortfolioCategory> portfolioCategoryRepo,
            Portfolio_Type_Category portfolioType,
            string? instrumentName,
            bool requireActive = false)
            => ResolveAsync(portfolioCategoryRepo, portfolioType, (Security_Category?)null, instrumentName, requireActive);
    }
    /*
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
    */
}
