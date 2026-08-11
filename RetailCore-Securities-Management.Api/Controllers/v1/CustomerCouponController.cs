using Asp.Versioning;
using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Api.Attributes;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.CouporateActionFeatures;
using RetailCore_Securities_Management.Service.Features.CustomerCouponFeature;
using RetailCore_Securities_Management.Service.Features.CustomerCouponFeature.Models;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioRequestFeature.Model;

namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    [ApiVersion("1.0")]
    public class CustomerCouponController : BaseApiController
    {
        private readonly ICustomerCouponservice _service;
        private readonly IGenerateCouponService _generateCorporateCoupon;

        public CustomerCouponController(ICustomerCouponservice service, IGenerateCouponService generateCorporateCoupon)
        {
            _service = service;
            _generateCorporateCoupon = generateCorporateCoupon;
        }

        [HttpPost]
        public async Task<IActionResult> GetAll([FromBody] DueCustomerCouponFilter filter)
        {
            var result = await _service.GetDueCustomerCouponPayment(filter, CurrentUser);
            return Ok(result);
        }

        [HttpPost("payment-list")]
        public async Task<IActionResult> PaymentList([FromBody] DueCouponFilter filter)
        {
            var result = await _service.GetPaymentList(filter, CurrentUser);
            return Ok(result);
        }
        [Permission(InvestmentPermissions.CREATE_CUSTOMER_PORTFOLIO)]

        [HttpPost("add-payment-request")]
        public async Task<IActionResult> Add([FromBody] CustomerCouponRequestModel model)
        {
            var result = await _service.CustomerCouponPaymentRequest(model, CurrentUser, GetBearerToken());
            return Ok(result);
        }

        [Permission(InvestmentPermissions.APPROVE_CUSTOMER_PORTFOLIO)]
        [HttpPut("approve/{id}")]
        public async Task<IActionResult> Approve([FromRoute] Guid id)
        {
            var result = await _service.ApproveRequest(id, CurrentUser, GetBearerToken());
            return Ok(result);
        }

        [HttpPost("requests")]
        public async Task<IActionResult> GetRequest([FromBody] CustomerCouponRequestFilter filter)
        {
            var result = await _service.GetRequests(filter, CurrentUser);
            return Ok(result);
        }

        [HttpGet("stats")]
        public async Task<IActionResult> Stats([FromQuery] CustomerCouponRequestFilter filter)
        {
            var result = await _service.Stats(filter, CurrentUser);
            return Ok(result);
        }

        [HttpGet("requests/stats")]
        public async Task<IActionResult> RequestStats([FromQuery] CustomerCouponRequestFilter filter)
        {
            var result = await _service.RequestStats(filter, CurrentUser);
            return Ok(result);
        }


        [HttpPost("generate")]
        [ProducesResponseType(typeof(AppResponse<object>), 200)]
        public async Task<IActionResult> Generate()
        {
            await _generateCorporateCoupon.GenerateCustomerCouponforAll();
            return Ok("generated");
        }




    }
}
