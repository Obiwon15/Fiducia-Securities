using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Api.Attributes;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.SubPortfolioFeature;
using RetailCore_Securities_Management.Service.Features.SubPortfolioFeature.Models;

namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    [Authorize]
    [ApiVersion("1.0")]
    public class SubPortfolioController : BaseApiController
    {
        private readonly ISubPortfolioService _service;

        public SubPortfolioController(ISubPortfolioService service)
        {
            _service = service;
        }

        [HttpPost("add")]
        [ProducesResponseType(typeof(AppResponse<Guid>), 200)]
        public async Task<IActionResult> Add([FromBody] CreateSubPortfolioModel model)
        {
            var result = await _service.CreateSubPortfolio(model, CurrentUser);
            return Ok(result);
        }

        [HttpPut("edit/{id}")]
        [ProducesResponseType(typeof(AppResponse<Guid>), 200)]
        public async Task<IActionResult> Edit([FromBody] UpdateSubPortfolioModel model, [FromRoute] Guid id)
        {
            var result = await _service.UpdateSubPortfolio(id, model, CurrentUser);
            return Ok(result);
        }

        [HttpDelete("{id}")]
        [ProducesResponseType(typeof(AppResponse<bool>), 200)]
        public async Task<IActionResult> Delete([FromRoute] Guid id)
        {
            var result = await _service.DeleteSubPortfolio(id, CurrentUser);
            return Ok(result);
        }

        [HttpPut("activate/{id}")]
        [ProducesResponseType(typeof(AppResponse<bool>), 200)]
        public async Task<IActionResult> Activate([FromRoute] Guid id)
        {
            var result = await _service.ActivateSubPortfolio(id, CurrentUser);
            return Ok(result);
        }

        [HttpPut("deactivate/{id}")]
        [ProducesResponseType(typeof(AppResponse<bool>), 200)]
        public async Task<IActionResult> Deactivate([FromRoute] Guid id)
        {
            var result = await _service.DeactivateSubPortfolio(id, CurrentUser);
            return Ok(result);
        }

        [HttpGet("{id}")]
        [ProducesResponseType(typeof(AppResponse<SubPortfolioDetailsModel>), 200)]
        public async Task<IActionResult> GetById([FromRoute] Guid id)
        {
            var result = await _service.GetSubPortfolioById(id);
            return Ok(result);
        }

        [HttpGet("list")]
        [ProducesResponseType(typeof(AppResponse<PagedResponse<SubPortfolioDetailsModel>>), 200)]
        public async Task<IActionResult> GetSubPortfolios([FromBody] SubPortfolioFilterModel filter)
        {
            var result = await _service.GetSubPortfolios(filter);
            return Ok(result);
        }

        [HttpPost("verify-code")]
        [ProducesResponseType(typeof(AppResponse<bool>), 200)]
        public async Task<IActionResult> VerifyCode([FromBody] VerifySubPortfolioCodeModel model)
        {
            var result = await _service.VerifyCodeUnique(model.SubPortfolioCode, model.ExcludeId);
            return Ok(result);
        }

        [HttpGet("by-portfolioCategory/{portfolioCategory}")]
        [ProducesResponseType(typeof(AppResponse<List<SubPortfolioDetailsModel>>), 200)]
        public async Task<IActionResult> GetByClassification([FromRoute] Portfolio_Type_Category portfolioCategory)
        {
            var result = await _service.GetSubPortfoliosByClassification(portfolioCategory);
            return Ok(result);
        }

        [HttpGet("categories")]
        [ProducesResponseType(typeof(AppResponse<List<string>>), 200)]
        public IActionResult GetCategories()
        {
            var categories = Enum.GetValues(typeof(Portfolio_Type_Category))
                .Cast<Portfolio_Type_Category>()
                .Select(e => e.ToString())
                .ToList();
            return Ok(new AppResponse<List<string>>(categories, "Portfolio categories retrieved successfully", null));
        }
    }

    public class VerifySubPortfolioCodeModel
    {
        public string SubPortfolioCode { get; set; }
        public Guid? ExcludeId { get; set; }
    }
}

