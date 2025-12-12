using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.SubPortfolioFeature.Models;

namespace RetailCore_Securities_Management.Service.Features.SubPortfolioFeature
{
    public interface ISubPortfolioService
    {
        Task<AppResponse<bool>> DeleteSubPortfolio(Guid id, AppUser user);
        Task<AppResponse<bool>> ActivateSubPortfolio(Guid id, AppUser user);
        Task<AppResponse<Guid>> DeactivateSubPortfolio(Guid id, AppUser user, string token);
        Task<AppResponse<SubPortfolioDetailsModel>> GetSubPortfolioById(Guid id);
        Task<AppResponse<SubPortfolioListResponse>> GetSubPortfolios(SubPortfolioFilterModel filter, AppUser user = null);
        Task<AppResponse<bool>> VerifyCodeUnique(string code, Guid? excludeId = null);
        Task<AppResponse<List<SubPortfolioDetailsModel>>> GetSubPortfoliosByClassification(Portfolio_Type_Category classification);
        Task<AppResponse<List<SubPortfolioIBIInstrumentModel>>> GetInterestBearingInstruments(Guid subPortfolioId);
        Task<AppResponse<List<SubPortfolioDIInstrumentModel>>> GetDiscountInstruments(Guid subPortfolioId);
    }
}

