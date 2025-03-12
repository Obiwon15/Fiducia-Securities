using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Api.Attributes;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature.Model;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioRequestFeature;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices.Models;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;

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
        public async Task<IActionResult> Stats(string filterBy)
        {
            var result = await _service.GetStats(filterBy, CurrentUser);
            return Ok(result);
        }

        [HttpPost]
        [ProducesResponseType(typeof(PagedResponse<CustomerPortfolioRequest>), 200)]
        public async Task<IActionResult> Post([FromBody] GetCustomerPortfolioFilter filter)
        {
            var result = await _service.GetAll(filter, CurrentUser);

            return Ok(result);
        }

        [ProducesResponseType(typeof(AppResponse<CustomerPortfolioRequest>), 200)]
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

        //[Permission($"{InvestmentPermissions.CREATE_INVESTMENT_PRODUCT},{InvestmentPermissions.AUTHORIZE_INVESTMENT_PRODUCT_REQUESTS}")]
        //[HttpPost("approve-subaccount")]
        //public async Task<IActionResult> ApproveSubAccount([FromBody] ApproveSubAccountModel model, AppUser user)
        //{

        //    var response = await _service.ApproveSubAccount(model, user);
        //    return Ok(response);
        //}

        [Permission($"{InvestmentPermissions.CREATE_INVESTMENT_PRODUCT},{InvestmentPermissions.AUTHORIZE_INVESTMENT_PRODUCT_REQUESTS}")]
        [HttpPut("delete/{id}")]
        public async Task<IActionResult> Reject([FromRoute] Guid id)
        {
            var result = await _service.Delete(id, CurrentUser);

            // Audit log implementation
            var status = result.Succeeded == true ? "SUCCESS" : "FAILURE";
            var reason = result.Succeeded == true ? "" : result.Message;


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
    }
}
