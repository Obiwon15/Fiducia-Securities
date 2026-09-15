using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Api.Attributes;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using RetailCore_Securities_Management.Service.Features.MarkToMarketFeature;
using RetailCore_Securities_Management.Service.Features.MarkToMarketFeature.BulkUploadMtm;
using RetailCore_Securities_Management.Service.Features.MarkToMarketFeature.BulkUploadMtm.Model;
using RetailCore_Securities_Management.Service.Features.MarkToMarketFeature.Model;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;

namespace RetailCore_Securities_Management.Api.Controllers
{
    [Authorize]
    [ApiVersion("1.0")]
    public class MarkToMarketController : BaseApiController
    {
        public IMarkToMarketService _markToMarketService { get; set; }
        public IBulkUploadMtmService _bulkUploadMtmService { get; set; }
        public MarkToMarketController(IMarkToMarketService markToMarketService, IBulkUploadMtmService bulkUploadMtmService)
        {
            _markToMarketService = markToMarketService;
            _bulkUploadMtmService = bulkUploadMtmService;
        }

        [Permission(InvestmentPermissions.CREATE_PURCHASE_AND_SALE_SECURITIES)]
        [HttpPost("add")]
        public async Task<IActionResult> Add([FromBody] MarkToMarketSecuritiesModel model)
        {
            var validationInput = model.markToMarketModel.Select(x => new BulkMtmImportModel
            {
                ProductName = x.InstrumentName,
                RevaluationDate = x.RevaluationDate,
                NewPrice = x.NewPrice
            }).ToList();

            var validatedModels = await _bulkUploadMtmService.ToValidatedMtmModels(validationInput);

            for (var i = 0; i < model.markToMarketModel.Count; i++)
            {
                model.markToMarketModel[i].ProductType = validatedModels[i].ProductType;
                model.markToMarketModel[i].IsActive = validatedModels[i].IsActive;
            }

            var result = await _markToMarketService.UpdatePriceMTM(model, CurrentUser);
            return Ok(result);
        }

        [Permission($"{InvestmentPermissions.APPROVE_PURCHASE_AND_SALE_SECURITIES}")]
        [HttpPut("approve/{id}")]
        public async Task<IActionResult> Approve([FromRoute] Guid id)
        {
            var result = await _markToMarketService.ApproveRequest(id, CurrentUser, GetBearerToken());

            return Ok(result);
        }

        [Permission($"{InvestmentPermissions.APPROVE_PURCHASE_AND_SALE_SECURITIES}")]
        [HttpPut("reject/{id}")]
        public async Task<IActionResult> Reject([FromRoute] Guid id, [FromBody] RejectRequestModel model)
        {
            var result = await _markToMarketService.RejectRequest(id, CurrentUser, model);
            return Ok(result);
        }

        [HttpPut("withdraw-request/{id}")]
        [ProducesResponseType(typeof(AppResponse<Guid>), 200)]
        public async Task<IActionResult> WithdrawRequest([FromRoute] Guid id)
        {
            var result = await _markToMarketService.WithdrawRequest(id, CurrentUser);
            return Ok(result);
        }

        [HttpPost("validate")]
        public async Task<IActionResult> Simulate([FromBody] List<MarkToMarketModel> model)
        {
            // Flow-aligned behavior: validate first and return validation outcome summary.
            // Valuation simulation is intentionally not triggered at this stage.
            // Old behavior (kept for reference):
            // var result = await _markToMarketService.SimulateMtmSecurities(model);
            // return Ok(result);
            var validationInput = model.Select(x => new BulkMtmImportModel
            {
                ProductName = x.InstrumentName,
                RevaluationDate = x.RevaluationDate,
                NewPrice = x.NewPrice
            }).ToList();

            var validationResult = await _bulkUploadMtmService.Validate(validationInput);
            var passedList = validationResult
                .Where(x => x.status && !BulkMtmImportResponseModel.HasBlockingErrors(x.Errors))
                .ToList();
            var failedList = validationResult
                .Where(x => !x.status || BulkMtmImportResponseModel.HasBlockingErrors(x.Errors))
                .ToList();

            var payload = new
            {
                totalRecords = validationResult.Count,
                passedRecords = passedList.Count,
                failedRecords = failedList.Count,
                passedRecordList = passedList,
                failedRecordList = failedList
            };

            return Ok(new AppResponse<object>(payload, "validation result", ""));
        }

