using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Api.Attributes;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using RetailCore_Securities_Management.Service.Features.MarkToMarketFeature;
using RetailCore_Securities_Management.Service.Features.MarkToMarketFeature.Model;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;

namespace RetailCore_Securities_Management.Api.Controllers
{
    public class MarkToMarketController : BaseApiController
    {
        public IMarkToMarketService _markToMarketService { get; set; }
        public MarkToMarketController(IMarkToMarketService markToMarketService)
        {
            _markToMarketService = markToMarketService;
        }

        //[Permission(InvestmentPermissions.CREATE_PURCHASE_AND_SALE_SECURITIES)]
        [HttpPost("add")]
        public async Task<IActionResult> Add([FromBody] MarkToMarketSecuritiesModel model)
        {
            var result = await _markToMarketService.UpdatePriceMTM(model, CurrentUser);
            return Ok(result);
        }

        //[Permission($"{InvestmentPermissions.APPROVE_SECURITIES}")]
        [HttpPut("approve/{id}")]
        public async Task<IActionResult> Approve([FromRoute] Guid id)
        {
            var result = await _markToMarketService.ApproveRequest(id, CurrentUser);

            return Ok(result);
        }

        [HttpPost("simulate")]
        public async Task<IActionResult> Simulate([FromBody] List<MarkToMarketModel> model)
        {
            var result = await _markToMarketService.SimulateMtmSecurities(model);
            return Ok(result);
        }

        [HttpPost("get-all")]
        public async Task<IActionResult> GetAll([FromBody] MarkToMarketFilter filter)
        {
            var result = await _markToMarketService.GetMtmSecurities(filter);
            return Ok(result);
        }

        //[HttpPost("get-securiy-bookings")]
        //public async Task<IActionResult> GetSecurityBookings([FromBody] MarkToMarketFilter filter)
        //{
        //    var result = await _markToMarketService.get(filter);
        //    return Ok(result);
        //}
    }
}
