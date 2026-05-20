using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Api.Attributes;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.CustomerTradeGLMappingFeature;
using RetailCore_Securities_Management.Service.Features.CustomerTradeGLMappingFeature.Models;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;

namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    [Authorize]
    [ApiVersion("1.0")]
    public class CustomerTradeGLMappingRequestController : BaseApiController
    {
        private readonly ICustomerTradeGLMappingRequestService _service;

        public CustomerTradeGLMappingRequestController(ICustomerTradeGLMappingRequestService service)
        {
            _service = service;
        }

        [HttpGet("stats")]
        [ProducesResponseType(typeof(AppResponse<object>), 200)]
        public async Task<IActionResult> Stats([FromQuery] string filterBy)
        {
            var result = await _service.GetStats(filterBy, CurrentUser);
            return Ok(result);
        }

        [HttpPost]
        [ProducesResponseType(typeof(PagedResponse<CustomerTradeGLMappingRequest>), 200)]
        public async Task<IActionResult> GetAll([FromBody] GetCustomerTradeGLMappingFilters filter)
        {
            var result = await _service.GetAll(filter, CurrentUser);
            return Ok(result);
        }

        [HttpGet("{id}")]
        [ProducesResponseType(typeof(AppResponse<CustomerTradeGLMappingRequest>), 200)]
        public async Task<IActionResult> Details([FromRoute] Guid id)
        {
            var result = await _service.GetDetails(id);
            return Ok(result);
        }

        [Permission(InvestmentPermissions.APPROVE_CUSTOMER_TRADE_GL_MAPPING)]
        [HttpPut("approve/{id}")]
        public async Task<IActionResult> Approve([FromRoute] Guid id)
        {
            var result = await _service.ApproveRequest(id, CurrentUser);
            return Ok(result);
        }

        [Permission(InvestmentPermissions.APPROVE_CUSTOMER_TRADE_GL_MAPPING)]
        [HttpPut("reject/{id}")]
        public async Task<IActionResult> Reject([FromRoute] Guid id, [FromBody] RejectRequestModel model)
        {
            var result = await _service.RejectRequest(id, CurrentUser, model);
            return Ok(result);
        }

        [Permission(InvestmentPermissions.CREATE_CUSTOMER_TRADE_GL_MAPPING)]
        [HttpDelete("delete/{id}")]
        public async Task<IActionResult> Delete([FromRoute] Guid id)
        {
            var result = await _service.Delete(id, CurrentUser);
            return Ok(result);
        }
    }
}
