using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.SubPortfolioFeature.Models;

namespace RetailCore_Securities_Management.Service.Features.SubPortfolioFeature
{
    public interface ISubPortfolioRequestService
    {
        Task<AppResponse<Guid>> CreateRequest(CreateSubPortfolioModel model, AppUser user, string token);
        Task<AppResponse<Guid>> CreateUpdateRequest(Guid subPortfolioId, UpdateSubPortfolioModel model, AppUser user, string token);
        Task<AppResponse<Guid>> CreateDeactivationRequest(Guid subPortfolioId, DeactivateSubPortfolioModel model, AppUser user, string token);
        Task<AppResponse<bool>> ApproveOrRejectRequest(Guid requestId, AppUser user, string token, ApproveRejectRequestModel model);
        Task<AppResponse<bool>> Delete(Guid requestId, AppUser user);
        Task<AppResponse<Guid>> WithdrawRequest(Guid requestId, AppUser user);
        Task<AppResponse<SubPortfolioRequestDetailsModel>> GetDetails(string requestId);
        Task<AppResponse<SubPortfolioRequestListResponse>> GetAll(GetSubPortfolioRequestFilter filter, AppUser user);
    }
}

