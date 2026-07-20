using Newtonsoft.Json;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.EocLogFeature;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using RetailCore_Securities_Management.Service.Features.LoginFeature;
using RetailCore_Securities_Management.Service.Util;
using Securities_Coupon_Pay_Processing_Job;
using LogLevel = Microsoft.Extensions.Logging.LogLevel;

namespace Securities_Maturity_Processing.Services
{
    public class MaturityProcessingService : IMaturityProcessorService
    {
        private readonly IGenericRepository<Product> _productRepo;
        private readonly IGenericRepository<SecurityBooking> _bookingRepo;
        private readonly IGenericRepository<PortfolioCategory> _portfolioRepo;
        private readonly IGenericRepository<SecurityMaturityEodJob> _maturityJobRepo;
        private readonly IGenericRepository<CouponSchedule> _couponScheduleRepo;
        private readonly IGenericRepository<SecurityValuationEodEntry> _valuationEntryRepo;
        private readonly IGenericRepository<SubPortfolio> _subPortfolioRepo;
        private readonly ICouponPaymentService _couponPaymentService;
        private readonly ILogger<MaturityProcessingService> _logger;
        private readonly IEocLogService _eocLogService;
        private readonly ILoginService _loginService;
        private readonly IHttpHelper _client;

        public MaturityProcessingService(
            IGenericRepository<Product> productRepo,
            IGenericRepository<SecurityBooking> bookingRepo,
            IGenericRepository<PortfolioCategory> portfolioRepo,
            IGenericRepository<SecurityMaturityEodJob> maturityJobRepo,
            IGenericRepository<CouponSchedule> couponScheduleRepo,
            IGenericRepository<SecurityValuationEodEntry> valuationEntryRepo,
            IGenericRepository<SubPortfolio> subPortfolioRepo,
            ICouponPaymentService couponPaymentService,
            ILogger<MaturityProcessingService> logger,
            ILoginService loginService,
            IHttpHelper client,
            IEocLogService eocLogService)
        {
            _productRepo = productRepo;
            _bookingRepo = bookingRepo;
            _portfolioRepo = portfolioRepo;
            _maturityJobRepo = maturityJobRepo;
            _couponScheduleRepo = couponScheduleRepo;
            _valuationEntryRepo = valuationEntryRepo;
            _subPortfolioRepo = subPortfolioRepo;
            _couponPaymentService = couponPaymentService;
            _logger = logger;
            _loginService = loginService;
            _client = client;
            _eocLogService = eocLogService;
        }

        public async Task<string> ProcessMaturingSecuritiesAsync(EocRequestModel model)
        {
            var coreBankingDate = DateOnly.Parse(model.coreBankingDate);

            await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
            {
                RequestModel = model,
                ActivityStatus = ActivityStatus.Initiated.ToString(),
                LogMessage = $"Maturity EOC process has started for date {model.coreBankingDate}",
                LogLevel = LogLevel.Information.ToString(),
                AuditLogToken = "Null",
                ImpactedDatabaseTables = new List<string> { "SecurityMaturityEodJob" },
                HasActivityRunEnded = false,
                TotalSuccessful = 0,
                TotalFailed = 0,
                IsSuccess = true,
                LogObjects = new List<LogObject>()
            });

            // Phase 5 — Valuation Engine dependency check.
            // The Maturity Engine must run after the Valuation Engine has completed for the day,
            // because fair values and OCI movements must be finalised before a holding is derecognised.
            var valuationComplete = await _valuationEntryRepo.GetBy(x =>
                x.BusinessDate == coreBankingDate &&
                x.IsSuccessful == true &&
                x.Status == Status.Completed);

            if (valuationComplete == null)
            {
                _logger.LogWarning(
                    "Valuation Engine has not completed for {Date}. Maturity processing aborted.", coreBankingDate);
                await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                {
                    RequestModel = model,
                    ActivityStatus = ActivityStatus.Failed.ToString(),
                    LogMessage = $"Aborted: Valuation Engine has not completed for {coreBankingDate}",
                    LogLevel = LogLevel.Warning.ToString(),
                    AuditLogToken = "Null",
                    ImpactedDatabaseTables = new List<string> { "SecurityMaturityEodJob" },
                    HasActivityRunEnded = true,
                    TotalSuccessful = 0,
                    TotalFailed = 0,
                    IsSuccess = false,
                    LogObjects = new List<LogObject>()
                });
                return "ABORTED_DEPENDENCY_NOT_MET";
            }

