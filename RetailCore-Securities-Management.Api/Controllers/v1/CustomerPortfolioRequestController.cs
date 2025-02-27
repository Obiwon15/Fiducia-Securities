using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Api.Attributes;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature.Model;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioRequestFeature;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices.Models;

namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    public class CustomerPortfolioRequestController : BaseApiController
    {
        private readonly ICustomerPortfolioRequestService _service;
        //private readonly IPortfolioActivityLogService _activitylogService;
        public CustomerPortfolioRequestController(ICustomerPortfolioRequestService service)
        {
            _service = service;
            //_activitylogService = activitylogService;
        }


        [HttpGet("stats")]
        [ProducesResponseType(typeof(AppResponse<object>), 200)]
        public async Task<IActionResult> Stats(string filterBy, AppUser user)
        {
            var result = await _service.GetStats(filterBy, user);
            return Ok(result);
        }

        [HttpPost]
        [ProducesResponseType(typeof(PagedResponse<CustomerPortfolioRequest>), 200)]
        public async Task<IActionResult> Post([FromBody] GetCustomerPortfolioFilter filter, AppUser user)
        {
            var result = await _service.GetAll(filter, user);

            return Ok(result);
        }

        [ProducesResponseType(typeof(AppResponse<CustomerPortfolioRequest>), 200)]
        [HttpGet("{id}")]
        public async Task<IActionResult> Details([FromRoute] Guid id)
        {
            var result = await _service.GetDetails(id);

            return Ok(result);
        }
    }
}
