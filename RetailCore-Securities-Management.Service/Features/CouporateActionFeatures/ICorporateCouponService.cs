using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.CorporateRedemptionFeature.Model;
using RetailCore_Securities_Management.Service.Features.CouporateActionFeatures.Model;

namespace RetailCore_Securities_Management.Service.Features.CouporateActionFeatures
{
    public interface ICorporateCouponService
    {
        Task<AppResponse<bool>> Approve(Guid corpId, AppUser user, string token);
        Task<PagedResponse<IReadOnlyList<CorporateCouponModel>>> GetAll(GetCorpRedemptionFilter filter, AppUser user);
        Task<AppResponse<object>> GetCorporateCouponStats(GetCorpRedemptionFilter filter, AppUser user);
        Task<AppResponse<CorporateCouponDetailModel>> GetDetails(Guid id);
    }
}