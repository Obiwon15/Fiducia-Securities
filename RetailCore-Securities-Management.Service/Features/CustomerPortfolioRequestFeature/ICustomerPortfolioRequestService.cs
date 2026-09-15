using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature.Model;
using RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices.Models;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.CustomerPortfolioRequestFeature
{
    public interface ICustomerPortfolioRequestService
    {
        Task<AppResponse<bool>> ApproveRequest(Guid requestId, AppUser user);
        Task<AppResponse<bool>> ApproveSubAccountRequest(Guid requestId, AppUser user);
        Task<AppResponse<bool>> RejectSubAccountRequest(Guid requestId, AppUser user, RejectRequestModel model);
        Task<AppResponse<bool>> Delete(Guid requestId, AppUser user);
        Task<PagedResponse<IReadOnlyList<CustomerPortfolioRequest>>> GetAll(GetCustomerPortfolioFilter filter, AppUser user);
        Task<AppResponse<CustomerPortfolioRequest>> GetDetails(Guid id);
        Task<AppResponse<object>> GetStats(GetCustomerPortfolioFilter filter, AppUser user);
        Task<AppResponse<bool>> RejectRequest(Guid requestId, AppUser user, RejectRequestModel model);
    }
}
