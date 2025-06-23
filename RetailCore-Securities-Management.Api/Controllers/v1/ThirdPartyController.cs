using Ganss.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using RetailCore_Securities_Management.Api.Attributes;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BookingFeature;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using System;
using System.IO;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Authorization;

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
        public async Task<IActionResult> DownloadTPSTradeTemplate()
        {
            var template = await _securityBookingService.GetTPSTradeTemplateData();
            using var stream = new MemoryStream();
            var excelMapper = new ExcelMapper();
            excelMapper.Save(stream, template, "TPSTradeTemplate");
            stream.Position = 0;
            var fileName = $"TPSTradeTemplate_{DateTime.UtcNow:yyyyMMddHHmmss}.xlsx";
            var fileBytes = stream.ToArray();
            return File(fileBytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);

        }

        [HttpPost("tps/bulk-import")]
        [Permission(InvestmentPermissions.CREATE_PURCHASE_AND_SALE_SECURITIES)]
        public async Task<IActionResult> BulkTPSTrade(IFormFile file)
        {
            var filstream = file.OpenReadStream();
            var mapper = new ExcelMapper(filstream);
            var items = mapper.Fetch<TPSImportModel>();
            var response = await _securityBookingService.ValidateTPSTradeImport(items.ToList());
            return Ok(new AppResponse<object>(response, "items", ""));
        }


        [HttpPost("tps/bulk-upload")]
        [Permission(InvestmentPermissions.CREATE_PURCHASE_AND_SALE_SECURITIES)]
        public async Task<IActionResult> BulkTPSTradeUpload(List<TPSImportResponseModel> model)
        {
            var result = await _securityBookingService.AddTPSTradeBulk(model, CurrentUser, GetBearerToken());
            return Ok(result);
        }

        [HttpGet("solo-trade/template")]
        [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> DownloadSoloTradeTemplate()
        {

            var template = await _securityBookingService.GetSoloTradeTemplateData();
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
            var filstream = file.OpenReadStream();
            var mapper = new ExcelMapper(filstream);
            var items = mapper.Fetch<SoloTradeImportModel>();
            var response = await _securityBookingService.ValidateSoloTradeImport(items.ToList());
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
