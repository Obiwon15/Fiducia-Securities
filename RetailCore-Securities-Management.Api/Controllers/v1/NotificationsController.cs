using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Api.Attributes;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.NotificationFeature;
using System.ComponentModel.DataAnnotations;

namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    [Authorize]
    [ApiVersion("1.0")]
    public class NotificationsController : BaseApiController
    {
        private readonly INotifierService _notifierService;
        public NotificationsController(INotifierService notifierService)
        {
            _notifierService = notifierService;
        }

        [Permission($"{InvestmentPermissions.AUTHORIZE_INVESTMENT_PRODUCT_REQUESTS},{InvestmentPermissions.CREATE_INVESTMENT_PRODUCT},{InvestmentPermissions.CREATE_INVESTMENT_PRODUCT}")]
        [HttpGet("alert")]
        [ProducesResponseType(typeof(AppResponse<string>), 200)]
        [ProducesResponseType(typeof(AppResponse<string>), 400)]
        public async Task<IActionResult> Alert()
        {
            try
            {
                var result = await _notifierService.GetPendingRequestSummary(CurrentUser, GetBearerToken());
                return Ok(result);
            }
            catch (ValidationException ex)
            {
                return BadRequest(new AppResponse<string> { Message = ex.Message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new AppResponse<string> { Message = ex.Message });
            }
        }
    }
}
