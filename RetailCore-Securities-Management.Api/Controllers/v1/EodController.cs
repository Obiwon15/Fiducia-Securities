using Hangfire;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using Securities_Amortization.Services;
using Securities_Revaluation_Job.Services;

namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    [ApiVersion("1.0")]
    public class EodController : BaseApiController
    {
        private readonly IMarkToMarketProcessor _markToMarketProcessor;
        private readonly IAmortizationService _amortizationService;
        public EodController(IMarkToMarketProcessor markToMarketProcessor, IAmortizationService amortizationService)
        {
            _markToMarketProcessor = markToMarketProcessor;
            _amortizationService = amortizationService;
        }

        [HttpPost("daily-interest-accruals")]
        public async Task<IActionResult> DailyInterestAccruals()
        {
            BackgroundJob.Enqueue(() => _markToMarketProcessor.ProcessAsync());
            return Ok("Processing...");
        }

        [HttpPost("coupon-pay-processing")]
        public async Task<IActionResult> CouponPay()
        {
            BackgroundJob.Enqueue(() => _markToMarketProcessor.ProcessAsync());
            return Ok("Processing...");
        }

        [HttpPost("mark-to-market-revaluation")]
        public async Task<IActionResult> Revaluation()
        {

            BackgroundJob.Enqueue(() => _markToMarketProcessor.ProcessAsync());
            return Ok("Processing...");
        }

        [HttpPost("maturity-processing")]
        public async Task<IActionResult> Maturity()
        {
            BackgroundJob.Enqueue(() => _markToMarketProcessor.ProcessAsync());
            return Ok("Processing...");
        }

        [HttpPost("armortization")]
        public async Task<IActionResult> Armortization(EocRequestModel model)
        {
            BackgroundJob.Enqueue(() => _amortizationService.ProcessAmortization(model));
            return Ok("Processing...");
        }
    }
}
