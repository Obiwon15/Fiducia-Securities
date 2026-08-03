using Asp.Versioning;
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

        [HttpPost("securities-settlement-and-eir-recompute")]
        public async Task<IActionResult> Settlement(EocRequestModel model)
        {
            BackgroundJob.Enqueue(() => _settlement.ProcessAsync(model));
            return Ok("Processing...");
        }

        [HttpPost("securities-coupon-accrual-and-amortization-with-eir")]
        public IActionResult InterestEngine(EocRequestModel model)
        {
            BackgroundJob.Enqueue(() => _interestEngineService.ProcessAsync(model));
            return Ok("Processing....");
        }

        /// <summary>
        /// EOD Coupon Payment Processing Engine.
        /// Runs AFTER the Interest Engine and BEFORE the Valuation Engine.
        /// Identifies coupon payments due today, posts settlement journals
        /// (Dr Settlement Account / Cr Coupon Receivable), handles Normal,
        /// Partial, and Missed scenarios, and writes a full audit trail to
        /// the CouponPaymentEodRecords table.
        /// </summary>
        [HttpPost("securities-coupon-payment")]
        public IActionResult CouponPaymentEod(EocRequestModel model, CancellationToken cancellationToken)
        {
            BackgroundJob.Enqueue(() => _couponPaymentEodService.ProcessAsync(model, cancellationToken));
            return Ok("Processing...");
        }

        [HttpPost("securities-mark-to-market-revaluation")]
        public async Task<IActionResult> Revaluation(EocRequestModel model)
        {
            //var a = _markToMarketProcessor.ProcessAsync();
            //return Ok("processing");

            BackgroundJob.Enqueue(() => _markToMarketProcessor.ProcessAsync(model));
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
        [HttpPost("securities-oci-recycling")]
        public IActionResult OciRecycling(EocRequestModel model)
        {
            BackgroundJob.Enqueue(() => _ociRecycling.ProcessAsync(model));
            return Ok("Processing...");
        }

        [HttpPost("securities-maturity-processing")]
        public async Task<IActionResult> Maturity(EocRequestModel model)
        {
            BackgroundJob.Enqueue(() => _maturityProcessorService.ProcessMaturingSecuritiesAsync(model));
            return Ok("Processing...");

            //var a = await _maturityProcessorService.ProcessMaturingSecuritiesAsync(model);

            //return Ok("");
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
        [HttpPost("securities-snapshot-and-freeze")]
        public IActionResult SnapshotAndFreeze(EocRequestModel model)
        {
            BackgroundJob.Enqueue(() => _snapshotFreezeService.ProcessAsync(model));
            return Ok("Processing...");
        }
    }
}
