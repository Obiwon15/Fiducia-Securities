using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Api.Attributes;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.CustomerTradeGLMappingFeature;
using RetailCore_Securities_Management.Service.Features.CustomerTradeGLMappingFeature.Models;

namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    [Authorize]
    [ApiVersion("1.0")]
    public class CustomerTradeGLMappingController : BaseApiController
    {
        private readonly ICustomerTradeGLMappingService _service;
        private readonly ISecurityActivityLogService _activitylogService;

        public CustomerTradeGLMappingController(
            ICustomerTradeGLMappingService service,
            ISecurityActivityLogService activitylogService)
        {
            _service = service;
            _activitylogService = activitylogService;
        }

        [Permission(InvestmentPermissions.CREATE_PORTFOLIO_MAPPING)]
        [HttpPost("add")]
        public async Task<IActionResult> Add([FromBody] NewCustomerTradeGLMappingModel model)
        {
            var result = await _service.Add(model, CurrentUser);
            return Ok(result);
        }

        [Permission(InvestmentPermissions.CREATE_PORTFOLIO_MAPPING)]
        [HttpPut("edit/{id}")]
        public async Task<IActionResult> Edit([FromBody] NewCustomerTradeGLMappingModel model, Guid id)
        {
            var result = await _service.Edit(id, model, CurrentUser);
            return Ok(result);
        }

        [HttpPost("verify")]
        public async Task<IActionResult> Verify([FromBody] VerifyCustomerTradeGLMappingModel model)
        {
            var result = await _service.VerifyDuplicate(model);
            return Ok(result);
        }

        [Permission($"{InvestmentPermissions.CREATE_PORTFOLIO_MAPPING},{InvestmentPermissions.APPROVE_PORTFOLIO_MAPPING}")]
        [HttpPost]
        [ProducesResponseType(typeof(PagedResponse<CustomerTradeGLMapping>), 200)]
        public async Task<IActionResult> GetAll([FromBody] GetCustomerTradeGLMappingFilters filter)
        {
            var result = await _service.GetAll(filter, CurrentUser);
            return Ok(result);
        }

        [HttpGet("stats")]
        [ProducesResponseType(typeof(AppResponse<object>), 200)]
        public async Task<IActionResult> Stats([FromQuery] GetCustomerTradeGLMappingFilters filter)
        {
            var result = await _service.GetStats(filter, CurrentUser);
            return Ok(result);
        }

        [HttpGet("activitylog/{mappingId}")]
        public async Task<IActionResult> GetActivityLog(Guid mappingId)
        {
            var result = await _activitylogService.GetLogBySecurityBookingId(mappingId);
            return Ok(result);
        }

        [HttpGet("details/{id}")]
        public async Task<IActionResult> GetDetails([FromRoute] Guid id)
        {
            var result = await _service.GetDetails(id);
            return Ok(result);
        }
    }
}
