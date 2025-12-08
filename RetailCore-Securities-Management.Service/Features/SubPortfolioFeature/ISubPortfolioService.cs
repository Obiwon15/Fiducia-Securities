using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.SubPortfolioFeature.Models;

namespace RetailCore_Securities_Management.Service.Features.SubPortfolioFeature
{
    public interface ISubPortfolioService
    {
        Task<AppResponse<Guid>> CreateSubPortfolio(CreateSubPortfolioModel model, AppUser user);
        Task<AppResponse<Guid>> UpdateSubPortfolio(Guid id, UpdateSubPortfolioModel model, AppUser user);
        Task<AppResponse<bool>> DeleteSubPortfolio(Guid id, AppUser user);
        Task<AppResponse<bool>> ActivateSubPortfolio(Guid id, AppUser user);
        Task<AppResponse<bool>> DeactivateSubPortfolio(Guid id, AppUser user);
        Task<AppResponse<SubPortfolioDetailsModel>> GetSubPortfolioById(Guid id);
        Task<AppResponse<PagedResponse<List<SubPortfolioDetailsModel>>>> GetSubPortfolios(SubPortfolioFilterModel filter);
        Task<AppResponse<bool>> VerifyCodeUnique(string code, Guid? excludeId = null);
        Task<AppResponse<List<SubPortfolioDetailsModel>>> GetSubPortfoliosByClassification(Portfolio_Type_Category classification);
    }
}

