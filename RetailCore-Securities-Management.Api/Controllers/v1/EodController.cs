using Hangfire;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
<<<<<<< PPO-720-Securities-Amortization
using Securities_Amortization.Services;
=======
using Securities_Coupon_Pay_Processing_Job;
using Securities_Daily_Interest_Accruals_Job;
>>>>>>> dev
using Securities_Revaluation_Job.Services;

namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    [ApiVersion("1.0")]
    public class EodController : BaseApiController
    {
        private readonly IMarkToMarketProcessor _markToMarketProcessor;
<<<<<<< PPO-720-Securities-Amortization
        private readonly IAmortizationService _amortizationService;
        public EodController(IMarkToMarketProcessor markToMarketProcessor, IAmortizationService amortizationService)
        {
            _markToMarketProcessor = markToMarketProcessor;
            _amortizationService = amortizationService;
=======
        private readonly IInterestAccrualService _interestAccrualService;
        private readonly ICouponPaymentService _couponPaymentService;
        public EodController(IMarkToMarketProcessor markToMarketProcessor, IInterestAccrualService interestAccrualService, ICouponPaymentService couponPaymentService)
        {
            _markToMarketProcessor = markToMarketProcessor;
            _interestAccrualService = interestAccrualService;
            _couponPaymentService = couponPaymentService;
>>>>>>> dev
        }

        [HttpPost("daily-interest-accruals")]
        public async Task<IActionResult> DailyInterestAccruals(DateTime processingDate)
        {
            BackgroundJob.Enqueue(() => _interestAccrualService.ProcessDailyAccruals(DateOnly.FromDateTime(processingDate)));
            return Ok("Processing...");
        }

        [HttpPost("coupon-pay-processing")]
        public async Task<IActionResult> CouponPay(DateTime processingDate, CancellationToken cancellationToken)
        {
            BackgroundJob.Enqueue(() => _couponPaymentService.ProcessCouponPayments(DateOnly.FromDateTime(processingDate), false, cancellationToken));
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
