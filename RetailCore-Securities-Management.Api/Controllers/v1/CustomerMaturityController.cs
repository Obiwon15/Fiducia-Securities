using Asp.Versioning;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Api.Attributes;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BookingFeature;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;

namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    [ApiVersion("1.0")]
    public class CustomerMaturityController : BaseApiController
    {
        private readonly ISecurityBookingService _service;

        public CustomerMaturityController(ISecurityBookingService service)
        {
            _service = service;
        }


        [Permission($"{InvestmentPermissions.CREATE_INVESTMENT_PRODUCT},{InvestmentPermissions.VIEW_ALL_INVESTMENT_PRODUCT_RECORDS},{InvestmentPermissions.AUTHORIZE_INVESTMENT_PRODUCT_REQUESTS},{InvestmentPermissions.LIQUIDATE_INVESTMENT},{InvestmentPermissions.BOOK_INVESTMENT},{InvestmentPermissions.LIQUIDATE_INVESTMENT},{InvestmentPermissions.AUTHORIZE_INVESTMENT_MANAGEMENT_REQUESTS}")]
        [HttpPost]
        [ProducesResponseType(typeof(PagedResponse<SecurityBooking>), 200)]
        public async Task<IActionResult> GetAll([FromBody] GetSecurityMaturityBookingFilters filter)
        {
            var result = await _service.MaturedCustomerInvestment(filter, CurrentUser);
            return Ok(result);
        }

        [HttpGet("stats")]
        [ProducesResponseType(typeof(AppResponse<int>), 200)]
        public async Task<IActionResult> Stats([FromQuery]string filterBy)
        {
            var result = await _service.MaturedCustomerInvestmentCount(filterBy, CurrentUser);
            return Ok(result);
        }
    }
}