        [HttpPost("")]
        public async Task<IActionResult> GetAll([FromBody] MarkToMarketFilter filter)
        {
            var result = await _markToMarketService.GetMtmSecurities(filter, CurrentUser);
            return Ok(result);
        }

        [HttpPost("stats")]
        public async Task<IActionResult> GetStats([FromQuery] MarkToMarketFilter filter)
        {
            var result = await _markToMarketService.GetStats(filter, CurrentUser);
            return Ok(result);
        }

        [HttpPost("requests")]
        public async Task<IActionResult> GetAllRequests([FromBody] MarkToMarketFilter filter)
        {
            var result = await _markToMarketService.GetMtmRequests(filter, CurrentUser);
            return Ok(result);
        }

        [HttpGet("get-request")]
        public async Task<IActionResult> GetRequest(Guid requestId)
        {
            var result = await _markToMarketService.GetMtmRequest(requestId);
            return Ok(result);
        }

        [HttpGet("requests/stats")]
        public async Task<IActionResult> GetRequestStats([FromQuery] MarkToMarketFilter filter)
        {
            var result = await _markToMarketService.RequestStats(filter, CurrentUser);
            return Ok(result);
        }

        [HttpDelete("delete/{requestId}")]
        public async Task<IActionResult> DeleteRequest([FromRoute] Guid requestId)
        {
            var result = await _markToMarketService.Delete(requestId, CurrentUser);
            return Ok(result);
        }

        [HttpGet("bulk-upload/template")]
        [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public IActionResult DownloadBulkUploadTemplate([FromQuery] string format = "excel")
        {
            var normalizedFormat = format?.Trim().ToLowerInvariant();
            var timestamp = DateTime.UtcNow.ToString("yyyyMMddHHmmss");

            if (normalizedFormat is "csv")
            {
                var fileBytes = _bulkUploadMtmService.GenerateBulkUploadTemplateCsv();
                return File(fileBytes, "text/csv", $"MTMBulkUploadTemplate_{timestamp}.csv");
            }

            if (normalizedFormat is "excel" or "xlsx")
            {
                var fileBytes = _bulkUploadMtmService.GenerateBulkUploadTemplateExcel();
                return File(
                    fileBytes,
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                    $"MTMBulkUploadTemplate_{timestamp}.xlsx");
            }

            return BadRequest("Invalid format. Supported values are 'csv' or 'excel'.");
        }

        [HttpPost("bulk-import")]
        public async Task<IActionResult> CreateUpload(IFormFile file)
        {
            var items = _bulkUploadMtmService.ReadBulkImportModels(file);
            var response = await _bulkUploadMtmService.Validate(items);
            var totalRecords = response.Count;
            var passedRecords = response.Count(x => x.status && !BulkMtmImportResponseModel.HasBlockingErrors(x.Errors));
            var failedRecords = totalRecords - passedRecords;

            var payload = new
            {
                summary = new
                {
                    totalRecords,
                    passedRecords,
                    failedRecords
                },
                items = response
            };

            return Ok(new AppResponse<object>(payload, "items", ""));
        }

        [HttpPost("bulk-upload")]
        public async Task<IActionResult> BulkUpload(List<BulkMtmImportResponseModel> model, ProductType productType, [FromQuery] string comment)
        {
            var response = await _bulkUploadMtmService.AddMtmBulkUpload(model, productType, CurrentUser, comment);
            return Ok(response);
        }
    }
}
