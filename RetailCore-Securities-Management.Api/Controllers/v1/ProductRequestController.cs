using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;

namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    //[Authorize]
    [ApiVersion("1.0")]
    public class ProductRequestController : BaseApiController
    {
        private readonly IProductRequestService _prodRequestService;
        public ProductRequestController(IProductRequestService productRequestService) 
        {
            _prodRequestService = productRequestService;
        }

        
        [HttpGet("stats")]
        [ProducesResponseType(typeof(PagedResponse<ProductRequest>), 200)]
        public async Task<IActionResult> Stats(string filterBy, AppUser user)
        {
            var result = await _prodRequestService.GetProductRequestStats(filterBy, user);
            return Ok(result);
        }

        [HttpPost]
        [ProducesResponseType(typeof(PagedResponse<ProductRequest>), 200)]
        public async Task<IActionResult> Post([FromBody] GetProductRequestFilter filter, AppUser user)
        {
            var result = await _prodRequestService.GetProductRequests(filter, user);

            return Ok(result);
        }

        [ProducesResponseType(typeof(AppResponse<ProductRequest>), 200)]
        [HttpGet("{id}")]
        public async Task<IActionResult> Details([FromRoute] Guid id)
        {
            var result = await _prodRequestService.GetDetails(id);

            return Ok(result);
        }
    }
}
