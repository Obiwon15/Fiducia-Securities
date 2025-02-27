using CsvHelper;
using CsvHelper.Configuration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Api.Attributes;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;
using System.Formats.Asn1;
using System.Globalization;
using System.Text;

namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    [Authorize]
    [ApiVersion("1.0")]
    public class ProductRequestController : BaseApiController
    {
        private readonly IProductRequestService _prodRequestService;
        public ProductRequestController(IProductRequestService productRequestService) 
        {
            _prodRequestService = productRequestService;
        }

        
        [HttpGet("stats")]
        [ProducesResponseType(typeof(AppResponse<object>), 200)]
        public async Task<IActionResult> Stats(string filterBy, AppUser user)
        {
            var result = await _prodRequestService.GetProductRequestStats(filterBy, user);
            return Ok(result);
        }

        [HttpPost]
        [ProducesResponseType(typeof(PagedResponse<ProductRequest>), 200)]
        public async Task<IActionResult> Post([FromBody] GetProductRequestFilter filter, AppUser user)
        {
            var result = await _prodRequestService.GetProductRequests(filter, user);

            return Ok(result);
        }

        [ProducesResponseType(typeof(AppResponse<ProductRequest>), 200)]
        [HttpGet("{id}")]
        public async Task<IActionResult> Details([FromRoute] Guid id)
        {
            var result = await _prodRequestService.GetDetails(id);

            return Ok(result);
        }

        [Permission(InvestmentPermissions.CREATE_INVESTMENT_PRODUCT)]
        [HttpDelete("delete/{productrequestId}")]
        public async Task<IActionResult> Delete([FromRoute] Guid productrequestId)
        {
            var result = await _prodRequestService.Delete(productrequestId, CurrentUser);
             
            return Ok(result);
        }

        [Permission($"{InvestmentPermissions.CREATE_INVESTMENT_PRODUCT},{InvestmentPermissions.AUTHORIZE_INVESTMENT_PRODUCT_REQUESTS}")]
        [HttpPut("approve/{id}")]
        public async Task<IActionResult> Approve([FromRoute] Guid id)
        {
            var result = await _prodRequestService.ApproveRequest(id, CurrentUser);
             
            return Ok(result);
        }

        [Permission($"{InvestmentPermissions.CREATE_INVESTMENT_PRODUCT},{InvestmentPermissions.AUTHORIZE_INVESTMENT_PRODUCT_REQUESTS}")]
        [HttpPut("reject/{id}")]
        public async Task<IActionResult> Reject([FromRoute] Guid id, [FromBody] RejectRequestModel model)
        {
            var result = await _prodRequestService.RejectRequest(id, CurrentUser, model);

            // Audit log implementation
            var status = result.Succeeded == true ? "SUCCESS" : "FAILURE";
            var reason = result.Succeeded == true ? "" : result.Message;
           

            return Ok(result);
        }

        [Permission($"{InvestmentPermissions.CREATE_INVESTMENT_PRODUCT},{InvestmentPermissions.AUTHORIZE_INVESTMENT_PRODUCT_REQUESTS}")]
        [HttpPost("download/{downloadcsv}")]
        public async Task<IActionResult> DownloadProductRequestsCsv([FromBody] GetProductRequestFilter filter, AppUser user)
        {
            var result = await _prodRequestService.DownloadProductRequestsCsv(filter, user);

            return Ok(result);
        }


        //[Permission($"{InvestmentPermissions.AUTHORIZE_INVESTMENT_PRODUCT_REQUESTS},{InvestmentPermissions.CREATE_INVESTMENT_PRODUCT},{InvestmentPermissions.CREATE_INVESTMENT_PRODUCT}")]
        //[HttpGet("alert")]
        //[ProducesResponseType(typeof(AppResponse<string>), 200)]
        //public async Task<IActionResult> Alert()
        //{
        //    var result = await _notifier.GetPendingRequestSummary(CurrentUser, GetBearerToken());
        //    return Ok(result);
        //}


    }
}
