using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Api.Attributes;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.CorporateRedemptionFeature.Model;
using RetailCore_Securities_Management.Service.Features.CouporateActionFeatures;
using RetailCore_Securities_Management.Service.Features.CouporateActionFeatures.Model;

namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    public class CorporateCouponController : BaseApiController
    {
        private readonly ICorporateCouponService _service;
        private readonly IGenerateCorporateCoupon _generateCorporateCoupon;

        //private readonly IPortfolioActivityLogService _activitylogService;
        public CorporateCouponController(ICorporateCouponService service, IGenerateCorporateCoupon generateCorporateCoupon)
        {
            _service = service;
            _generateCorporateCoupon = generateCorporateCoupon;
            //_activitylogService = activitylogService;
        }

        [HttpPost]
        [ProducesResponseType(typeof(PagedResponse<IReadOnlyList<CorporateCouponModel>>), 200)]
        public async Task<IActionResult> GetAll(GetCorpRedemptionFilter filter)
        {
            var result = await _service.GetAll(filter, CurrentUser);
            return Ok(result);
        }

        [HttpGet("stats")]
        [ProducesResponseType(typeof(AppResponse<object>), 200)]
        public async Task<IActionResult> Stats()
        {
            var result = await _service.GetCorporateCouponStats(CurrentUser);
            return Ok(result);
        }


        [HttpGet("details/{id}")]
        public async Task<IActionResult> GetDetails([FromRoute] Guid id)
        {
            var result = await _service.GetDetails(id);


            return Ok(result);
        }

      

        [Permission($"{InvestmentPermissions.CREATE_INVESTMENT_PRODUCT},{InvestmentPermissions.AUTHORIZE_INVESTMENT_PRODUCT_REQUESTS}")]
        [HttpPut("approve/{id}")]
        public async Task<IActionResult> Approve([FromRoute] Guid id)
        {
            var result = await _service.Approve(id, CurrentUser,GetBearerToken());

            return Ok(result);
        }

        [HttpPost("generate")]
        [ProducesResponseType(typeof(AppResponse<object>), 200)]
        public async Task<IActionResult> Generate()
        {
            await _generateCorporateCoupon.GenerateCorporateCouponforAll();
            return Ok("generated");
        }


        //[Permission($"{InvestmentPermissions.CREATE_INVESTMENT_PRODUCT},{InvestmentPermissions.AUTHORIZE_INVESTMENT_PRODUCT_REQUESTS}")]
        //[HttpPut("reject/{id}")]
        //public async Task<IActionResult> Reject([FromRoute] Guid id, [FromBody] RejectRequestModel model)
        //{
        //    var result = await _service.Reject(id, CurrentUser, model);

        //    // Audit log implementation
        //    var status = result.Succeeded == true ? "SUCCESS" : "FAILURE";
        //    var reason = result.Succeeded == true ? "" : result.Message;


        //    return Ok(result);
        //}
    }
}
