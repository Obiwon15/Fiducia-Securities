using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Api.Attributes;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.ProductFeature;
using RetailCore_Securities_Management.Service.Features.ProductFeature.Models;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;

namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    [Authorize]
    [ApiVersion("1.0")]
    public class ProductController : BaseApiController
    {

        private readonly IProductService _service;
        private readonly IProductActivityLog _activitylogService;
        public ProductController(IProductService service, IProductActivityLog activitylogService)
        {
            _service = service;
            _activitylogService = activitylogService;
        }


        [Permission(InvestmentPermissions.CREATE_SECURITIES)]
        [HttpPost("add")]
        public async Task<IActionResult> Add([FromBody] NewProductModel model)
        {
            var result = await _service.AddProduct(model, CurrentUser);
            
            return Ok(result);
        }

       // [Permission(InvestmentPermissions.CREATE_SECURITIES)]
        [Permission($"{InvestmentPermissions.CREATE_SECURITIES},{InvestmentPermissions.VIEW_ALL_SECURITIES}")]
        [HttpPut("edit/{id}")]
        public async Task<IActionResult> Edit([FromBody] NewProductModel model, Guid id)
        {
            var result = await _service.EditProduct(id,model, CurrentUser);          

            return Ok(result);
        }

        [HttpPost("verify-name")]
        public async Task<IActionResult> Verify([FromBody] VerifyNameModel model)
        {
            var result = await _service.VerifyName(model);
            return Ok(result);
        }

        [HttpPost("verify-maturity-date")]
        public async Task<IActionResult> VerifyMaturityDate([FromBody] VerifyMaturityDateModel model)
        {
            var result = await _service.VerifyMaturityDate(model);
            return Ok(result);
        }

        [Permission($"{InvestmentPermissions.CREATE_SECURITIES},{InvestmentPermissions.VIEW_ALL_SECURITIES}")]
        [HttpPost]
        [ProducesResponseType(typeof(PagedResponse<Product>), 200)]
        public async Task<IActionResult> GetProducts([FromBody] GetProductFilters filter)
        {
            var result = await _service.GetProducts(filter, CurrentUser);             

            return Ok(result);
        }

        [HttpGet("stats")]
        [ProducesResponseType(typeof(AppResponse<object>), 200)]
        public async Task<IActionResult> Stats([FromQuery] GetProductFilters filter)
        {
            var result = await _service.GetProductStats(filter, CurrentUser);
            return Ok(result);
        }

        [HttpGet("activitylog/{productId}")]
        public async Task<IActionResult> GetLogs(Guid productId)
        {
            var result = await _activitylogService.GetLogbyProductId(productId);
            return Ok(result);
        }

        [HttpGet("details/{id}")]
        public async Task<IActionResult> GetDetails([FromRoute]Guid id)
        {
            var result = await _service.GetProductDetails(id);
       

            return Ok(result);
        }

        [Permission(InvestmentPermissions.CREATE_INVESTMENT_PRODUCT)]
        [HttpPut("deactivate")]
        public async Task<IActionResult> Deactivate([FromBody] DeactivationRequestModel model)
        {
            var result = await _service.Deactivation(model, CurrentUser);

            return Ok(result);
        }

        [Permission(InvestmentPermissions.CREATE_INVESTMENT_PRODUCT)]
        [HttpPut("reactivate/{id}")]
        public async Task<IActionResult> Reactivate([FromBody] ReactivationModel model)
        {
            var result = await _service.Activation(model.Id, model.RecentlyUpdatedMeta, CurrentUser);
             
            return Ok(result);
        }
    }
}
