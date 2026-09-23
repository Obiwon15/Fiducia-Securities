using Microsoft.Extensions.Logging;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.EocLogFeature;
using RetailCore_Securities_Management.Service.Util;
using Securities.Functions.Features.Bonds;

namespace RetailCore_Securities_Management.Service.Features.EirRecomputeFeature
{
    /// <inheritdoc />
    public class EirRecomputeService : IEirRecomputeService
    {
        private readonly IGenericRepository<SecurityBooking> _bookingRepo;
        private readonly IGenericRepository<Product> _productRepo;
        private readonly IGenericRepository<PortfolioCategory> _portfolioCategoryRepo;
        private readonly IGenericRepository<SubPortfolio> _subPortfolioRepo;
        private readonly IGenericRepository<EirRecomputeAuditLog> _auditRepo;
        private readonly IEocLogService _eocLogService;
        private readonly ILogger<EirRecomputeService> _logger;

        // Tolerance used in the PV check inside BondsCalculator.ComputePortfolioEir.
        // Stored in the audit log for traceability (PRD §9).
        private const decimal EirTolerance = 0.01m;

        public EirRecomputeService(
            IGenericRepository<SecurityBooking> bookingRepo,
            IGenericRepository<Product> productRepo,
            IGenericRepository<PortfolioCategory> portfolioCategoryRepo,
            IGenericRepository<SubPortfolio> subPortfolioRepo,
            IGenericRepository<EirRecomputeAuditLog> auditRepo,
            IEocLogService eocLogService,
            ILogger<EirRecomputeService> logger)
        {
            _bookingRepo = bookingRepo;
            _productRepo = productRepo;
            _portfolioCategoryRepo = portfolioCategoryRepo;
            _subPortfolioRepo = subPortfolioRepo;
            _auditRepo = auditRepo;
            _eocLogService = eocLogService;
            _logger = logger;
        }

        /// <inheritdoc />
        public async Task<EirRecomputeResult> RecomputeAsync(DateOnly businessDate, string batchId, EocRequestModel? model = null)
        {
            var result = new EirRecomputeResult();

            _logger.LogInformation(
                "═══ EIR Recompute Phase 3 STARTED — BusinessDate={Date}, BatchId={BatchId} ═══",
                businessDate, batchId);

            await PublishLog(model, "Initiated",
                $"EIR Recompute started for date {businessDate}",
                hasEnded: false, success: 0, failed: 0, isSuccess: true);

            // ── Query all holdings flagged for recompute (PRD §3) ────────────
            // FaceValue > 0 guard: Phase 1 already cleared the flag for shorts/flat,
            // but we filter here as a safety net per PRD §5.2.
            var flaggedBookings = (await _bookingRepo.GetAsync(b =>
                b.EIR_Recompute_Flag &&
                b.FaceValue > 0 &&
                !b.Deleted)).ToList();

            if (flaggedBookings.Count == 0)
            {
                _logger.LogInformation("No holdings flagged for EIR recompute — Phase 3 complete.");
                await PublishLog(model, "NoRecord",
                    $"No holdings flagged for EIR recompute on {businessDate}.",
                    hasEnded: true, success: 0, failed: 0, isSuccess: true);
                return result;
            }

            _logger.LogInformation(
                "Found {Count} holding(s) flagged for EIR recompute", flaggedBookings.Count);

            foreach (var booking in flaggedBookings)
            {
                await ProcessOneHoldingAsync(booking, businessDate, batchId, result);
            }

            _logger.LogInformation(
                "═══ EIR Recompute Phase 3 COMPLETED — Success={S}, Failed={F}, Skipped={Sk}, BatchId={BatchId} ═══",
                result.SuccessCount, result.FailedCount, result.SkippedCount, batchId);

            // Surface WHY holdings failed — the reasons were collected but previously dropped, so the
            // activity log showed "Failed: 3" with an empty Log Object and no way to diagnose it.
            var errorSummary = result.FailureDetails.Any()
                ? string.Join(" | ", result.FailureDetails.Take(20))
                : null;
            var firstFailure = result.FailureDetails.FirstOrDefault();
            var completionMessage =
                $"EIR Recompute completed. Success: {result.SuccessCount}, Failed: {result.FailedCount}, Skipped: {result.SkippedCount}"
                + (firstFailure != null ? $". First failure: {firstFailure}" : "");

            await PublishLog(model,
                result.FailedCount == 0 ? "Successful" : "PartialFailure",
                completionMessage,
                hasEnded: true, success: result.SuccessCount, failed: result.FailedCount,
                isSuccess: result.FailedCount == 0,
                logObjects: result.FailureLogObjects.Take(500).ToList(),
                errors: errorSummary);

            return result;
        }

