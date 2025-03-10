using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Api.Attributes;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryRequestServices;
using RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices.Models;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;

namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    [ApiVersion("1.0")]
    public class PortfolioCategoryRequestController : BaseApiController
    {
        private readonly IPortfolioCategoryRequestService _service;
        public PortfolioCategoryRequestController(IPortfolioCategoryRequestService service)
        {
            _service = service;
        }

        [HttpGet("stats")]
        [ProducesResponseType(typeof(AppResponse<object>), 200)]
        public async Task<IActionResult> Stats(string filterBy, Portfolio_Type_Category? category)
        {
            var result = await _service.GetStats(filterBy,category, CurrentUser);
            return Ok(result);
        }

        [HttpPost]
        [ProducesResponseType(typeof(PagedResponse<PortfolioCategoryRequest>), 200)]
        public async Task<IActionResult> Post([FromBody] GetPortfolioFilters filter)
        {
            var result = await _service.GetAll(filter, CurrentUser);

            return Ok(result);
        }

        [ProducesResponseType(typeof(AppResponse<PortfolioCategoryRequest>), 200)]
        [HttpGet("{id}")]
        public async Task<IActionResult> Details([FromRoute] Guid id)
        {
            var result = await _service.GetDetails(id);

            return Ok(result);
        }

        [Permission($"{InvestmentPermissions.CREATE_INVESTMENT_PRODUCT},{InvestmentPermissions.AUTHORIZE_INVESTMENT_PRODUCT_REQUESTS}")]
        [HttpPut("approve/{id}")]
        public async Task<IActionResult> Approve([FromRoute] Guid id)
        {
            var result = await _service.ApproveRequest(id, CurrentUser);

            return Ok(result);
        }

        [Permission($"{InvestmentPermissions.CREATE_INVESTMENT_PRODUCT},{InvestmentPermissions.AUTHORIZE_INVESTMENT_PRODUCT_REQUESTS}")]
        [HttpPut("reject/{id}")]
        public async Task<IActionResult> Reject([FromRoute] Guid id, [FromBody] RejectRequestModel model)
        {
            var result = await _service.RejectRequest(id, CurrentUser, model);

            // Audit log implementation
            var status = result.Succeeded == true ? "SUCCESS" : "FAILURE";
            var reason = result.Succeeded == true ? "" : result.Message;


            return Ok(result);
        }

     //   [Permission($"{InvestmentPermissions.CREATE_INVESTMENT_PRODUCT},{InvestmentPermissions.AUTHORIZE_INVESTMENT_PRODUCT_REQUESTS}")]
        [HttpDelete("delete/{id}")]
        public async Task<IActionResult> Delete([FromRoute] Guid id)
        {
            var result = await _service.Delete(id, CurrentUser);

            // Audit log implementation
            var status = result.Succeeded == true ? "SUCCESS" : "FAILURE";
            var reason = result.Succeeded == true ? "" : result.Message;


            return Ok(result);
        }
    }
}
