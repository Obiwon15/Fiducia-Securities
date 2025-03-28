using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Api.Attributes;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature.Model;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature;
using RetailCore_Securities_Management.Service.Features.CorporateRedemptionFeature;
using RetailCore_Securities_Management.Service.Features.CorporateRedemptionFeature.Model;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;

namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    public class CorporateRedemptionController : BaseApiController
    {
        private readonly ICorpRedemptionService _service;
        //private readonly IPortfolioActivityLogService _activitylogService;
        public CorporateRedemptionController(ICorpRedemptionService service)
        {
            _service = service;
            //_activitylogService = activitylogService;
        }


        [Permission(InvestmentPermissions.CREATE_INVESTMENT_PRODUCT)]
        [HttpPost("add")]
        public async Task<IActionResult> Add([FromBody] CorpRedemptionModel model)
        {

            var result = await _service.AddCorporateRedemption(model, CurrentUser);

            return Ok(result);
        }

        [Permission(InvestmentPermissions.CREATE_INVESTMENT_PRODUCT)]
        [HttpPut("edit/{id}")]
        public async Task<IActionResult> Edit([FromBody] CorpRedemptionModel model, Guid id)
        {
            var result = await _service.EditCorporateRedemption(id, model, CurrentUser);

            return Ok(result);
        }


        [Permission($"{InvestmentPermissions.CREATE_INVESTMENT_PRODUCT},{InvestmentPermissions.VIEW_ALL_INVESTMENT_PRODUCT_RECORDS},{InvestmentPermissions.AUTHORIZE_INVESTMENT_PRODUCT_REQUESTS},{InvestmentPermissions.LIQUIDATE_INVESTMENT},{InvestmentPermissions.BOOK_INVESTMENT},{InvestmentPermissions.LIQUIDATE_INVESTMENT},{InvestmentPermissions.AUTHORIZE_INVESTMENT_MANAGEMENT_REQUESTS}")]
        [HttpPost]
        [ProducesResponseType(typeof(PagedResponse<CustomerPortfolio>), 200)]
        public async Task<IActionResult> GetAll([FromBody] GetCorpRedemptionFilter filter)
        {
            var result = await _service.GetAll(filter, CurrentUser);

            return Ok(result);
        }

        [HttpGet("stats")]
        [ProducesResponseType(typeof(AppResponse<object>), 200)]
        public async Task<IActionResult> Stats(AppUser user)
        {
            var result = await _service.GetCorporateRedemptionStats(CurrentUser);
            return Ok(result);
        }


        [HttpGet("details/{id}")]
        public async Task<IActionResult> GetDetails([FromRoute] Guid id)
        {
            var result = await _service.GetDetails(id);


            return Ok(result);
        }

        [Permission(InvestmentPermissions.CREATE_INVESTMENT_PRODUCT)]
        [HttpPut("delete/{id}")]
        public async Task<IActionResult> Delete( Guid id, AppUser user)
        {
            var result = await _service.Delete(id, user);

            return Ok(result);
        }

        [Permission($"{InvestmentPermissions.CREATE_INVESTMENT_PRODUCT},{InvestmentPermissions.AUTHORIZE_INVESTMENT_PRODUCT_REQUESTS}")]
        [HttpPut("approve/{id}")]
        public async Task<IActionResult> Approve([FromRoute] Guid id)
        {
            var result = await _service.Approve(id, CurrentUser);

            return Ok(result);
        }

       

        [Permission($"{InvestmentPermissions.CREATE_INVESTMENT_PRODUCT},{InvestmentPermissions.AUTHORIZE_INVESTMENT_PRODUCT_REQUESTS}")]
        [HttpPut("reject/{id}")]
        public async Task<IActionResult> Reject([FromRoute] Guid id, [FromBody] RejectRequestModel model)
        {
            var result = await _service.Reject(id, CurrentUser, model);

            // Audit log implementation
            var status = result.Succeeded == true ? "SUCCESS" : "FAILURE";
            var reason = result.Succeeded == true ? "" : result.Message;


            return Ok(result);
        }
    }
}
