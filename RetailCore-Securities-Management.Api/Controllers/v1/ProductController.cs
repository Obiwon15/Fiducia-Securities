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
   // [Authorize]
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


        [Permission(InvestmentPermissions.CREATE_INVESTMENT_PRODUCT)]
        [HttpPost("add")]
        public async Task<IActionResult> Add([FromBody] NewProductModel model)
        {
          
            var result = await _service.AddProduct(model, CurrentUser);
            
            return Ok(result);
        }

        [Permission(InvestmentPermissions.CREATE_INVESTMENT_PRODUCT)]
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

        [Permission($"{InvestmentPermissions.CREATE_INVESTMENT_PRODUCT},{InvestmentPermissions.VIEW_ALL_INVESTMENT_PRODUCT_RECORDS},{InvestmentPermissions.AUTHORIZE_INVESTMENT_PRODUCT_REQUESTS},{InvestmentPermissions.LIQUIDATE_INVESTMENT},{InvestmentPermissions.BOOK_INVESTMENT},{InvestmentPermissions.LIQUIDATE_INVESTMENT},{InvestmentPermissions.AUTHORIZE_INVESTMENT_MANAGEMENT_REQUESTS}")]
        [HttpPost]
        [ProducesResponseType(typeof(PagedResponse<Product>), 200)]
        public async Task<IActionResult> GetProduct([FromBody] GetProductFilters filter)
        {
            var result = await _service.GetProducts(filter, CurrentUser);             

            return Ok(result);
        }

        [HttpGet("stats")]
        [ProducesResponseType(typeof(AppResponse<object>), 200)]
        public async Task<IActionResult> Stats([FromQuery] string filterBy)
        {
            var result = await _service.GetProductStats(filterBy, CurrentUser);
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

        //[Permission(InvestmentPermissions.CREATE_INVESTMENT_PRODUCT)]
        //[HttpPut("reactivate/{id}")]
        //public async Task<IActionResult> Reactivate([FromBody] ReactivationModel model)
        //{
        //    var result = await _service.Activation(model.Id, model.RecentlyUpdatedMeta, CurrentUser);

        //    // Audit log implementation
        //    var status = result.status == true ? "SUCCESS" : "FAILURE";           

        //    return Ok(result);
        //}
    }
}
