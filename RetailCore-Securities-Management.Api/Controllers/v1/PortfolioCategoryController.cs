using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Api.Attributes;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices;
using RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices.Models;


namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    [Authorize]
    [ApiVersion("1.0")]
    public class PortfolioCategoryController : BaseApiController
    {

        private readonly IPortfolioCategoryService _service;
        private readonly IPortfolioActivityLogService _activitylogService;
        public PortfolioCategoryController(IPortfolioCategoryService service, IPortfolioActivityLogService activitylogService)
        {
            _service = service;
            _activitylogService = activitylogService;
        }


        [Permission(InvestmentPermissions.CREATE_INVESTMENT_PRODUCT)]
        [HttpPost("add")]
        public async Task<IActionResult> Add([FromBody] NewPortfolioCategoryModel model)
        {

            var result = await _service.Add(model, CurrentUser);

            return Ok(result);
        }

        [Permission(InvestmentPermissions.CREATE_INVESTMENT_PRODUCT)]
        [HttpPut("edit/{id}")]
        public async Task<IActionResult> Edit([FromBody] NewPortfolioCategoryModel model, Guid id)
        {
            var result = await _service.Edit(id, model, CurrentUser);

            return Ok(result);
        }

        [HttpPost("verify")]
        public async Task<IActionResult> Verify([FromBody] VerifyPortfolioCategoryModel model)
        {
            var result = await _service.VerifyName(model);
            return Ok(result);
        }

        [Permission($"{InvestmentPermissions.CREATE_INVESTMENT_PRODUCT},{InvestmentPermissions.VIEW_ALL_INVESTMENT_PRODUCT_RECORDS},{InvestmentPermissions.AUTHORIZE_INVESTMENT_PRODUCT_REQUESTS},{InvestmentPermissions.LIQUIDATE_INVESTMENT},{InvestmentPermissions.BOOK_INVESTMENT},{InvestmentPermissions.LIQUIDATE_INVESTMENT},{InvestmentPermissions.AUTHORIZE_INVESTMENT_MANAGEMENT_REQUESTS}")]
        [HttpPost]
        [ProducesResponseType(typeof(PagedResponse<PortfolioCategory>), 200)]
        public async Task<IActionResult> GetProduct([FromBody] GetPortfolioFilters filter)
        {
            var result = await _service.GetAll(filter, CurrentUser);

            return Ok(result);
        }

        [HttpGet("stats")]
        [ProducesResponseType(typeof(AppResponse<object>), 200)]
        public async Task<IActionResult> Stats([FromQuery] string filterBy, Portfolio_Type_Category? category)
        {
            var result = await _service.GetStats(filterBy,category, CurrentUser);
            return Ok(result);
        }

        [HttpGet("activitylog/{portfolioCategoryId}")]
        public async Task<IActionResult> GetLogs(Guid portfolioCategoryId)
        {
            var result = await _activitylogService.GetLogbyPortfolioCategoryId(portfolioCategoryId);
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
