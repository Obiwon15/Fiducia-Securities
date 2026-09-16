using Asp.Versioning;
using DocumentFormat.OpenXml.Office2010.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Api.Attributes;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature.Model;

namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    [Authorize]
    [ApiVersion("1.0")]
    public class CustomerPortfolioController : BaseApiController
    {
        private readonly ICustomerPortfolioService _service;
        private readonly IPortfolioActivityLogService _activitylogService;

        public CustomerPortfolioController(ICustomerPortfolioService service, IPortfolioActivityLogService activitylogService)
        {
            _service = service;
            _activitylogService = activitylogService;
        }


        [Permission(InvestmentPermissions.CREATE_CUSTOMER_PORTFOLIO)]
        [HttpPost("add")]
        public async Task<IActionResult> Add([FromBody] CustomerPortfolioModel model)
        {

            var result = await _service.AddCustomerPortfolio(model, CurrentUser);

            return Ok(result);
        }

        [Permission(InvestmentPermissions.CREATE_CUSTOMER_PORTFOLIO)]
        [HttpPost("subaccount/add")]
        public async Task<IActionResult> AddSubAccount([FromBody] AddSubAccountModel model)
        {
            var result = await _service.AddSubAccount(model, CurrentUser);

            return Ok(result);
        }

        [Permission(InvestmentPermissions.CREATE_CUSTOMER_PORTFOLIO)]
        [HttpPut("edit/{id}")]
        public async Task<IActionResult> Edit([FromBody] CustomerPortfolioModel model, Guid id)
        {
            var result = await _service.EditCustomerPortfolio(id, model, CurrentUser);

            return Ok(result);
        }

        [HttpPost("verify")]
        public async Task<IActionResult> Verify([FromBody] VerifyCustomerPortfolioModel model)
        {
            var result = await _service.VerifyCustomerName(model);
            return Ok(result);
        }

        [Permission($"{InvestmentPermissions.CREATE_CUSTOMER_PORTFOLIO},{InvestmentPermissions.APPROVE_CUSTOMER_PORTFOLIO}")]
        [HttpPost]
        [ProducesResponseType(typeof(PagedResponse<CustomerPortfolio>), 200)]
        public async Task<IActionResult> GetProduct([FromBody] GetCustomerPortfolioFilter filter)
        {
            var result = await _service.GetAll(filter, CurrentUser);

            return Ok(result);
        }
        [Permission($"{InvestmentPermissions.CREATE_CUSTOMER_PORTFOLIO},{InvestmentPermissions.APPROVE_CUSTOMER_PORTFOLIO}")]
        [HttpGet("stats")]
        [ProducesResponseType(typeof(AppResponse<object>), 200)]
        public async Task<IActionResult> Stats([FromQuery] GetCustomerPortfolioFilter filter)
        {
            var result = await _service.GetStats(filter, CurrentUser);
            return Ok(result);
        }

        [HttpGet("activitylog/{portfolioId}")]
        public async Task<IActionResult> GetLogs([FromRoute] Guid portfolioId)
        {
            var result = await _activitylogService.GetLogByCustomerPortfolioId(portfolioId);
            return Ok(result);
        }

        [HttpGet("details/{id}")]
        public async Task<IActionResult> GetDetails([FromRoute] Guid id)
        {
            var result = await _service.GetDetails(id);


            return Ok(result);
        }

        [HttpGet("subaccountdetail/{id}")]
        public async Task<IActionResult> GetSubAccountDetails([FromRoute] Guid id)
        {
            var result = await _service.GetSubAccountDetail(id);


            return Ok(result);
        }

        [Permission($"{InvestmentPermissions.CREATE_CUSTOMER_PORTFOLIO},{InvestmentPermissions.APPROVE_CUSTOMER_PORTFOLIO}")]
        [HttpGet("subaccount/stats/{id}")]
        [ProducesResponseType(typeof(AppResponse<SubAccountStatistics>), 200)]
        public async Task<IActionResult> Stats([FromRoute] Guid id)
        {
            var result = await _service.GetSubAccountStatistics(id);
            return Ok(result);
        }
        [HttpGet("listofsubaccounts/{id}")]
        public async Task<IActionResult> GetSubAccountsByCustomerPortfoliId([FromRoute] Guid id)
        {
            var result = await _service.GetSubAccounts(id);
            return Ok(result);
        }

        [HttpGet("getsubaccount")]
        [ProducesResponseType(typeof(AppResponse<object>), 200)]
        public async Task<IActionResult> GetSubAccountByName([FromQuery] string name, AppUser user)
        {
            var result = await _service.GetSubAccountByName(name, user);
            return Ok(result);
        }

        [HttpPost("tradinghistory/{id}")]
        [ProducesResponseType(typeof(PagedResponse<List<CustomerPortfolioTradeHistoryRow>>), 200)]
        public async Task<IActionResult> TradingHistory([FromRoute] Guid id, [FromBody] CustomerPortfolioTradeHistoryFilter filter)
        {
            var result = await _service.GetTradeHistory(id, filter);
            return Ok(result);
        }
    }
}
