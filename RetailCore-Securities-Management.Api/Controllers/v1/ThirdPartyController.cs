using Ganss.Excel;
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

namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    [Route("api/[controller]")]
    [ApiController]
    public class ThirdPartyController : BaseApiController
    {
        private readonly ISecurityBookingService _securityBookingService;
        private readonly ILogger<ThirdPartyController> _logger;

        public ThirdPartyController(ISecurityBookingService securityBookingService, ILogger<ThirdPartyController> logger)
        {
            _securityBookingService = securityBookingService;
            _logger = logger;
        }

        [HttpGet("solo-trade/template")]
        [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> DownloadSoloTradeTemplate()
        {
            try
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
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error generating Solo Trade template");
                return BadRequest("Failed to generate template");
            }
        }

        [HttpPost("solo-trade/bulk-upload")]
        [Permission(InvestmentPermissions.CREATE_PURCHASE_AND_SALE_SECURITIES)]
        public async Task<IActionResult> BulkSoloTrade(IFormFile file)
        {
            if (file == null || file.Length == 0)
                return BadRequest("No file uploaded");

            var models = new List<NewBookingModel>();
            using (var stream = file.OpenReadStream())
            {
                var excel = new ExcelMapper(stream);
                var records = excel.Fetch<SoloTradeImportModel>();
                var validationResults = await _securityBookingService.ValidateSoloTradeImport(records.ToList());

                if (validationResults.Results.Any(r => !r.Status))
                {
                    return BadRequest(new AppResponse<object>(validationResults, "Validation failed", "Please fix the errors in the Excel file"));
                }

                foreach (var record in records)
                {
                    models.Add(new NewBookingModel
                    {
                        ProductId = record.ProductId,
                        TradeDate = record.TradeDate,
                        ValueDate = record.ValueDate,
                        FaceValue = record.FaceValue,
                        Price = record.Price,
                        Consideration = record.Consideration,
                        Commission = record.Commission,
                        FMDQCharge = record.FMDQCharge,
                        Yield = record.Yield,
                        DiscountRate = record.DiscountRate,
                        BookingTransactionType = BookingTransactionType.SoloTrade,
                        ProductType = record.ProductType
                    });
                }
            }

            var result = await _securityBookingService.AddSoloTradeBulk(models, CurrentUser, GetBearerToken());
            return Ok(result);
        }
    }
}
