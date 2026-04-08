using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.MarkToMarketFeature.Model;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.MarkToMarketFeature
{
    public interface IMarkToMarketService
    {
        Task<AppResponse<Guid>> UpdatePriceMTM(MarkToMarketSecuritiesModel model, AppUser user);
        Task<AppResponse<List<MarkToMarketInstrument>>> SimulateMtmSecurities(List<MarkToMarketModel> model);
        Task<AppResponse<bool>> ApproveRequest(Guid requestId, AppUser user, string token = null);
        Task<AppResponse<bool>> RejectRequest(Guid requestId, AppUser user, RejectRequestModel model);
        Task<PagedResponse<IReadOnlyList<MarkToMarketInstrument>>> GetMtmSecurities(MarkToMarketFilter filter);
        Task<AppResponse<object>> GetStats(string filterBy, ProductType? productType, AppUser user);
        Task<PagedResponse<IReadOnlyList<MarkToMarketRequest>>> GetMtmRequests(MarkToMarketFilter filter);
        Task<AppResponse<MarkToMarketRequest>> GetMtmRequest(Guid requestId);
        Task<AppResponse<object>> RequestStats(string filterBy, ProductType? productType, AppUser user);
        Task<AppResponse<bool>> Delete(Guid requestId, AppUser user);
        Task<AppResponse<MtmValidationResult>> RunValidation(MarkToMarketSecuritiesModel model);
    }
}