        // ────────────────────────────────────────────────────────────────────
        // Per-holding processing — isolated try/catch so one failure does not
        // crash the batch (PRD §8: "This should not crash the whole EOD").
        // ────────────────────────────────────────────────────────────────────
        private async Task ProcessOneHoldingAsync(
            SecurityBooking booking,
            DateOnly businessDate,
            string batchId,
            EirRecomputeResult result)
        {
            var previousEir = booking.PortfolioEIR;
            var audit = new EirRecomputeAuditLog
            {
                Id = Guid.NewGuid(),
                BookingId = booking.Id,
                Portfolio = booking.Portfolio_Type_Category,
                SubPortfolioId = booking.SubPortfolioId,
                InstrumentCode = booking.SecurityCode,
                PreviousEIR = previousEir,
                BookValueUsed = booking.BookValue,
                FaceValueUsed = booking.FaceValue,
                RemainingTenorDays = 0,   // set below after product is loaded
                ToleranceUsed = EirTolerance,
                IterationsCount = 0,      // BondsCalculator uses Financial.Yield internally — count not exposed
                BatchId = batchId,
                Timestamp = DateTime.UtcNow
            };

            try
            {
                // ── §5.1 Structural validation ────────────────────────────
                var product = await _productRepo.GetByIdAsync(booking.ProductId);
                if (product == null)
                {
                    await FailHolding(booking, audit, result,
                        $"Product {booking.ProductId} not found for booking {booking.Id}");
                    return;
                }

                // ── §5.1 Portfolio (GL mapping) exists and is active ──────
                var portfolioCategory = await PortfolioCategoryResolver.ResolveAsync(
                    _portfolioCategoryRepo, booking.Portfolio_Type_Category,
                    product.InterestBearingInstrumentType, product.InstrumentName, requireActive: true);
                if (portfolioCategory == null)
                {
                    await FailHolding(booking, audit, result,
                        $"Portfolio GL mapping not found or inactive for {product.SecurityCode} ({booking.Portfolio_Type_Category})");
                    return;
                }

                // ── §5.1 Sub-Portfolio exists and is active ───────────────
                if (booking.SubPortfolioId.HasValue)
                {
                    var subPortfolio = await _subPortfolioRepo.GetByIdAsync(booking.SubPortfolioId.Value);
                    if (subPortfolio == null || subPortfolio.Status != SubPortfolioStatus.Active)
                    {
                        await FailHolding(booking, audit, result,
                            $"Sub-Portfolio {booking.SubPortfolioId} not found or inactive for booking {booking.Id}");
                        return;
                    }
                }

                // ── §5.3 Schedule validation ──────────────────────────────
                if (!product.CouponRate.HasValue || product.CouponRate.Value <= 0)
                {
                    await SkipHolding(booking, audit, result,
                        $"CouponRate missing/zero for product {product.SecurityCode} — skipping EIR recompute");
                    return;
                }

                if (!product.CouponFrequency.HasValue)
                {
                    await SkipHolding(booking, audit, result,
                        $"CouponFrequency missing for product {product.SecurityCode} — skipping EIR recompute");
                    return;
                }

                // ── §5.1 Maturity validation ──────────────────────────────
                if (product.MaturityDate <= businessDate)
                {
                    await SkipHolding(booking, audit, result,
                        $"Instrument {product.SecurityCode} has matured (MaturityDate={product.MaturityDate}) — skipping EIR recompute");
                    return;
                }

                // ── §5.2 Eligibility re-check (defensive) ─────────────────
                if (booking.FaceValue <= 0)
                {
                    booking.EIR_Recompute_Flag = false;
                    await _bookingRepo.UpdateAsync(booking);
                    result.SkippedCount++;
                    return;
                }

                // ── Stamp audit inputs ────────────────────────────────────
                audit.RemainingTenorDays = product.MaturityDate.DayNumber - businessDate.DayNumber;

                // ── §6 Core EIR computation ───────────────────────────────
                // BondsCalculator.ComputePortfolioEir solves the XIRR such that PV(remaining contractual
                // cash flows, each on its real calendar date) = the dirty carrying amount (BookValue plus
                // accrued interest as of the valuation date) — per the Corrected EIR Calculation spec,
                // not the same computation as bond yield.
                // Throws InvalidOperationException if PV check fails convergence tolerance.
                var newEir = BondsCalculator.ComputePortfolioEir(
                    bookValue: booking.BookValue,
                    totalFace: booking.FaceValue,
                    couponRate: product.CouponRate.Value,
                    valuationDate: businessDate,
                    maturityDate: product.MaturityDate,
                    interval: (int)product.CouponFrequency.Value,
                    countBasis: (int)product.CountBasis);

                // ── §7.1 Persist EIR ──────────────────────────────────────
                booking.PortfolioEIR = newEir;
                booking.EIR_Last_Recompute_Date = businessDate;
                booking.EIR_Recompute_Flag = false;   // §7.3 Clear flag
                await _bookingRepo.UpdateAsync(booking);

                // ── §9 Write audit log ────────────────────────────────────
                audit.NewEIR = newEir;
                audit.Status = EirRecomputeStatus.Success;
                await _auditRepo.AddAsync(audit);

                result.SuccessCount++;

                _logger.LogInformation(
                    "EIR recomputed — BookingId={Id}, Instrument={Code}, PreviousEIR={Prev:P4}, NewEIR={New:P4}, RemainingTenor={Tenor}d",
                    booking.Id, booking.SecurityCode, previousEir, newEir, audit.RemainingTenorDays);
            }
            catch (Exception ex)
            {
                // PRD §8: log failure, keep flag set for retry, do not rethrow.
                await FailHolding(booking, audit, result, ex.Message);
            }
        }

