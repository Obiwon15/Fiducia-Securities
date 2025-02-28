using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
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
        public async Task<IActionResult> Stats(string filterBy, AppUser user)
        {
            var result = await _service.GetStats(filterBy, user);
            return Ok(result);
        }

        [HttpPost]
        [ProducesResponseType(typeof(PagedResponse<PortfolioCategoryRequest>), 200)]
        public async Task<IActionResult> Post([FromBody] GetPortfolioFilters filter, AppUser user)
        {
            var result = await _service.GetAll(filter, user);

            return Ok(result);
        }

        [ProducesResponseType(typeof(AppResponse<PortfolioCategoryRequest>), 200)]
        [HttpGet("{id}")]
        public async Task<IActionResult> Details([FromRoute] Guid id)
        {
            var result = await _service.GetDetails(id);

            return Ok(result);
        }
    }
}
