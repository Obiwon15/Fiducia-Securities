using Hangfire;
using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Domain.Models;
using Securities_Coupon_Pay_Processing_Job;
using Securities_Interest_Engine.Services;
using Securities_Maturity_Processing.Services;
using Securities_OCI_Recycling_Job.Services;
using Securities_Revaluation_Job.Services;
using Securities_Snapshot_Freeze_Job.Services;
using Settlement_Processor.Service;

namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    [ApiVersion("1.0")]
    public class EodController : BaseApiController
    {
        private readonly IMarkToMarketProcessor _markToMarketProcessor;
        private readonly ICouponPaymentEodService _couponPaymentEodService;
        private readonly IMaturityProcessorService _maturityProcessorService;
        private readonly ISettlementProcessor _settlement;
        private readonly IOciRecyclingService _ociRecycling; 
        private readonly IInterestEngineService _interestEngineService;
        private readonly ISnapshotFreezeService _snapshotFreezeService;


        public EodController(IMarkToMarketProcessor markToMarketProcessor, IMaturityProcessorService maturityProcessorService, ISettlementProcessor settlement, IOciRecyclingService ociRecycling, IInterestEngineService interestEngineService, ICouponPaymentEodService couponPaymentEodService, ISnapshotFreezeService snapshotFreezeService)
        {
            _markToMarketProcessor = markToMarketProcessor;
            _maturityProcessorService = maturityProcessorService;
            _settlement = settlement;
            _ociRecycling = ociRecycling;
            _interestEngineService = interestEngineService;
            _couponPaymentEodService = couponPaymentEodService;
            _snapshotFreezeService = snapshotFreezeService;
        }

        //[HttpPost("daily-interest-accruals")]
        //public async Task<IActionResult> DailyInterestAccruals(EocRequestModel model)
        //{
        //    if (!IsStandaloneInterestEngineStepEnabled())
        //    {
        //        return BadRequest("Standalone daily-interest-accruals is disabled to avoid duplicate postings. Use /api/v1/eod/daily-eir-interest for the orchestrated run (Step-1, Step-2, Step-3). Set ALLOW_STANDALONE_INTEREST_ENGINE_STEPS=true to override.");
        //    }

        //    BackgroundJob.Enqueue(() => _interestAccrualService.ProcessDailyAccruals(model));
        //    return Ok("Processing...");
        //}

        //[HttpGet("accruals")]
        //[ProducesResponseType(typeof(PagedResponse<AccrualDetailsResponse>), StatusCodes.Status200OK)]
        //public async Task<IActionResult> GetAccruals([FromQuery] DateTime? startDate, [FromQuery] DateTime? endDate, [FromQuery] string? securityCode, [FromQuery] Portfolio_Type_Category? portfolioType, [FromQuery] string? status, [FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20)
        //{
        //    try
        //    {
        //        var response = await _interestAccrualService.GetAccruals(startDate, endDate, securityCode, portfolioType, status, pageNumber, pageSize);

        //        return Ok(response);
        //    }
        //    catch (Exception ex)
        //    {
        //        return BadRequest(new { error = ex.Message });
        //    }
        //}

        /// <summary>
        /// EOD Coupon Payment Processing Engine.
        /// Runs AFTER the Interest Engine and BEFORE the Valuation Engine.
        /// Identifies coupon payments due today, posts settlement journals
        /// (Dr Settlement Account / Cr Coupon Receivable), handles Normal,
        /// Partial, and Missed scenarios, and writes a full audit trail to
        /// the CouponPaymentEodRecords table.
        /// </summary>
        [HttpPost("coupon-payment-eod")]
        public IActionResult CouponPaymentEod(EocRequestModel model, CancellationToken cancellationToken)
        {
            BackgroundJob.Enqueue(() => _couponPaymentEodService.ProcessAsync(model, cancellationToken));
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

        //[HttpPost("armortization")]
        //public async Task<IActionResult> Armortization(EocRequestModel model)
        //{
        //    if (!IsStandaloneInterestEngineStepEnabled())
        //    {
        //        return BadRequest("Standalone armortization is disabled to avoid duplicate postings. Use /api/v1/eod/daily-eir-interest for the orchestrated run (Step-1, Step-2, Step-3). Set ALLOW_STANDALONE_INTEREST_ENGINE_STEPS=true to override.");
        //    }

        //    BackgroundJob.Enqueue(() => _amortizationService.ProcessAmortization(model));
        //    return Ok("Processing...");
        //}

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

        [HttpPost("coupon-accrual-and-amortization")]
        public IActionResult InterestEngine(EocRequestModel model)
        {
            BackgroundJob.Enqueue(() => _interestEngineService.ProcessAsync(model));
            return Ok("Processing....");
        }

        /// <summary>
        /// Snapshot &amp; Freeze Engine — the final EOD control gate.
        /// Runs last, after EIR Recompute, Interest Engine, Coupon Payment Processing,
        /// Valuation Engine, OCI Recycling, and Maturity Processing all complete.
        /// Performs no financial calculations: validates upstream completeness/balance,
        /// records the official end-of-day Position / Sub-Portfolio / Portfolio / GL-role
        /// snapshot for the business date, then locks (freezes) it. Idempotent — re-running
        /// against an already-Frozen date is a no-op.
        /// </summary>
        [HttpPost("snapshot-and-freeze")]
        public IActionResult SnapshotAndFreeze(EocRequestModel model)
        {
            BackgroundJob.Enqueue(() => _snapshotFreezeService.ProcessAsync(model));
            return Ok("Processing...");
        }
    }
}
