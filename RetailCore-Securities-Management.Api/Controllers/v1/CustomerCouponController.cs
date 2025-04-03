using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Service.Features.CustomerCouponFeature;
using RetailCore_Securities_Management.Service.Features.CustomerCouponFeature.Models;

namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    [ApiVersion("1.0")]
    public class CustomerCouponController : BaseApiController
    {
        private readonly ICustomerCouponservice _service;

        public CustomerCouponController(ICustomerCouponservice service)
        {
            _service = service;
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

        [HttpPost("add-payment-request")]
        public async Task<IActionResult> Add([FromBody] CustomerCouponRequestModel model)
        {
            var result = await _service.CustomerCouponPaymentRequest(model, CurrentUser, GetBearerToken());
            return Ok(result);
        }

        [HttpPut("approve/{id}")]
        public async Task<IActionResult> Approve([FromRoute] Guid id)
        {
            var result = await _service.ApproveRequest(id, CurrentUser, GetBearerToken());
            return Ok(result);
        }


    }
}