            var maturingProducts = await _productRepo.GetAsync(
                x => x.MaturityDate == coreBankingDate && x.State == ProductState.Active);

            var maturityJobEntries = new List<SecurityMaturityEodJob>();

            foreach (var product in maturingProducts)
            {
                var bookings = await _bookingRepo.GetAsync(
                    b => b.SecurityName == product.SecurityName &&
                         b.MaturityDate == product.MaturityDate &&
                         b.Deleted == false);

                if (!bookings.Any())
                {
                    _logger.LogWarning("No bookings found for {InstrumentName}", product.InstrumentName);
                    await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                    {
                        RequestModel = model,
                        ActivityStatus = "NoRecord",
                        LogMessage = $"No bookings found for product {product.InstrumentName} on date {model.coreBankingDate}",
                        LogLevel = LogLevel.Information.ToString(),
                        AuditLogToken = "Null",
                        ImpactedDatabaseTables = new List<string> { "SecurityBooking" },
                        HasActivityRunEnded = false,
                        TotalSuccessful = 0,
                        TotalFailed = 0,
                        IsSuccess = true,
                        LogObjects = new List<LogObject>()
                    });
                    continue;
                }

                foreach (var booking in bookings)
                {
                    // Step 3 — pre-maturity validations. Each booking is checked before a job
                    // is created for it. These guards prevent duplicate processing, protect data
                    // integrity, and ensure only valid, redeemable holdings enter the pipeline.

                    // Idempotency guard: if this booking was already successfully matured in a
                    // prior run (e.g. a retry of the EOC), skip it to avoid double GL posting.
                    if (booking.MaturityProcessingStatus == MaturityProcessingStatus.Completed)
                    {
                        _logger.LogInformation("Skipping already-matured booking {BookingId}", booking.Id);
                        continue;
                    }

                    // Soft-delete guard: bookings marked Deleted are logically removed from the
                    // system and must never be processed, even if they match the maturity date.
                    if (booking.Deleted)
                    {
                        _logger.LogWarning("Skipping deleted booking {BookingId}", booking.Id);
                        continue;
                    }

                    // Face value guard: a zero or negative face value means there is no principal
                    // to redeem — the holding may have already been partially liquidated or the
                    // data is corrupt. Either way there is nothing to post to the GL.
                    if (booking.FaceValue <= 0)
                    {
                        _logger.LogWarning("Skipping booking {BookingId} — FaceValue is zero or negative", booking.Id);
                        continue;
                    }

                    var existingJob = await _maturityJobRepo.GetBy(x =>
                        x.ProductId == product.Id &&
                        x.SecurityBookingId == booking.Id &&
                        x.MaturityDate == coreBankingDate);

                    if (existingJob != null)
                    {
                        _logger.LogInformation(
                            "Skipping existing maturity job for BookingId: {BookingId}, ProductId: {ProductId}",
                            booking.Id, product.Id);
                        continue;
                    }

                    var subCategory = TryParseCategory(product.InstrumentName);

                    var portfolio = await _portfolioRepo.GetBy(x =>
                        x.Category == booking.Portfolio_Type_Category &&
                        x.Deleted == false &&
                        x.Sub_Category == subCategory &&
                        x.State == ProductState.Active);

                    if (portfolio == null)
                    {
                        _logger.LogError(
                            "Missing portfolio GL mapping for Category={Category}, SubCategory={SubCategory}",
                            booking.Portfolio_Type_Category, subCategory);
                        continue;
                    }

                    maturityJobEntries.Add(new SecurityMaturityEodJob
                    {
                        Id = Guid.NewGuid(),
                        ProductId = product.Id,
                        SecurityBookingId = booking.Id,
                        // Use the product's InstrumentName as the canonical instrument label on the job row.
                        // The booking's SecurityName identifies the issuance, not the instrument type,
                        // so it would produce misleading labels in reports and the EOC log.
                        InstrumentName = product.InstrumentName,
                        SecurityName = booking.SecurityName,
                        MaturityDate = coreBankingDate,
                        FaceValue = booking.FaceValue,
                        CBN_NostroAccount = portfolio.CBN_NostroAccount,
                        FaceValueAccount = portfolio.FaceValueAccount,
                        NewInvestmentAccount = portfolio.NewInvestmentAccount,
                        Category = portfolio.Category,
                        Currency = product.Currency,
                        // Phase 1.5 — populate audit and reconciliation fields on the job row.
                        // ISIN, SubPortfolioId, BookValue, and SettlementDate are captured at
                        // job-creation time so the record is self-contained for post-run reporting
                        // even if the underlying booking is later amended.
                        ISIN = product.ISIN,
                        SubPortfolioId = booking.SubPortfolioId,
                        BookValue = booking.BookValue,
                        SettlementDate = coreBankingDate,
                        MaturityProcessingStatus = MaturityProcessingStatus.Pending,
                        IsSuccessful = false,
                        RetryCount = 0,
                        IsFinalFailure = false,
                        Status = Status.Pending,
                        Created_At = DateTime.UtcNow,
                        Created_By = model.eocRunName,
                        Created_By_Branch = model.branchCode,
                        Created_By_BranchName = model.branchName,
                        Created_By_Id = model.id,
                        EocRequestModel = JsonConvert.SerializeObject(model)
                    });
                }
            }

            if (maturityJobEntries.Any())
                await _maturityJobRepo.AddManyAsync(maturityJobEntries);

            await ExecuteTransaction(model, coreBankingDate);

            var logObjects = maturityJobEntries
                .Select(job => new LogObject
                {
                    accountNumber = job.CBN_NostroAccount,
                    amountToAccrue = job.FaceValue
                }).ToList();

            await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
            {
                RequestModel = model,
                ActivityStatus = ActivityStatus.Successful.ToString(),
                LogMessage = $"Maturity Processing initiated for {maturityJobEntries.Count} securities with total face value {maturityJobEntries.Sum(x => x.FaceValue)}",
                LogLevel = LogLevel.Information.ToString(),
                AuditLogToken = "Null",
                ImpactedDatabaseTables = new List<string> { "SecurityMaturityEodJob" },
                HasActivityRunEnded = false,
                TotalSuccessful = 0,
                TotalFailed = 0,
                IsSuccess = true,
                LogObjects = logObjects
            });

            return "DONE";
        }

        public async Task ExecuteTransaction(EocRequestModel model, DateOnly coreBankingDate)
        {
            var unprocessedJobs = await _maturityJobRepo.GetAsync(
                x => !x.IsSuccessful && !x.IsFinalFailure && x.Status == Status.Pending);

            var journalRsp = new JournalPostResponse();
            int successCount = 0, failCount = 0;

            foreach (var job in unprocessedJobs)
            {
                try
                {
                    // Step 2 — lock the booking as Processing before any GL call.
                    // This prevents a concurrent engine run or manual retry from picking up the
                    // same booking while the GL posting is in flight.
                    var processingBooking = await _bookingRepo.GetByIdAsync(job.SecurityBookingId);
                    if (processingBooking != null)
                    {
                        processingBooking.MaturityProcessingStatus = MaturityProcessingStatus.Processing;
                        await _bookingRepo.UpdateAsync(processingBooking);
                    }

                    // Phase 1.2 — mirror the Processing status on the job row so the EOC dashboard
                    // and any retry sweep can see that this job is actively being worked on.
                    job.Status = Status.Processing;
                    job.MaturityProcessingStatus = MaturityProcessingStatus.Processing;
                    await _maturityJobRepo.UpdateAsync(job);

                    // Step 7 — post the principal redemption journal to the GL.
                    // This is the core derecognition entry: cash in from the issuer, investment asset out.
                    journalRsp = await PostJournal(job);

                    if (journalRsp.IsSuccess)
                    {
                        // Step 6 — settle the final coupon for this booking on its maturity date.
                        // CouponPaymentService owns this: it finds the coupon schedule, posts the
                        // GL entry, creates the SecurityTransaction row, and marks the schedule
                        // Completed so the Coupon Engine skips it if it runs after us.
                        // Returns zero if no coupon schedule exists for today.
                        var couponPaid = await _couponPaymentService.ProcessFinalCouponForBooking(
                            job.SecurityBookingId, coreBankingDate, model);

                        job.CouponPaid = couponPaid;
                        job.IsSuccessful = true;
                        job.TransactionReference = journalRsp.value?.transactionId;
                        job.Remarks = journalRsp.responseDescription;
                        job.Status = Status.Completed;
                        job.MaturityProcessingStatus = MaturityProcessingStatus.Completed;
                        // Phase 1.7 — record the exact principal amount redeemed on the job row.
                        // Stored for audit and reconciliation: confirms the face value that was
                        // settled against the CBN Nostro account in the GL entry above.
                        job.PrincipalRedeemed = job.FaceValue;
                        successCount++;
                    }
                    else if (journalRsp.hasError)
                    {
                        job.FailureReason = journalRsp.ErrorMessage;
                        job.Remarks = $"Failed: {journalRsp.ErrorMessage}";
                        job.IsFinalFailure = journalRsp.hasError;
                        job.Status = Status.Failed;
                        job.MaturityProcessingStatus = MaturityProcessingStatus.Failed;
                        failCount++;
                        _logger.LogError("Journal posting error for job {JobId} | {InstrumentName}: {Error}",
                            job.Id, job.InstrumentName, journalRsp.ErrorMessage);
                    }
                    else
                    {
                        job.FailureReason = journalRsp.ErrorMessage ?? "Unable to process journal posting";
                        job.Remarks = $"Failed: {job.FailureReason}";
                        job.IsFinalFailure = true;
                        job.Status = Status.Failed;
                        job.MaturityProcessingStatus = MaturityProcessingStatus.Failed;
                        failCount++;
                        _logger.LogError("Journal posting returned null/empty for job {JobId} | {InstrumentName}",
                            job.Id, job.InstrumentName);
                    }

                    // Persist the full GL response on the job row for audit and post-run reconciliation.
                    // If a dispute arises over whether a posting was accepted, this is the source of truth.
                    job.JournalResponse = JsonConvert.SerializeObject(journalRsp);
                    job.Updated_At = DateTime.UtcNow;

                    _logger.LogInformation("Maturity processed for {InstrumentName}", job.InstrumentName);
                }
                catch (Exception ex)
                {
                    // Phase 1.4 — increment the retry counter and mark the job as final failure
                    // once it has been attempted 3 times. Final failures are excluded from all
                    // future retry sweeps and surfaced as permanent errors in the EOC log.
                    job.RetryCount += 1;
                    job.FailureReason = ex.Message;
                    job.Remarks = $"Failed: {ex.Message}";
                    job.IsFinalFailure = job.RetryCount >= 3;
                    job.Status = Status.Failed;
                    job.MaturityProcessingStatus = job.IsFinalFailure
                        ? MaturityProcessingStatus.Failed
                        : MaturityProcessingStatus.Pending;
                    failCount++;

                    _logger.LogError(ex, "Exception processing maturity for job {JobId} | {InstrumentName}",
                        job.Id, job.InstrumentName);

                    await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                    {
                        RequestModel = model,
                        ActivityStatus = ActivityStatus.Failed.ToString(),
                        LogMessage = ex.Message,
                        LogLevel = LogLevel.Error.ToString(),
                        AuditLogToken = "Null",
                        ImpactedDatabaseTables = new List<string> { "SecurityMaturityEodJob" },
                        HasActivityRunEnded = false,
                        TotalSuccessful = 0,
                        TotalFailed = 1,
                        IsSuccess = false,
                        LogObjects = new List<LogObject>()
                    });
                }

                await _maturityJobRepo.UpdateAsync(job);

                await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                {
                    RequestModel = model,
                    ActivityStatus = job.IsSuccessful
                        ? ActivityStatus.Successful.ToString()
                        : ActivityStatus.Failed.ToString(),
                    LogMessage = job.Remarks,
                    LogLevel = job.IsFinalFailure
                        ? LogLevel.Error.ToString()
                        : LogLevel.Information.ToString(),
                    AuditLogToken = "Null",
                    ImpactedDatabaseTables = new List<string> { "SecurityMaturityEodJob" },
                    HasActivityRunEnded = job.IsSuccessful || job.IsFinalFailure,
                    TotalSuccessful = job.IsSuccessful ? 1 : 0,
                    TotalFailed = job.IsSuccessful ? 0 : 1,
                    IsSuccess = job.IsSuccessful,
                    LogObjects = new List<LogObject>()
                });
            }

            // Phase 2.1 — set Product.State = Matured only when ALL jobs for a ProductId succeeded.
            // A product with even one failed booking must remain Active so the failed booking
            // can be retried without the product being excluded from future processing sweeps.
            var successfulProductIds = unprocessedJobs
                .GroupBy(j => j.ProductId)
                .Where(g => g.All(j => j.IsSuccessful))
                .Select(g => g.Key)
                .ToList();

            foreach (var productId in successfulProductIds)
            {
                var product = await _productRepo.GetByIdAsync(productId);
                if (product != null)
                {
                    product.State = ProductState.Matured;
                    await _productRepo.UpdateAsync(product);
                    _logger.LogInformation("Product {ProductId} state set to Matured", productId);
                }
            }

            // Phase 2.2 — update SecurityBooking.MaturityProcessingStatus to reflect the outcome
            // of the job that processed it, and collect sub-portfolio IDs for metric recomputation.
            // This is the authoritative status update on the booking side of the maturity record.
            var affectedSubPortfolioIds = new HashSet<Guid>();
            foreach (var job in unprocessedJobs)
            {
                var booking = await _bookingRepo.GetByIdAsync(job.SecurityBookingId);
                if (booking == null) continue;

                booking.MaturityProcessingStatus = job.IsSuccessful
                    ? MaturityProcessingStatus.Completed
                    : MaturityProcessingStatus.Failed;

                // Zero out the position on successful maturity.
                // The holding is fully derecognised: issuer has redeemed the principal,
                // the Investment Asset GL has been credited, nothing remains to hold.
                if (job.IsSuccessful)
                {
                    booking.Position = 0;
                    booking.FaceValue = 0;

                    // Step 13 — flag booking for EIR recompute so Interest Engine
                    // excludes this holding from the next weighted-average EIR pass.
                    booking.EIR_Recompute_Flag = true;
                    booking.EIR_Last_Recompute_Date = coreBankingDate;

                    if (booking.SubPortfolioId.HasValue)
                        affectedSubPortfolioIds.Add(booking.SubPortfolioId.Value);
                }

                await _bookingRepo.UpdateAsync(booking);

                // Phase 3.1 — cancel all future coupon schedules for this booking now that it has matured.
                // The Coupon Engine filters by ProcessingStatus, so any schedule left as Pending would
                // be picked up and incorrectly paid after the principal has already been redeemed.
                if (job.IsSuccessful)
                {
                    var futureSchedules = await _couponScheduleRepo.GetAsync(s =>
                        s.SecurityBookingId == job.SecurityBookingId &&
                        s.CouponDate >= coreBankingDate &&
                        s.ProcessingStatus != CouponProcessingStatus.Completed);

                    foreach (var schedule in futureSchedules)
                    {
                        schedule.ProcessingStatus = CouponProcessingStatus.Cancelled;
                        await _couponScheduleRepo.UpdateAsync(schedule);
                    }

                    if (futureSchedules.Any())
                        _logger.LogInformation(
                            "Cancelled {Count} future coupon schedules for BookingId {BookingId}",
                            futureSchedules.Count(), job.SecurityBookingId);
                }
            }

            // Steps 12 & 13 — recompute sub-portfolio metrics from remaining active bookings.
            // Weighted average EIR = sum(BookValue × EIR) / sum(BookValue) across non-matured holdings.
            foreach (var subPortfolioId in affectedSubPortfolioIds)
            {
                var subPortfolio = await _subPortfolioRepo.GetByIdAsync(subPortfolioId);
                if (subPortfolio == null) continue;

                var remainingBookings = await _bookingRepo.GetAsync(b =>
                    b.SubPortfolioId == subPortfolioId &&
                    b.Deleted == false &&
                    b.MaturityProcessingStatus != MaturityProcessingStatus.Completed);

                subPortfolio.TotalFaceValue = remainingBookings.Sum(b => b.FaceValue);
                subPortfolio.TotalBookValue = remainingBookings.Sum(b => b.BookValue);
                subPortfolio.TotalPremium   = remainingBookings.Sum(b => b.Premium);
                subPortfolio.TotalDiscount  = remainingBookings.Sum(b => b.Discount);

                subPortfolio.SubPortfolioEIR = subPortfolio.TotalBookValue > 0
                    ? remainingBookings.Sum(b => b.BookValue * b.PortfolioEIR) / subPortfolio.TotalBookValue
                    : 0;

                subPortfolio.LastAggregatedAt = DateTime.UtcNow;
                await _subPortfolioRepo.UpdateAsync(subPortfolio);

                _logger.LogInformation(
                    "SubPortfolio {SubPortfolioId} metrics recomputed after maturity. " +
                    "TotalFaceValue={TotalFaceValue}, TotalBookValue={TotalBookValue}, SubPortfolioEIR={EIR}",
                    subPortfolioId, subPortfolio.TotalFaceValue, subPortfolio.TotalBookValue, subPortfolio.SubPortfolioEIR);
            }

            // Phase 7.1 — publish the final EOC activity log for this maturity run.
            // HasActivityRunEnded = true signals the EOC orchestrator that this engine is done
            // and downstream engines (e.g. report generation) may proceed.
            await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
            {
                RequestModel = model,
                ActivityStatus = failCount == 0
                    ? ActivityStatus.Successful.ToString()
                    : ActivityStatus.Failed.ToString(),
                LogMessage = $"Completed maturity processing. Success: {successCount}, Failed: {failCount}",
                LogLevel = failCount == 0
                    ? LogLevel.Information.ToString()
                    : LogLevel.Error.ToString(),
                AuditLogToken = "Null",
                ImpactedDatabaseTables = new List<string> { "SecurityMaturityEodJob" },
                HasActivityRunEnded = true,
                TotalSuccessful = successCount,
                TotalFailed = failCount,
                IsSuccess = failCount == 0,
                LogObjects = new List<LogObject>()
            });
        }

        public async Task<JournalPostResponse> PostJournal(SecurityMaturityEodJob job)
        {
            // Principal redemption entry (all portfolio types — Scenarios 1, 2, 3, 6, 9):
            //   Dr Settlement Account (CBN_NostroAccount) — cash received from issuer
            //   Cr Investment Asset   (FaceValueAccount)  — derecognise the holding at face value
            // Premium/discount is already fully amortised by the Interest Engine before maturity
            // (Scenario 3), so BookValue == FaceValue at this point — no gain/loss entry needed.
            var journal = new JournalPostModel
            {
                currencyCode = job.Currency,
                reconciliationRemarks = $"Maturity Payment Of {job.FaceValue} For {job.SecurityName}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                // Phase 1.1 — use job.Id as the GL requestId so the posting service can detect
                // and reject duplicate submissions if this job is retried after a partial failure.
                requestId = job.Id.ToString()
            };

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = job.CBN_NostroAccount,
                debitAmount = job.FaceValue,
                debitNarration = $"Maturity Payment For {job.SecurityName}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = job.FaceValueAccount,
                creditAmount = job.FaceValue,
                creditNarration = $"Maturity Payment For {job.SecurityName}"
            });

            journal.ValidateJournalEod(job.Created_By_Branch);

            job.JournalPayload = JsonConvert.SerializeObject(journal); // capture exact payload sent to GL before posting
            return await PostJournalInternal(journal);
        }

        private async Task<JournalPostResponse> PostJournalInternal(JournalPostModel model)
        {
            var baseUrl = Environment.GetEnvironmentVariable(EnvNames.journalPostingUrl);
            var url = $"{baseUrl}/postjournal";

            _logger.LogInformation("JournalPost Request: {Request}", JsonConvert.SerializeObject(model));

            var result = await _client.PostDatawithkey<JournalPostResponse>(model, url, null, "", true);

            _logger.LogInformation("JournalPost Response: {Response}", JsonConvert.SerializeObject(result));

            if (!result.status)
                return new JournalPostResponse { ErrorMessage = result.message };

            if (!result.data.IsSuccess)
                return new JournalPostResponse
                {
                    ErrorMessage = string.Join(",",
                        result.data?.errors?.Values.SelectMany(e => e).Select(er => er).ToArray()
                        ?? Array.Empty<string>())
                };

            return result.data;
        }

        private static readonly Dictionary<string, Security_Category> _map =
            new(StringComparer.OrdinalIgnoreCase)
            {
                { "NIGTB", Security_Category.NIGTB },
                { "FGN Bonds", Security_Category.FGN_Bonds },
                { "Euro Bonds", Security_Category.Euro_Bonds },
                { "FGN Euro Bonds", Security_Category.FGN_Euro_Bonds },
                { "Corporate Euro Bond", Security_Category.Corporate_Euro_Bond },
                { "Corporate Bond", Security_Category.Corporate_Bond },
                { "State Bond", Security_Category.State_Bond },
                { "Other Bond", Security_Category.Other_Bond },
                { "Prommisory Bond", Security_Category.Prommisory_Bond },
                { "NGOMOB", Security_Category.NGOMOB },
                { "NIGPN", Security_Category.NIGPN },
                { "CP", Security_Category.CP },
                { "NGSPEB", Security_Category.NGSPEB },
            };

        public static Security_Category? TryParseCategory(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return null;

            return _map.TryGetValue(input.Trim(), out var category)
                ? category
                : null;
        }
    }
}


