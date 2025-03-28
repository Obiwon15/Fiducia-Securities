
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
        //Task<AppResponse<CorporateCouponView>> AddCorporateCouponView(CorporateCouponModel model, AppUser user);
        Task<AppResponse<bool>> EditCorporateCoupon(Guid corpId, CorporateCouponModel model, AppUser user);
        Task<PagedResponse<IReadOnlyList<CorporateCoupon>>> GetAll(GetCorpRedemptionFilter filter, AppUser user);
        Task<AppResponse<CorporateCoupon>> GetDetails(Guid id);
        Task<AppResponse<object>> GetCorporateCouponStats(AppUser user);
        Task<AppResponse<bool>> Approve(Guid corpId, AppUser user);
        Task<AppResponse<bool>> Reject(Guid corpId, AppUser user, RejectRequestModel model);
        Task<AppResponse<bool>> Delete(Guid requestId, AppUser user);
    }
}