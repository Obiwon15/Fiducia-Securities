
using RetailCore_Securities_Management.Domain.Entities.CorporateAction;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.CorporateRedemptionFeature.Model;
using RetailCore_Securities_Management.Service.Features.CouporateActionFeatures.Model;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;

namespace RetailCore_Securities_Management.Service.Features.CouporateActionFeatures
{
    public interface IGenerateCouponService
    {
       Task GenerateCorporateCouponAsync(DateOnly dueDate);    
        
        Task<AppResponse<bool>> Delete(Guid requestId, AppUser user);
        Task GenerateCorporateCouponforAll();
        Task GenerateCustomerCouponforAll();
    }
}