//public async Task<string> ProcessMaturingSecuritiesAsync(EocRequestModel model)
//{
//    var coreBankingDate = DateOnly.Parse(model.coreBankingDate);
//    //var dateFrom = DateTime.Parse(model.coreBankingDate);
//    //var startofday = DateTime.SpecifyKind(dateFrom, DateTimeKind.Utc).StartofDay();
//    //var loginstaus = await _loginService.SystemUserLogin();
//    //string token = loginstaus.access;

//    //var isHolidayData = await _fiscalPeriod.isFiscalPeriodHoliday(startofday, token);

//    //if (isHolidayData.data.is_holiday)
//    //{
//    //    _logger.LogInformation($"Core Banking Date {coreBankingDate} is a holiday. Skipping maturity processing.");
//    //    return;
//    //}

//    var maturingProducts = await _productRepo.GetAsync(x => x.MaturityDate == coreBankingDate && x.State == ProductState.Active);

//    //maturity date less or equal than coreBanking date

//    var maturityJobEntries = new List<SecurityMaturityEodJob>();

//    foreach (var product in maturingProducts)
//    {
//        var bookings = new List<SecurityBooking>();


//        bookings = await _bookingRepo.GetAsync(b =>
//        b.SecurityName == product.SecurityName &&
//        b.MaturityDate == coreBankingDate);

