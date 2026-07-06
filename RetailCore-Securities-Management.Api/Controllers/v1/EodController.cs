using Hangfire;
using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Models;
using Securities_Amortization.Services;
using Securities_Coupon_Pay_Processing_Job;
using Securities_Daily_Interest_Accruals_Job;
using Securities_Interest_Engine.Services;
using Securities_Maturity_Processing.Services;
using Securities_OCI_Recycling_Job.Services;
using Securities_Revaluation_Job.Services;
using Settlement_Processor.Service;

namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    [ApiVersion("1.0")]
    public class EodController : BaseApiController
    {
        private readonly IMarkToMarketProcessor _markToMarketProcessor;
        private readonly IAmortizationService _amortizationService;
        private readonly IInterestAccrualService _interestAccrualService;
        private readonly ICouponPaymentService _couponPaymentService;
        private readonly IMaturityProcessorService _maturityProcessorService;
        private readonly ISettlementProcessor _settlement;
        private readonly IOciRecyclingService _ociRecycling; 
        private readonly IInterestEngineService _interestEngineService;

        public EodController(IMarkToMarketProcessor markToMarketProcessor, IInterestAccrualService interestAccrualService, ICouponPaymentService couponPaymentService, IAmortizationService amortizationService, IMaturityProcessorService maturityProcessorService, ISettlementProcessor settlement, IOciRecyclingService ociRecycling, IInterestEngineService interestEngineService)
        {
            _markToMarketProcessor = markToMarketProcessor;
            _interestAccrualService = interestAccrualService;
            _couponPaymentService = couponPaymentService;
            _amortizationService = amortizationService;
            _maturityProcessorService = maturityProcessorService;
            _settlement = settlement;
            _ociRecycling = ociRecycling;
            _interestEngineService = interestEngineService;
        }

        [HttpPost("daily-interest-accruals")]
        public async Task<IActionResult> DailyInterestAccruals(EocRequestModel model)
        {
            if (!IsStandaloneInterestEngineStepEnabled())
            {
                return BadRequest("Standalone daily-interest-accruals is disabled to avoid duplicate postings. Use /api/v1/eod/daily-eir-interest for the orchestrated run (Step-1, Step-2, Step-3). Set ALLOW_STANDALONE_INTEREST_ENGINE_STEPS=true to override.");
            }

            BackgroundJob.Enqueue(() => _interestAccrualService.ProcessDailyAccruals(model));
            return Ok("Processing...");
        }

        [HttpGet("accruals")]
        [ProducesResponseType(typeof(PagedResponse<AccrualDetailsResponse>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetAccruals([FromQuery] DateTime? startDate, [FromQuery] DateTime? endDate, [FromQuery] string? securityCode, [FromQuery] Portfolio_Type_Category? portfolioType, [FromQuery] string? status, [FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20)
        {
            try
            {
                var response = await _interestAccrualService.GetAccruals(startDate, endDate, securityCode, portfolioType, status, pageNumber, pageSize);

                return Ok(response);
            }
            catch (Exception ex)
            {
                return BadRequest(new { error = ex.Message });
            }
        }

        [HttpPost("coupon-pay-processing")]
        public async Task<IActionResult> CouponPay(EocRequestModel model, CancellationToken cancellationToken)
        {
            BackgroundJob.Enqueue(() => _couponPaymentService.ProcessCouponPayments(model, cancellationToken));
            return Ok("Processing...");
        }

        [HttpPost("mark-to-market-revaluation")]
        public async Task<IActionResult> Revaluation(EocRequestModel model)
        {
            //var a = _markToMarketProcessor.ProcessAsync();
            //return Ok("processing");

            BackgroundJob.Enqueue(() => _markToMarketProcessor.ProcessAsync(model));
            return Ok("Processing...");
        }

        [HttpPost("maturity-processing")]
        public async Task<IActionResult> Maturity(EocRequestModel model)
        {
            BackgroundJob.Enqueue(() => _maturityProcessorService.ProcessMaturingSecuritiesAsync(model));
            return Ok("Processing...");

            //var a = await _maturityProcessorService.ProcessMaturingSecuritiesAsync(model);

            //return Ok("");
        }

        [HttpPost("armortization")]
        public async Task<IActionResult> Armortization(EocRequestModel model)
        {
            if (!IsStandaloneInterestEngineStepEnabled())
            {
                return BadRequest("Standalone armortization is disabled to avoid duplicate postings. Use /api/v1/eod/daily-eir-interest for the orchestrated run (Step-1, Step-2, Step-3). Set ALLOW_STANDALONE_INTEREST_ENGINE_STEPS=true to override.");
            }

            BackgroundJob.Enqueue(() => _amortizationService.ProcessAmortization(model));
            return Ok("Processing...");
        }

        [HttpPost("settlement")]
        public async Task<IActionResult> Settlement(EocRequestModel model)
        {
            BackgroundJob.Enqueue(() => _settlement.ProcessAsync(model));
            return Ok("Processing...");
        }

        /// <summary>
        /// OCI Recycling Engine — FVOCI Only.
        /// Runs AFTER mark-to-market-revaluation and BEFORE impairment / snapshot-freeze.
        /// Identifies settled FVOCI sells whose accumulated OCI reserve has not yet been
        /// recycled into P&amp;L, computes proportional recycling amounts, posts journal
        /// entries (DR/CR OCI Reserve ↔ Realised P&amp;L), and reduces the holding's
        /// OCI balance accordingly.
        /// </summary>
        [HttpPost("oci-recycling")]
        public IActionResult OciRecycling(EocRequestModel model)
        {
            BackgroundJob.Enqueue(() => _ociRecycling.ProcessAsync(model));
            return Ok("Processing...");
        }

        [HttpPost("eir-interest-engine")]
        public IActionResult InterestEngine(EocRequestModel model)
        {
            BackgroundJob.Enqueue(() => _interestEngineService.ProcessAsync(model));
            return Ok("Processing....");
        }

        private static bool IsStandaloneInterestEngineStepEnabled()
        {
            return string.Equals(
                Environment.GetEnvironmentVariable("ALLOW_STANDALONE_INTEREST_ENGINE_STEPS"),
                "true",
                StringComparison.OrdinalIgnoreCase);
        }
    }
}
