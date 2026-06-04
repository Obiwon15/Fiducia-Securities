using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Api.Attributes;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.BookingFeature;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;

namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    [Authorize]
    [ApiVersion("1.0")]
    public class BookingController : BaseApiController
    {
        private readonly ISecurityBookingService _service;
        private readonly ISecurityActivityLogService _activitylogService;

        public BookingController(ISecurityBookingService service, ISecurityActivityLogService activitylogService)
        {
            _service = service;
            _activitylogService = activitylogService;
        }

        [Permission(InvestmentPermissions.CREATE_PURCHASE_AND_SALE_SECURITIES)]
        [HttpPost("add")]
        public async Task<IActionResult> Add([FromBody] NewBookingModel model)
        {
            var result = await _service.Add(model, CurrentUser, GetBearerToken()); 
            return Ok(result);
        }

        [Permission(InvestmentPermissions.CREATE_PURCHASE_AND_SALE_SECURITIES)]
        [HttpPut("edit/{id}")]
        public async Task<IActionResult> Edit([FromBody] NewBookingModel model, Guid id)
        {
            var result = await _service.Edit(id, model, CurrentUser);
            return Ok(result);
        }

        [Permission($"{InvestmentPermissions.CREATE_PURCHASE_AND_SALE_SECURITIES},{InvestmentPermissions.APPROVE_PURCHASE_AND_SALE_SECURITIES},{InvestmentPermissions.BOOK_INVESTMENT},{InvestmentPermissions.LIQUIDATE_INVESTMENT},{InvestmentPermissions.AUTHORIZE_INVESTMENT_MANAGEMENT_REQUESTS}")]
        [HttpPost]
        [ProducesResponseType(typeof(PagedResponse<SecurityBooking>), 200)]
        public async Task<IActionResult> GetAll([FromBody] GetSecurityBookingFilters filter)
        {
            var result = await _service.GetAll(filter, CurrentUser);
            return Ok(result);
        }

        [HttpPost("interest-bearing-instruments")]
        public async Task<IActionResult> GetIBISecurities([FromBody] GetSecurityBookingFilters filter)
        {
            var result = await _service.GetAllIBISecurities(filter, CurrentUser);
            return Ok(result);
        }

        [HttpPost("interest-bearing-instruments-mtm")]
        [ProducesResponseType(typeof(PagedResponse<MarkToMarketInstrument>), 200)]
        public async Task<IActionResult> GetInterestBearingMtmInstruments([FromBody] GetSecurityBookingFilters filter)
        {
            var result = await _service.GetInterestBearingMtmInstruments(filter, CurrentUser);
            return Ok(result);
        }

        [HttpPost("discount-instruments")]
        public async Task<IActionResult> GetAllDiscountInstruments([FromBody] GetSecurityBookingFilters filter)
        {

            var result = await _service.GetAllDISecurities(filter, CurrentUser);
            return Ok(result);
        }

        [HttpGet("stats")]
        [ProducesResponseType(typeof(AppResponse<object>), 200)]
        public async Task<IActionResult> Stats([FromQuery] string filterBy, Portfolio_Type_Category? category)
        {
            var result = await _service.GetStats(filterBy, category, CurrentUser);
            return Ok(result);
        }

        [HttpGet("activitylog/{securityBookingId}")]
        public async Task<IActionResult> GetLogs(Guid securityBookingId)
        {
            var result = await _activitylogService.GetLogBySecurityBookingId(securityBookingId);
            return Ok(result);
        }

        [HttpGet("details/{id}")]
        public async Task<IActionResult> GetDetails([FromRoute] Guid id)
        {
            var result = await _service.GetDetails(id);
            return Ok(result);
        }

        [HttpDelete("deleteall")]
        public async Task<IActionResult> Delete(string code)
        {
            if (code != "fordev")
                return BadRequest("Invalid code");

            await _service.DeleteAll();
            return Ok("deleted");
        }

        [HttpPost("trading-history")]
        [ProducesResponseType(typeof(PagedResponse<SecurityBooking>), 200)]
        public async Task<IActionResult> TradingHistory([FromBody] SecurityTransactionFilter filter)
        {
            var result = await _service.GetTransactions(filter, CurrentUser);
            return Ok(result);
        }

        [HttpGet("securitystats")]
        [ProducesResponseType(typeof(AppResponse<object>), 200)]
        public async Task<IActionResult> SecurityStats(AppUser CurrentUser)
        {
            var result = await _service.GetSecurityBookingStats(CurrentUser);
            return Ok(result);
        }

        [HttpPost("securityinstrumentstats")]
        [ProducesResponseType(typeof(AppResponse<object>), 200)]
        public async Task<IActionResult> GetSecurityInstrumentStats(SecurityStatsFilter filter, AppUser user)
        {
            var result = await _service.GetSecurityInstrumentStats(filter, user);
            return Ok(result);
        }

        [HttpPost("tradeactivitystats")]
        [ProducesResponseType(typeof(AppResponse<object>), 200)]
        public async Task<IActionResult> GetTradingActivityStats(SecurityStatsFilter filter, AppUser user)
        {
            var result = await _service.GetTradingActivityStats(filter, user);
            return Ok(result);
        }

        [HttpGet("transactionReport")]
        [ProducesResponseType(typeof(PagedResponse<SecurityTransaction>), 200)]
        public async Task<IActionResult> GetTransactionReport([FromQuery] GetSecurityTransactionFilters filter)
        {
            var result = await _service.GetTransactionReport(filter, CurrentUser);
            return Ok(result);
        }

        [HttpGet("transaction-details/{id}")]
        public async Task<IActionResult> GetTransactionDetails([FromRoute] Guid id)
        {
            var result = await _service.GetTransactionDetails(id);
            return Ok(result);
        }

        /// <summary>
        /// Returns all data required to render the portfolio overview/dashboard screen.
        /// Includes: Bank Position cards (FVPL / FVOCI / HTM), Bank Wide aggregates,
        /// Holdings Allocation pie, Trading Activity pie, and Portfolio Summary table.
        /// Optional date filter (Start_Date / End_Date) scopes Holdings Allocation
        /// and Trading Activity to a specific period.
        /// </summary>
        [HttpGet("overview")]
        [ProducesResponseType(typeof(AppResponse<PortfolioOverviewResponse>), 200)]
        public async Task<IActionResult> GetPortfolioOverview([FromQuery] SecurityStatsFilter filter)
        {
            var result = await _service.GetPortfolioOverview(filter, CurrentUser);
            return Ok(result);
        }
    }
}