//        if (!bookings.Any())
//        {
//            _logger.LogWarning($"No bookings found for {product.InstrumentName}");
//            continue;
//        }

//        var portfolio = await _portfolioRepo.GetBy(x => x.Category == bookings.First().Portfolio_Type_Category);

//        if (portfolio == null)
//        {
//            _logger.LogError($"Missing portfolio for {bookings.First().Portfolio_Type_Category}");
//            continue;
//        }

//        foreach (var booking in bookings)
//        {
//            maturityJobEntries.Add(new SecurityMaturityEodJob
//            {
//                Id = Guid.NewGuid(),
//                ProductId = product.Id,
//                SecurityBookingId = booking.Id,
//                InstrumentName = booking.SecurityName,
//                MaturityDate = coreBankingDate,
//                FaceValue = booking.FaceValue,
//                CBN_NostroAccount = portfolio.CBN_NostroAccount,
//                FaceValueAccount = portfolio.FaceValueAccount,
//                IsSuccessful = false,
//                RetryCount = 0,
//                IsFinalFailure = false,
//                Created_At = DateTime.UtcNow,
//                Created_By = model.eocRunName,
//                Created_By_Branch = model.branchCode,
//                Created_By_BranchName = model.branchName,    
//                Created_By_Id = model.id,
//                Currency = product.Currency,
//                EocRequestModel = JsonConvert.SerializeObject(model)
//            });
//        }
//    }

