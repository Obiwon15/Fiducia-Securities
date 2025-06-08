using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Api.Attributes;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.BookingFeature;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using Microsoft.AspNetCore.Http;

using Ganss.Excel;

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

        //TODO: TO be removed before golive
        [HttpDelete("deleteall")]
        public async Task<IActionResult> Delete(string code)
        {
            if (code != "fordev")
                return BadRequest("Invalid code");

             await _service.DeleteAll();
            return Ok("deleted");
        }

       // [Permission($"{InvestmentPermissions.CREATE_INVESTMENT_PRODUCT},{InvestmentPermissions.VIEW_ALL_INVESTMENT_PRODUCT_RECORDS},{InvestmentPermissions.AUTHORIZE_INVESTMENT_PRODUCT_REQUESTS},{InvestmentPermissions.LIQUIDATE_INVESTMENT},{InvestmentPermissions.BOOK_INVESTMENT},{InvestmentPermissions.LIQUIDATE_INVESTMENT},{InvestmentPermissions.AUTHORIZE_INVESTMENT_MANAGEMENT_REQUESTS}")]
        [HttpPost("trading-history")]
        [ProducesResponseType(typeof(PagedResponse<SecurityBooking>), 200)]
        public async Task<IActionResult> TradingHistory([FromBody] SecurityTransactionFilter filter)
        {
            var result = await _service.GetTransactions(filter, CurrentUser);
            return Ok(result);
        }

        [HttpGet("securitystats")]
        [ProducesResponseType(typeof(AppResponse<object>), 200)]
        public async Task<IActionResult> SecurityStats( AppUser CurrentUser)
        {
            var result = await _service.GetSecurityBookingStats(CurrentUser);
            return Ok(result);
        }

        [HttpPost("securityinstrumentstats")]
        [ProducesResponseType(typeof(AppResponse<object>), 200)]
        public async Task<IActionResult> GetSecurityInstrumentStats( SecurityStatsFilter filter, AppUser user)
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

      
        [HttpPost("thirdparty-solo/add")]
        public async Task<IActionResult> AddThirdPartySoloTrade([FromBody] NewBookingModel model)
        {
            var result = await _service.AddSoloTrade(model, CurrentUser, GetBearerToken());
            return Ok(result);
        }

        [HttpGet("thirdparty-solo/template")]
        public async Task<IActionResult> DownloadSoloTradeTemplate()
        {
            var template = await _service.GetSoloTradeTemplateData();
            using var stream = new MemoryStream();
            var excelMapper = new Ganss.Excel.ExcelMapper();
            excelMapper.Save(stream, template, "SoloTradeTemplate");
            stream.Position = 0;
            var fileName = $"SoloTradeTemplate_{DateTime.UtcNow:yyyyMMddHHmmss}.xlsx";
            var fileBytes = stream.ToArray();
            return File(fileBytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
        }

        [HttpPost("thirdparty-solo/bulk")]
        public async Task<IActionResult> BulkSoloTrade(IFormFile file)
        {
            var fileStream = file.OpenReadStream();
            var mapper = new ExcelMapper(fileStream);
            var items = mapper.Fetch<SoloTradeImportModel>();
            
           
            var validationResults = await _service.ValidateSoloTradeImport(items.ToList());
       
            if (validationResults.Any(r => !r.Status))
            {
                return BadRequest(new AppResponse<object>(validationResults, "Validation failed", "Please fix the errors in the Excel file"));
            }

            var models = items.Select(item => new NewBookingModel
            {
                ProductId = item.ProductId,
                TradeDate = item.TradeDate,
                ValueDate = item.ValueDate,
                FaceValue = item.FaceValue,
                Price = item.Price,
                Consideration = item.Consideration,
                Commission = item.Commission,
                FMDQCharge = item.FMDQCharge,
                Yield = item.Yield,
                DiscountRate = item.DiscountRate,
                BookingTransactionType = BookingTransactionType.SoloTrade
            }).ToList();

            var results = await _service.AddSoloTradeBulk(models, CurrentUser, GetBearerToken());
            return Ok(results);
        }
    }
}
