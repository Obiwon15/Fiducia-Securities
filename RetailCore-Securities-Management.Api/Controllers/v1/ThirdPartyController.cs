using Asp.Versioning;
using Ganss.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Api.Attributes;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BookingFeature;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;

namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    [Authorize]
    [ApiVersion("1.0")]
    public class ThirdPartyController : BaseApiController
    {
        private readonly ISecurityBookingService _securityBookingService;
        private readonly ILogger<ThirdPartyController> _logger;

        public ThirdPartyController(ISecurityBookingService securityBookingService, ILogger<ThirdPartyController> logger)
        {
            _securityBookingService = securityBookingService;
            _logger = logger;
        }        

        [HttpGet("tps/template")]
        [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public IActionResult DownloadTPSTradeTemplate()
        {
            var stream = _securityBookingService.GenerateTPSTradeTemplateClosedXmlAsync();
            var fileName = $"TPSTradeTemplate_{DateTime.UtcNow:yyyyMMddHHmmss}.xlsx";
            return File(stream.ToArray(),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                fileName);
        }

        [HttpPost("tps/bulk-import")]
        [Permission(InvestmentPermissions.CREATE_PURCHASE_AND_SALE_SECURITIES)]
        public async Task<IActionResult> BulkTPSTrade(IFormFile file)
        {
            if (file == null || file.Length == 0)
                return BadRequest("No file uploaded.");
            var items = _securityBookingService.ReadTPSImportModelsAsync(file);
            var response = await _securityBookingService.ValidateTPSTradeImport(items.ToList(), GetBearerToken());
            return Ok(new AppResponse<object>(response, "items", ""));
        }

        [HttpPost("tps/bulk-upload")]
        [Permission(InvestmentPermissions.CREATE_PURCHASE_AND_SALE_SECURITIES)]
        public async Task<IActionResult> BulkTPSTradeUpload([FromBody] List<TPSImportResponseModel> model)
        {
            var result = await _securityBookingService.AddTPSTradeBulk(model, CurrentUser, GetBearerToken());
            return Ok(result);
        }

        [HttpGet("solo-trade/template")]
        [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public IActionResult DownloadSoloTradeTemplate()
        {
            var template = _securityBookingService.GetSoloTradeTemplateData();
            using var stream = new MemoryStream();
            var excelMapper = new ExcelMapper();
            excelMapper.Save(stream, template, "SoloTradeTemplate");
            stream.Position = 0;
            var fileName = $"SoloTradeTemplate_{DateTime.UtcNow:yyyyMMddHHmmss}.xlsx";
            var fileBytes = stream.ToArray();
            return File(fileBytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
        }

        [HttpPost("solo-trade/bulk-import")]
        [Permission(InvestmentPermissions.CREATE_PURCHASE_AND_SALE_SECURITIES)]
        public async Task<IActionResult> BulkSoloTrade(IFormFile file)
        {
            if (file == null || file.Length == 0)
                return BadRequest("No file uploaded.");
            var filstream = file.OpenReadStream();
            var mapper = new ExcelMapper(filstream);
            var items = mapper.Fetch<SoloTradeImportModel>();
            var response = await _securityBookingService.ValidateSoloTradeImport(items.ToList(), GetBearerToken());
            return Ok(new AppResponse<object>(response, "items", ""));
        }

        [HttpPost("solo-trade/bulk-upload")]
        [Permission(InvestmentPermissions.CREATE_PURCHASE_AND_SALE_SECURITIES)]
        public async Task<IActionResult> BulkSoloTradeUpload(List<SoloTradeImportModel> model)
        {
            var result = await _securityBookingService.AddSoloTradeBulk(model, CurrentUser, GetBearerToken());
            return Ok(result);
        }

       
    }
}
