using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.CorporateRedemption;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.CorporateRedemptionFeature.Model;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature.Model;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.CorporateRedemptionFeature
{
    public interface ICorpRedemptionService
    {
        Task<AppResponse<CorporateRedemption>> AddCorporateRedemption(CorpRedemptionModel model, AppUser user);
        Task<AppResponse<bool>> EditCorporateRedemption(Guid corpId, CorpRedemptionModel model, AppUser user);
        Task<PagedResponse<IReadOnlyList<CorporateRedemption>>> GetAll(GetCorpRedemptionFilter filter, AppUser user);
        Task<AppResponse<CorporateRedemption>> GetDetails(Guid id);
        Task<AppResponse<object>> GetCorporateRedemptionStats(AppUser user);

        Task<AppResponse<bool>> Approve(Guid corpId, AppUser user);
        Task<AppResponse<bool>> Delete(Guid requestId, AppUser user);
        Task<AppResponse<bool>> Reject(Guid corpId, AppUser user, RejectRequestModel model);
    }
}
