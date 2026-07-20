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
using RetailCore_Securities_Management.Service.Features.CustomerTradeFeature;
using RetailCore_Securities_Management.Domain.Entities.CustomerTrade;

namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    [Authorize]
    [ApiVersion("1.0")]
    public class BookingController : BaseApiController
    {
        private readonly ISecurityBookingService _service;
        private readonly ISecurityActivityLogService _activitylogService;
        private readonly ICustomerTradeService _customerTradeService;

        public BookingController(ISecurityBookingService service, ISecurityActivityLogService activitylogService, ICustomerTradeService customerTradeService)
        {
            _service = service;
            _activitylogService = activitylogService;
            _customerTradeService = customerTradeService;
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

        /// <summary>
        /// Returns active CASA customer securities holdings (Doc 2 §4.7 / §5.6).
        /// </summary>
        [Permission($"{InvestmentPermissions.CREATE_PURCHASE_AND_SALE_SECURITIES},{InvestmentPermissions.APPROVE_PURCHASE_AND_SALE_SECURITIES}")]
        [HttpGet("customer-holdings/{customerId}")]
        [ProducesResponseType(typeof(AppResponse<IReadOnlyList<CustomerSecuritiesHolding>>), 200)]
        public async Task<IActionResult> GetCustomerHoldings([FromRoute] string customerId)
        {
            var result = await _customerTradeService.GetHoldingsAsync(customerId);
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

        // ══════════════════════════════════════════════════════════════════════
        // Portfolio drill-down endpoints
        // ══════════════════════════════════════════════════════════════════════

        /// <summary>
        /// Portfolio detail page for a specific category (FVPL | FVOCI | HTM).
        /// Returns Balances, Profitability, Charts, and a paginated Sub-Portfolios table.
        /// chartStart / chartEnd scope the P&amp;L chart, Issuer Concentration and Holdings Allocation widgets.
        /// </summary>
        [HttpGet("portfolio/{category}")]
        public async Task<IActionResult> GetPortfolioDetail(
            [FromRoute] string category,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 10,
            [FromQuery] string? search = null,
           [FromQuery] DateTime? Start_Date = null,
            [FromQuery] DateTime? End_Date = null)
        {
            var chartStart = Start_Date.HasValue ? DateOnly.FromDateTime(Start_Date.Value) : (DateOnly?)null;
            var chartEnd = End_Date.HasValue ? DateOnly.FromDateTime(End_Date.Value) : (DateOnly?)null;

            var result = await _service.GetPortfolioDetail(category, page, pageSize, search, chartStart, chartEnd, CurrentUser);
            return Ok(result);
        }

        /// <summary>
        /// Sub-Portfolio detail page.
        /// Returns KPI header (FV/BV/MV splits, Profitability) and a paginated, searchable Instruments table.
        /// </summary>
        [HttpGet("sub-portfolio/{subPortfolioId:guid}")]
        public async Task<IActionResult> GetSubPortfolioDetail(
            [FromRoute] Guid subPortfolioId,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 10,
            [FromQuery] string? search = null,
               [FromQuery] DateTime? Start_Date = null,
            [FromQuery] DateTime? End_Date = null)
        {
            var startDate = Start_Date.HasValue ? DateOnly.FromDateTime(Start_Date.Value) : (DateOnly?)null;
            var endDate = End_Date.HasValue ? DateOnly.FromDateTime(End_Date.Value) : (DateOnly?)null;
            var result = await _service.GetSubPortfolioDetail(subPortfolioId, page, pageSize, search, startDate, endDate, CurrentUser);
            return Ok(result);
        }

        /// <summary>
        /// Instrument detail header — expandable metadata panel, Position section, Valuation section, Trade Activity section.
        /// bookingId is the SecurityBooking.Id of the primary (latest) holding for this instrument.
        /// </summary>
        [HttpGet("instrument/{bookingId:guid}")]
        public async Task<IActionResult> GetInstrumentDetail([FromRoute] Guid bookingId)
        {
            var result = await _service.GetInstrumentDetail(bookingId, CurrentUser);
            return Ok(result);
        }

        /// <summary>Position tab — paginated purchase history with cumulative EIR per transaction.</summary>
        [HttpGet("instrument/{bookingId:guid}/position")]
        public async Task<IActionResult> GetInstrumentPosition(
            [FromRoute] Guid bookingId,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 10, 
            [FromQuery] DateOnly? purchaseStartDate = null,
            [FromQuery] DateOnly? purchaseEndDate = null)
        {
            var result = await _service.GetInstrumentPosition(bookingId, page, pageSize, purchaseStartDate, purchaseEndDate, CurrentUser);
            return Ok(result);
        }

        /// <summary>Trades tab — all transactions (buy, sell, accrual) on this instrument position.</summary>
        [HttpGet("instrument/{bookingId:guid}/trades")]
        public async Task<IActionResult> GetInstrumentTrades(
            [FromRoute] Guid bookingId,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 10,
            [FromQuery] string? search = null,
             [FromQuery] DateOnly? tradeStartDate = null,
            [FromQuery] DateOnly? tradeEndDate = null,
            [FromQuery] DateOnly? valueStartDate = null,
            [FromQuery] DateOnly? valueEndDate = null,
            [FromQuery] string? settlementStatus = null)
        {
            var result = await _service.GetInstrumentTrades(bookingId, page, pageSize, search, tradeStartDate, tradeEndDate, valueStartDate, valueEndDate, settlementStatus, CurrentUser);
            return Ok(result);
        }

        /// <summary>Valuation History tab — daily MTM records with price status (Okay / Missing).</summary>
        [HttpGet("instrument/{bookingId:guid}/valuation-history")]
        public async Task<IActionResult> GetInstrumentValuationHistory(
            [FromRoute] Guid bookingId,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 10,
            [FromQuery] DateOnly? start = null,
            [FromQuery] DateOnly? end = null)
        {
            var result = await _service.GetInstrumentValuationHistory(bookingId, page, pageSize, start, end, CurrentUser);
            return Ok(result);
        }

        /// <summary>Cashflows tab — future coupon schedule + principal repayment at maturity.</summary>
        [HttpGet("instrument/{bookingId:guid}/cashflows")]
        public async Task<IActionResult> GetInstrumentCashflows(
            [FromRoute] Guid bookingId,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 10,
             [FromQuery] DateOnly? startDate = null,
            [FromQuery] DateOnly? endDate = null,
            [FromQuery] string? type = null)
        {
            var result = await _service.GetInstrumentCashflows(bookingId, page, pageSize, startDate, endDate, type, CurrentUser);
            return Ok(result);
        }

        /// <summary>GL Entries tab — journal entries parsed from JournalPayload per transaction.</summary>
        [HttpGet("instrument/{bookingId:guid}/gl-entries")]
        public async Task<IActionResult> GetInstrumentGLEntries(
            [FromRoute] Guid bookingId,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 10,
                  [FromQuery] string? eventFilter = null,
            [FromQuery] DateOnly? valueStartDate = null,
            [FromQuery] DateOnly? valueEndDate = null,
            [FromQuery] DateOnly? transactionStartDate = null,
            [FromQuery] DateOnly? transactionEndDate = null)
        {
            var result = await _service.GetInstrumentGLEntries(bookingId, page, pageSize, eventFilter, valueStartDate, valueEndDate, transactionStartDate, transactionEndDate, CurrentUser);
            return Ok(result);
        }

        /// <summary>Audit tab — posting audit trail (Transaction ID, Narration, Retrieval Ref, Debit/Credit amounts).</summary>
        [HttpGet("instrument/{bookingId:guid}/audit")]
        public async Task<IActionResult> GetInstrumentAudit(
            [FromRoute] Guid bookingId,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 10,
             [FromQuery] DateOnly? postingStartDate = null,
            [FromQuery] DateOnly? postingEndDate = null,
            [FromQuery] DateOnly? valueStartDate = null,
            [FromQuery] DateOnly? valueEndDate = null)
        {
            var result = await _service.GetInstrumentAudit(bookingId, page, pageSize, postingStartDate, postingEndDate, valueStartDate, valueEndDate, CurrentUser);
            return Ok(result);
        }

        /// <summary>
        /// Trade Details page — full trade summary, GL Posting table, Settlement Posting table, Activity Log timeline.
        /// </summary>
        [HttpGet("trade/{transactionId:guid}")]
        public async Task<IActionResult> GetTradeDetails([FromRoute] Guid transactionId)
        {
            var result = await _service.GetTradeDetails(transactionId, CurrentUser);
            return Ok(result);
        }
    }
}