        // ── Helpers ──────────────────────────────────────────────────────────

        private async Task FailHolding(
            SecurityBooking booking,
            EirRecomputeAuditLog audit,
            EirRecomputeResult result,
            string reason)
        {
            // Flag stays TRUE so a retry (next settlement run or manual) can pick it up.
            audit.NewEIR = booking.PortfolioEIR; // unchanged
            audit.Status = EirRecomputeStatus.Failed;
            audit.FailureReason = reason;

            try { await _auditRepo.AddAsync(audit); }
            catch (Exception auditEx)
            {
                _logger.LogError(auditEx,
                    "Failed to write EIR audit log for booking {BookingId}", booking.Id);
            }

            result.FailedCount++;
            result.FailureDetails.Add($"[{booking.Id}] {booking.SecurityCode}: {reason}");
            result.FailureLogObjects.Add(new LogObject
            {
                bookingId = booking.Id.ToString(),
                transactionId = booking.TransactionId,
                securityCode = booking.SecurityCode,
                instrumentName = booking.InstrumentName,
                accountNumber = booking.SecurityCode,
                processingStep = "EIR Recompute (Phase 3)",
                recordStatus = "Failed",
                reasonForFailure = reason
            });

            _logger.LogError(
                "EIR recompute FAILED — BookingId={Id}, Instrument={Code}, Reason={Reason}",
                booking.Id, booking.SecurityCode, reason);
        }

        private async Task SkipHolding(
            SecurityBooking booking,
            EirRecomputeAuditLog audit,
            EirRecomputeResult result,
            string reason)
        {
            // Clear the flag — this is a structural skip, not a transient failure.
            // A matured instrument or one missing config will not benefit from a retry.
            booking.EIR_Recompute_Flag = false;
            await _bookingRepo.UpdateAsync(booking);

            audit.NewEIR = booking.PortfolioEIR;
            audit.Status = EirRecomputeStatus.Failed;
            audit.FailureReason = reason;

            try { await _auditRepo.AddAsync(audit); }
            catch (Exception auditEx)
            {
                _logger.LogError(auditEx,
                    "Failed to write EIR audit log (skip) for booking {BookingId}", booking.Id);
            }

            result.SkippedCount++;
            _logger.LogWarning(
                "EIR recompute SKIPPED — BookingId={Id}, Instrument={Code}, Reason={Reason}",
                booking.Id, booking.SecurityCode, reason);
        }

        // Mirrors SettlementProcessor.LogBatchCompletion's own guard: the cron-scheduled
        // recurring job calls ProcessAsync(null), so there is no EocRequestModel to publish
        // against on that path. Silently skip rather than fabricate one.
        private async Task PublishLog(EocRequestModel? model, string status, string message,
            bool hasEnded, int success, int failed, bool isSuccess,
            List<LogObject>? logObjects = null, string? errors = null)
        {
            if (model == null) return;

            // Publishing must never break Phase 3 (RecomputeAsync runs inside SettlementProcessor's
            // batch) — mirror the other engines and swallow any transport error.
            try
            {
                await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                {
                    RequestModel = model,
                    ActivityStatus = status,
                    LogMessage = message,
                    LogLevel = (isSuccess ? Microsoft.Extensions.Logging.LogLevel.Information : Microsoft.Extensions.Logging.LogLevel.Error).ToString(),
                    AuditLogToken = "Null",
                    ImpactedDatabaseTables = new List<string> { "SecurityBookings", "EirRecomputeAuditLogs" },
                    HasActivityRunEnded = hasEnded,
                    TotalSuccessful = success,
                    TotalFailed = failed,
                    IsSuccess = isSuccess,
                    Errors = errors,
                    LogObjects = logObjects ?? new List<LogObject>()
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "EIR Recompute: failed to publish EOC activity log (status {Status})", status);
            }
        }
    }
}
