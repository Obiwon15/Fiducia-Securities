using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using Securities_Revaluation_Job.Services;

namespace RetailCore_Securities_Management.Api.Controllers.v1
{
    /// <summary>
    /// Development-only controller that runs the Valuation Engine synchronously
    /// and returns structured results inline, bypassing Hangfire.
    /// Remove or guard with an environment check before production deployment.
    /// </summary>
    [ApiVersion("1.0")]
    
    public class ValuationDiagnosticsController : BaseApiController
    {
        private readonly IMarkToMarketProcessor _processor;
        private readonly IGenericRepository<SecurityBooking> _bookingRepo;
        private readonly IGenericRepository<MarketDataSnapshot> _snapshotRepo;
        private readonly IGenericRepository<SubPortfolio> _subPortfolioRepo;

        public ValuationDiagnosticsController(
            IMarkToMarketProcessor processor,
            IGenericRepository<SecurityBooking> bookingRepo,
            IGenericRepository<MarketDataSnapshot> snapshotRepo,
            IGenericRepository<SubPortfolio> subPortfolioRepo)
        {
            _processor = processor;
            _bookingRepo = bookingRepo;
            _snapshotRepo = snapshotRepo;
            _subPortfolioRepo = subPortfolioRepo;
        }

        /// <summary>
        /// Runs the full valuation engine synchronously for the given business date
        /// and returns a structured summary of every holding that was processed.
        /// </summary>
        [HttpPost("run-valuation-sync")]
        public async Task<IActionResult> RunValuationSync([FromBody] EocRequestModel model)
        {
            await _processor.ProcessAsync(model);

            var businessDate = DateOnly.Parse(model.coreBankingDate);

            var bookings = await _bookingRepo.GetAsync(b =>
                (b.Portfolio_Type_Category == Portfolio_Type_Category.FVPL ||
                 b.Portfolio_Type_Category == Portfolio_Type_Category.FVOCI) &&
                b.ValuationDate == businessDate);

            return Ok(new
            {
                businessDate,
                forceRerun   = model.ForceRerun,
                totalValued  = bookings.Count(b => b.ValuationStatus == ValuationStatus.Valued),
                totalFailed  = bookings.Count(b => b.ValuationStatus == ValuationStatus.Failed_Missing_Price
                                                || b.ValuationStatus == ValuationStatus.Failed_Validation
                                                || b.ValuationStatus == ValuationStatus.Failed),
                totalSkipped = bookings.Count(b => b.ValuationStatus == ValuationStatus.Skipped),
                holdings     = bookings.Select(b => new
                {
                    b.Id,
                    b.SecurityName,
                    portfolio        = b.Portfolio_Type_Category.ToString(),
                    b.FaceValue,
                    b.BookValue,
                    b.FairValue,
                    b.UnrealisedGainLoss,
                    b.OciReserve,
                    valuationStatus  = b.ValuationStatus.ToString(),
                    b.ValuationDate,
                    b.Price
                })
            });
        }

        /// <summary>
        /// Returns the current valuation state of a single booking.
        /// </summary>
        [HttpGet("valuation-state/{bookingId}")]
        public async Task<IActionResult> GetValuationState(Guid bookingId)
        {
            var booking = await _bookingRepo.GetByIdAsync(bookingId);
            if (booking == null) return NotFound();

            return Ok(new
            {
                booking.Id,
                booking.SecurityName,
                portfolio             = booking.Portfolio_Type_Category.ToString(),
                booking.FaceValue,
                booking.BookValue,
                booking.FairValue,
                booking.UnrealisedGainLoss,
                booking.OciReserve,
                valuationStatus       = booking.ValuationStatus.ToString(),
                booking.ValuationDate,
                booking.Mtm_Adjustment_Amount,
                booking.Price,
                booking.WeightedAverage
            });
        }

        /// <summary>
        /// Returns all MarketDataSnapshot records for an instrument,
        /// ordered newest first. Use to confirm ReadyForEodProcessing = true
        /// before triggering a valuation run.
        /// </summary>
        [HttpGet("snapshot-state/{instrumentName}")]
        public async Task<IActionResult> GetSnapshotState(string instrumentName)
        {
            var snapshots = await _snapshotRepo.GetAsync(s => s.InstrumentName == instrumentName);
            return Ok(snapshots
                .OrderByDescending(s => s.CreatedAt)
                .Select(s => new
                {
                    s.Id,
                    s.InstrumentName,
                    s.EffectiveDate,
                    s.LatestPrice,
                    s.ReadyForEodProcessing,
                    s.IsValidated,
                    s.Status,
                    s.CreatedAt
                }));
        }

        /// <summary>
        /// Returns the current valuation roll-up for a sub-portfolio.
        /// </summary>
        [HttpGet("subportfolio-rollup/{subPortfolioId}")]
        public async Task<IActionResult> GetSubPortfolioRollup(Guid subPortfolioId)
        {
            var sp = await _subPortfolioRepo.GetByIdAsync(subPortfolioId);
            if (sp == null) return NotFound();

            return Ok(new
            {
                sp.Id,
                sp.SubPortfolioName,
                sp.TotalFaceValue,
                sp.TotalBookValue,
                sp.TotalFairValue,
                sp.TotalUnrealisedGainLoss,
                sp.TotalRealisedGainLoss,
                sp.LastAggregatedAt
            });
        }
    }
}
