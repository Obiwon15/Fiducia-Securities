using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Api.Attributes;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.ActivityLogFeatures;
using RetailCore_Securities_Management.Service.Features.SubPortfolioFeature;
using RetailCore_Securities_Management.Service.Features.SubPortfolioFeature.Models;

namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    [Authorize]
    [ApiVersion("1.0")]
    public class SubPortfolioController : BaseApiController
    {
        private readonly ISubPortfolioService _service;
        private readonly ISubPortfolioRequestService _requestService;
        private readonly IPortfolioActivityLogService _activitylogService;

        public SubPortfolioController(ISubPortfolioService service, ISubPortfolioRequestService requestService, IPortfolioActivityLogService activitylogService)
        {
            _service = service;
            _requestService = requestService;
            _activitylogService = activitylogService;
        }

        [HttpPost("add")]
        [ProducesResponseType(typeof(AppResponse<Guid>), 200)]
        public async Task<IActionResult> Add([FromBody] CreateSubPortfolioModel model)
        {
            var result = await _requestService.CreateRequest(model, CurrentUser, GetBearerToken());
            return Ok(result);
        }

        [HttpPut("approve-request/{id}")]
        [ProducesResponseType(typeof(AppResponse<bool>), 200)]
        public async Task<IActionResult> ApproveRequest([FromRoute] Guid id, [FromBody] ApproveRejectRequestModel model)
        {
            var result = await _requestService.ApproveOrRejectRequest(id, CurrentUser, GetBearerToken(), model);
            return Ok(result);
        }

        [HttpDelete("delete-request/{id}")]
        [ProducesResponseType(typeof(AppResponse<bool>), 200)]
        public async Task<IActionResult> DeleteRequest([FromRoute] Guid id)
        {
            var result = await _requestService.Delete(id, CurrentUser);
            return Ok(result);
        }

        [HttpPut("withdraw-request/{id}")]
        [ProducesResponseType(typeof(AppResponse<Guid>), 200)]
        public async Task<IActionResult> WithdrawRequest([FromRoute] Guid id)
        {
            var result = await _requestService.WithdrawRequest(id, CurrentUser);
            return Ok(result);
        }

        [HttpGet("request/{requestId}")]
        [ProducesResponseType(typeof(AppResponse<SubPortfolioRequestDetailsModel>), 200)]
        public async Task<IActionResult> GetRequestDetails([FromRoute] string requestId)
        {
            var result = await _requestService.GetDetails(requestId);
            return Ok(result);
        }

        [HttpPost("requests")]
        [ProducesResponseType(typeof(AppResponse<SubPortfolioRequestListResponse>), 200)]
        public async Task<IActionResult> GetRequests([FromBody] GetSubPortfolioRequestFilter filter)
        {
            var result = await _requestService.GetAll(filter, CurrentUser);
            return Ok(result);
        }

        [HttpPut("edit/{id}")]
        [ProducesResponseType(typeof(AppResponse<Guid>), 200)]
        public async Task<IActionResult> Edit([FromBody] UpdateSubPortfolioModel model, [FromRoute] Guid id)
        {
            var result = await _requestService.CreateUpdateRequest(id, model, CurrentUser, GetBearerToken());
            return Ok(result);
        }

        [HttpDelete("{id}")]
        [ProducesResponseType(typeof(AppResponse<bool>), 200)]
        public async Task<IActionResult> Delete([FromRoute] Guid id)
        {
            var result = await _service.DeleteSubPortfolio(id, CurrentUser);
            return Ok(result);
        }

        [HttpPut("activate/{id}")]
        [ProducesResponseType(typeof(AppResponse<bool>), 200)]
        public async Task<IActionResult> Activate([FromRoute] Guid id)
        {
            var result = await _service.ActivateSubPortfolio(id, CurrentUser);
            return Ok(result);
        }

        [HttpPut("deactivate/{id}")]
        [ProducesResponseType(typeof(AppResponse<Guid>), 200)]
        public async Task<IActionResult> Deactivate([FromRoute] Guid id, [FromBody] DeactivateSubPortfolioModel model = null)
        {
            if (model == null)
            {
                model = new DeactivateSubPortfolioModel
                {
                    SubPortfolioId = id,
                    SaveAsDraft = false
                };
            }
            else
            {
                model.SubPortfolioId = id;
            }
            var result = await _requestService.CreateDeactivationRequest(id, model, CurrentUser, GetBearerToken());
            return Ok(result);
        }

        [HttpGet("activitylog/{subPortfolioId}")]
        [ProducesResponseType(typeof(PagedResponse<IReadOnlyList<object>>), 200)]
        public async Task<IActionResult> GetActivityLog([FromRoute] Guid subPortfolioId)
        {
            var result = await _activitylogService.GetLogBySubPortfolioId(subPortfolioId);
            return Ok(result);
        }

        [HttpGet("{id}")]
        [ProducesResponseType(typeof(AppResponse<SubPortfolioDetailsModel>), 200)]
        public async Task<IActionResult> GetById([FromRoute] Guid id)
        {
            var result = await _service.GetSubPortfolioById(id);
            return Ok(result);
        }

        [HttpPost("list")]
        [ProducesResponseType(typeof(AppResponse<SubPortfolioListResponse>), 200)]
        public async Task<IActionResult> GetSubPortfolios([FromBody] SubPortfolioFilterModel filter)
        {
            var result = await _service.GetSubPortfolios(filter, CurrentUser);
            return Ok(result);
        }

        [HttpPost("verify-code")]
        [ProducesResponseType(typeof(AppResponse<bool>), 200)]
        public async Task<IActionResult> VerifyCode([FromBody] VerifySubPortfolioCodeModel model)
        {
            var result = await _service.VerifyCodeUnique(model.SubPortfolioCode, model.ExcludeId);
            return Ok(result);
        }

        [HttpGet("by-portfolioCategory/{portfolioCategory}")]
        [ProducesResponseType(typeof(AppResponse<List<SubPortfolioDetailsModel>>), 200)]
        public async Task<IActionResult> GetByClassification([FromRoute] Portfolio_Type_Category portfolioCategory)
        {
            var result = await _service.GetSubPortfoliosByClassification(portfolioCategory);
            return Ok(result);
        }

        [HttpGet("categories")]
        [ProducesResponseType(typeof(AppResponse<List<string>>), 200)]
        public IActionResult GetCategories()
        {
            var categories = Enum.GetValues(typeof(Portfolio_Type_Category))
                .Cast<Portfolio_Type_Category>()
                .Select(e => e.ToString())
                .ToList();
            return Ok(new AppResponse<List<string>>(categories, "Portfolio categories retrieved successfully", null));
        }

        [HttpGet("{id}/interest-bearing-instruments")]
        [ProducesResponseType(typeof(AppResponse<List<SubPortfolioIBIInstrumentModel>>), 200)]
        public async Task<IActionResult> GetInterestBearingInstruments([FromRoute] Guid id)
        {
            var result = await _service.GetInterestBearingInstruments(id);
            return Ok(result);
        }

        [HttpGet("{id}/discount-instruments")]
        [ProducesResponseType(typeof(AppResponse<List<SubPortfolioDIInstrumentModel>>), 200)]
        public async Task<IActionResult> GetDiscountInstruments([FromRoute] Guid id)
        {
            var result = await _service.GetDiscountInstruments(id);
            return Ok(result);
        }
    }

    public class VerifySubPortfolioCodeModel
    {
        public string SubPortfolioCode { get; set; }
        public Guid? ExcludeId { get; set; }
    }
}

