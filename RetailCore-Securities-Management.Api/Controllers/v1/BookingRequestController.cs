using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Api.Attributes;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BookingFeature;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;

namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    [ApiVersion("1.0")]
    public class BookingRequestController : BaseApiController
    {
        private readonly ISecurityBookingRequestService _service;
        public BookingRequestController(ISecurityBookingRequestService service)
        {
            _service = service;
        }

        [HttpGet("stats")]
        [ProducesResponseType(typeof(AppResponse<object>), 200)]
        public async Task<IActionResult> Stats(string filterBy, Portfolio_Type_Category? category)
        {
            var result = await _service.GetStats(filterBy,CurrentUser,category);
            return Ok(result);
        }

       // [Permission($"{InvestmentPermissions.APPROVE_PURCHASE_AND_SALE_SECURITIES},{InvestmentPermissions.APPROVE_SECURITIES}")]
        [HttpPost]
        [ProducesResponseType(typeof(PagedResponse<SecurityBookingRequest>), 200)]
        public async Task<IActionResult> Post([FromBody] GetSecurityBookingRequestFilters filter)
        {
            var result = await _service.GetAll(filter, CurrentUser);
            return Ok(result);
        }

        [ProducesResponseType(typeof(AppResponse<SecurityBookingRequest>), 200)]
        [HttpGet("{id}")]
        public async Task<IActionResult> Details([FromRoute] Guid id)
        {
            var result = await _service.GetDetails(id);
            return Ok(result);
        }

        [HttpGet("bulk-upload/{bulkUploadId}")]
        [ProducesResponseType(typeof(AppResponse<BulkUploadSummaryModel>), 200)]
        public async Task<IActionResult> GetBulkUploadSummary([FromRoute] Guid bulkUploadId)
        {
            var result = await _service.GetBulkUploadSummary(bulkUploadId, CurrentUser);
            return Ok(result);
        }

        [Permission($"{InvestmentPermissions.APPROVE_PURCHASE_AND_SALE_SECURITIES},{InvestmentPermissions.APPROVE_SECURITIES}")]
        [HttpPut("approve/{id}")]
        public async Task<IActionResult> Approve([FromRoute] Guid id)
        {
            var result = await _service.ApproveRequest(id, CurrentUser, GetBearerToken());
            return Ok(result);
        }

        [Permission($"{InvestmentPermissions.APPROVE_PURCHASE_AND_SALE_SECURITIES},{InvestmentPermissions.APPROVE_PURCHASE_AND_SALE_SECURITIES}")]
        [HttpPut("reject/{id}")]
        public async Task<IActionResult> Reject([FromRoute] Guid id, [FromBody] RejectRequestModel model)
        {
            var result = await _service.RejectRequest(id, CurrentUser, model);
            return Ok(result);
        }

        [HttpDelete("delete/{id}")]
        public async Task<IActionResult> Delete([FromRoute] Guid id)
        {
            var result = await _service.Delete(id, CurrentUser);
            return Ok(result);
        }
        [HttpPut("edit/{id}")]
        public async Task<IActionResult> Edit([FromRoute] Guid id)
        {
            var result = await _service.Edit(id,CurrentUser);
            return Ok(result);
        }

    }
}
