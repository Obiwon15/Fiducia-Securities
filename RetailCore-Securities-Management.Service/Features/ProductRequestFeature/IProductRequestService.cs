using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.ProductFeature.Models;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.ProductRequestFeature
{
    public interface IProductRequestService
    {
        Task<AppResponse<object>> GetProductRequestStats(GetProductRequestFilter filter, AppUser user);
        Task<PagedResponse<IReadOnlyList<ProductRequest>>> GetProductRequests(GetProductRequestFilter filter, AppUser user);
        Task<AppResponse<ProductRequest>> GetDetails(Guid id);
        Task<FileContentResult> DownloadProductRequestsCsv(GetProductRequestFilter filter, AppUser user);
        Task<AppResponse<bool>> Delete(Guid requestId, AppUser user);
        Task<AppResponse<bool>> ApproveRequest(Guid requestId, AppUser user);
        Task<AppResponse<bool>> RejectRequest(Guid requestId, AppUser user, RejectRequestModel model);
    }
}
