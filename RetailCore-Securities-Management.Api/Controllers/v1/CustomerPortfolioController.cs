using Asp.Versioning;
using DocumentFormat.OpenXml.Office2010.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Api.Attributes;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.BookingFeature;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature.Model;
using RetailCore_Securities_Management.Service.Util;

namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    [Authorize]
    [ApiVersion("1.0")]
    public class CustomerPortfolioController : BaseApiController
    {
        private readonly ICustomerPortfolioService _service;
        private readonly IPortfolioActivityLogService _activitylogService;
        private readonly ISecurityBookingService _bookingService;
        private readonly IWebHostEnvironment _env;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public CustomerPortfolioController(ICustomerPortfolioService service, IPortfolioActivityLogService activitylogService, ISecurityBookingService bookingService, IWebHostEnvironment env, IHttpContextAccessor httpContextAccessor)
        {
            _service = service;
            _activitylogService = activitylogService;
            _bookingService = bookingService;
            _env = env;
            _httpContextAccessor = httpContextAccessor;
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
        [HttpPost("subaccount/edit{id}")]
        public async Task<IActionResult> AddEditSubAccount([FromBody] AddSubAccountModel model, [FromRoute] Guid id)
        {
            var result = await _service.EditSubAccount(model, id, CurrentUser);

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

        /// <summary>
        /// Composed Customer Portfolio detail page: customer header, aggregate Total Portfolio Holdings,
        /// and a paginated/searchable Customer Sub Accounts table in one response.
        /// </summary>
        [HttpGet("overview/{id}")]
        [ProducesResponseType(typeof(AppResponse<CustomerPortfolioOverviewResponse>), 200)]
        public async Task<IActionResult> GetPortfolioOverview(
            [FromRoute] Guid id,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 10,
            [FromQuery] string? search = null)
        {
            var result = await _service.GetPortfolioOverview(id, page, pageSize, search);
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

        /// <summary>
        /// Sub-account holdings page for a customer.
        /// Returns KPI header (FV/BV/MV splits, Profitability) and a paginated, searchable Instruments table,
        /// scoped to bookings made under this sub-account.
        /// </summary>
        [HttpGet("subaccount/{subAccountId:guid}/instruments")]
        public async Task<IActionResult> GetSubAccountInstruments(
            [FromRoute] Guid subAccountId,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 10,
            [FromQuery] string? search = null,
            [FromQuery] DateTime? Start_Date = null,
            [FromQuery] DateTime? End_Date = null)
        {
            var startDate = Start_Date.HasValue ? DateOnly.FromDateTime(Start_Date.Value) : (DateOnly?)null;
            var endDate = End_Date.HasValue ? DateOnly.FromDateTime(End_Date.Value) : (DateOnly?)null;
            var result = await _bookingService.GetSubAccountInstruments(subAccountId, page, pageSize, search, startDate, endDate, CurrentUser);
            return Ok(result);
        }

        /// <summary>
        /// Trading history for one instrument within a customer sub-account.
        /// Returns a paginated, searchable, date-filterable list of trades (Buy/Sell, reference, trade value).
        /// </summary>
        [HttpGet("subaccount/{subAccountId:guid}/instrument/{instrumentCode}/trades")]
        [ProducesResponseType(typeof(PagedResponse<List<SubAccountInstrumentTradeHistoryRow>>), 200)]
        public async Task<IActionResult> GetSubAccountInstrumentTradeHistory(
            [FromRoute] Guid subAccountId,
            [FromRoute] string instrumentCode,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 10,
            [FromQuery] string? search = null,
            [FromQuery] DateTime? Start_Date = null,
            [FromQuery] DateTime? End_Date = null)
        {
            var filter = new SubAccountInstrumentTradeHistoryFilter
            {
                Page = page,
                Page_Size = pageSize,
                Search = search,
                Start_Date = Start_Date,
                End_Date = End_Date
            };
            var result = await _service.GetSubAccountInstrumentTradeHistory(subAccountId, instrumentCode, filter);
            return Ok(result);
        }

        /// <summary>
        /// Trade detail view (row "View" action from the Trading History table) — trade summary and GL posting.
        /// Shared with the bank-category booking drilldown; Portfolio/Sub-Portfolio resolve to the customer's
        /// portfolio/sub-account names when the trade belongs to a customer sub-account.
        /// </summary>
        [HttpGet("trade/{transactionId:guid}")]
        public async Task<IActionResult> GetTradeDetails([FromRoute] Guid transactionId)
        {
            var result = await _bookingService.GetTradeDetails(transactionId, CurrentUser);
            return Ok(result);
        }

        /// <summary>Download NAV Report — CSV of every sub-account under this customer portfolio.</summary>
        [HttpGet("{id:guid}/nav-report/download")]
        public async Task<IActionResult> DownloadNavReport([FromRoute] Guid id)
        {
            var overview = await _service.GetPortfolioOverview(id, 1, int.MaxValue, null);

            var rows = overview.Data.SubAccounts.Select(sa => new NavReportCsvRow
            {
                CustomerName = overview.Data.CustomerName,
                CustomerId = overview.Data.CustomerId,
                SubPortfolioName = sa.SubPortfolioName,
                AccountNumber = sa.DefaultAccountNumber,
                TotalHoldings = sa.TotalHoldings,
                Currency = "NGN"
            });

            var downloadUrl = CsvFileExporter.WriteAndGetUrl(rows, $"NAVReport_{overview.Data.CustomerId}", _env, _httpContextAccessor);
            return Ok(new AppResponse<string>(downloadUrl, "NAV Report generated"));
        }

        /// <summary>Download instrument Table — CSV of every instrument held under this sub-account.</summary>
        [HttpGet("subaccount/{subAccountId:guid}/instruments/download")]
        public async Task<IActionResult> DownloadSubAccountInstruments([FromRoute] Guid subAccountId)
        {
            var instruments = await _bookingService.GetSubAccountInstruments(subAccountId, 1, int.MaxValue, null, null, null, CurrentUser);
            var rows = instruments.Data.Instruments.Select(InstrumentCsvRow.From);

            var downloadUrl = CsvFileExporter.WriteAndGetUrl(rows, $"Instruments_{subAccountId}", _env, _httpContextAccessor);
            return Ok(new AppResponse<string>(downloadUrl, "Instrument table generated"));
        }

        /// <summary>Download Trade History — CSV of every trade for this instrument within this sub-account.</summary>
        [HttpGet("subaccount/{subAccountId:guid}/instrument/{instrumentCode}/trades/download")]
        public async Task<IActionResult> DownloadSubAccountInstrumentTradeHistory([FromRoute] Guid subAccountId, [FromRoute] string instrumentCode)
        {
            var filter = new SubAccountInstrumentTradeHistoryFilter { Page = 1, Page_Size = int.MaxValue };
            var trades = await _service.GetSubAccountInstrumentTradeHistory(subAccountId, instrumentCode, filter);

            var downloadUrl = CsvFileExporter.WriteAndGetUrl(trades.Results, $"TradeHistory_{instrumentCode}", _env, _httpContextAccessor);
            return Ok(new AppResponse<string>(downloadUrl, "Trade history generated"));
        }
    }
}
