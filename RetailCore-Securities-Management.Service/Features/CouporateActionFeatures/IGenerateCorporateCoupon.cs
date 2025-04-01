
using RetailCore_Securities_Management.Domain.Entities.CorporateAction;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.CorporateRedemptionFeature.Model;
using RetailCore_Securities_Management.Service.Features.CouporateActionFeatures.Model;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;

namespace RetailCore_Securities_Management.Service.Features.CouporateActionFeatures
{
    public interface IGenerateCorporateCoupon
    {
      //  static abstract decimal PaymentCouponAmountCalc(decimal faceValue, decimal couponRate, DateTime couponDate);
        Task GenerateCorporateCouponAsync(DateOnly dueDate);
        Task<PagedResponse<IReadOnlyList<CorporateCouponModel>>> GetAll(GetCorpRedemptionFilter filter, AppUser user);
        Task<AppResponse<CorporateCouponDetailModel>> GetDetails(Guid id);
        Task<AppResponse<object>> GetCorporateCouponStats(AppUser user);
        Task<AppResponse<bool>> Approve(Guid corpId, AppUser user, string token);
        
        Task<AppResponse<bool>> Delete(Guid requestId, AppUser user);
        Task GenerateCorporateCouponforAll();
    }
}