//    if (maturityJobEntries.Any())
//        await _maturityJobRepo.AddManyAsync(maturityJobEntries);

//    await ExecuteTransaction();

//    return "DONE";
//}



/*
 -- Ensure UUID support
CREATE EXTENSION IF NOT EXISTS "pgcrypto";

-- Parameters and setup
WITH 
coreBankingDate AS (
    SELECT DATE '2025-06-30' AS MaturityDate  -- 🔁 Replace with desired date
),

params AS (
    SELECT 
        'system'       AS "Created_By",
        'system-id'    AS "Created_By_Id",
        'main-branch'  AS "Created_By_Branch",
        'Main Branch'  AS "Created_By_BranchName",
        NOW()          AS "Created_At",
        NOW()          AS "Updated_At"
),

instrument_enum_map AS (
    SELECT * FROM (
        VALUES
            ('NIGTB', 0),
            ('FGN Bonds', 1),
            ('Euro Bonds', 2),
            ('FGN Euro Bonds', 3),
            ('Corporate Euro Bond', 4),
            ('Corporate Bond', 5),
            ('State Bond', 6),
            ('Other Bond', 7),
            ('Prommisory Bond', 8),
            ('NGOMOB', 9),
            ('NIGPN', 10),
            ('CP', 11),
            ('NGSPEB', 12)
    ) AS enum_map("InstrumentName", "SubCategoryEnum")
),

eligible_products AS (
    SELECT 
        p."Id" AS "ProductId",
        p."InstrumentName",
        p."SecurityName",
        p."MaturityDate",
        p."Currency",
        em."SubCategoryEnum"
    FROM public."Products" p
    JOIN coreBankingDate cbd ON p."MaturityDate" = cbd.MaturityDate
    JOIN instrument_enum_map em ON p."InstrumentName" = em."InstrumentName"
    WHERE p."State" = 2  -- Active
      AND p."Deleted" = false
),

matched_bookings AS (
    SELECT 
        sb."Id" AS "SecurityBookingId",
        sb."SecurityName",
        sb."FaceValue",
        sb."Portfolio_Type_Category",
        sb."Currency",
        sb."MaturityDate",
        ep."ProductId",
        ep."InstrumentName",
        ep."SubCategoryEnum"
    FROM public."SecurityBookings" sb
    JOIN eligible_products ep 
        ON sb."SecurityName" = ep."SecurityName"
       AND sb."MaturityDate" = ep."MaturityDate"
    WHERE sb."Deleted" = false
),

matched_portfolios AS (
    SELECT 
        pc."CBN_NostroAccount",
        pc."FaceValueAccount",
        pc."NewInvestmentAccount",
        pc."Category",
        mb."SecurityBookingId",
        mb."ProductId",
        mb."SecurityName",
        mb."FaceValue",
        mb."Currency",
        mb."InstrumentName",
        mb."MaturityDate"
    FROM public."PortfolioCategories" pc
    JOIN matched_bookings mb 
        ON pc."Category" = mb."Portfolio_Type_Category"
       AND pc."Sub_Category" = mb."SubCategoryEnum"
    WHERE pc."Deleted" = false
)

-- Final INSERT
INSERT INTO public."SecurityMaturityEodJobs" (
    "Id",
    "ProductId",
    "SecurityBookingId",
    "InstrumentName",
    "SecurityName",
    "MaturityDate",
    "FaceValue",
    "CBN_NostroAccount",
    "FaceValueAccount",
    "NewInvestmentAccount",
    "Category",
    "Currency",

    -- BaseEntity audit fields
    "Created_By",
    "Created_By_Id",
    "Created_By_Branch",
    "Created_By_BranchName",
    "Created_At",
    "Updated_At",
    "Deleted",
    "Approved_By",
    "Approved_By_Id",
    "Approved_By_Branch_Id",
    "Approved_By_BranchName",
    "ApprovedOn",
    "Department",

    -- Business fields
    "IsSuccessful",
    "Remarks",
    "FailureReason",
    "RetryCount",
    "IsFinalFailure",
    "EocRequestModel",
    "Status"
)
SELECT 
    gen_random_uuid(),
    mp."ProductId",
    mp."SecurityBookingId",
    mp."InstrumentName",
    mp."SecurityName",
    mp."MaturityDate",
    mp."FaceValue",
    mp."CBN_NostroAccount",
    mp."FaceValueAccount",
    mp."NewInvestmentAccount",
    mp."Category",
    mp."Currency",

    p."Created_By",
    p."Created_By_Id",
    p."Created_By_Branch",
    p."Created_By_BranchName",
    p."Created_At",
    p."Updated_At",
    FALSE,       -- Deleted
    NULL,        -- Approved_By
    NULL,        -- Approved_By_Id
    NULL,        -- Approved_By_Branch_Id
    NULL,        -- Approved_By_BranchName
    NULL,        -- ApprovedOn
    NULL,        -- Department

    FALSE,       -- IsSuccessful
    NULL,        -- Remarks
    NULL,        -- FailureReason
    0,           -- RetryCount
    FALSE,       -- IsFinalFailure
    NULL,        -- EocRequestModel
    0            -- Status (Pending)
FROM matched_portfolios mp
CROSS JOIN params p;
 
 */