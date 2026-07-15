using Newtonsoft.Json;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.EocLogFeature;
using RetailCore_Securities_Management.Service.Features.FiscalPeriodFeature;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using RetailCore_Securities_Management.Service.Features.LoginFeature;
using RetailCore_Securities_Management.Service.Util;
using LogLevel = Microsoft.Extensions.Logging.LogLevel;

namespace Securities_Maturity_Processing.Services
{
    public class MaturityProcessingService : IMaturityProcessorService
    {
        private readonly IGenericRepository<Product> _productRepo;
        private readonly IGenericRepository<SecurityBooking> _bookingRepo;
        private readonly IGenericRepository<PortfolioCategory> _portfolioRepo;
        private readonly IGenericRepository<SecurityTransaction> _transactionRepo;
        private readonly IGenericRepository<SecurityMaturityEodJob> _maturityJobRepo;
        private readonly IGenericRepository<CouponSchedule> _couponScheduleRepo;
        private readonly IGenericRepository<SecurityValuationEodEntry> _valuationEntryRepo;
        private readonly ILogger<MaturityProcessingService> _logger;
        private readonly IEocLogService _eocLogService;
        private readonly ILoginService _loginService;
        private readonly IHttpHelper _client;

        public MaturityProcessingService(
            IGenericRepository<Product> productRepo,
            IGenericRepository<SecurityBooking> bookingRepo,
            IGenericRepository<PortfolioCategory> portfolioRepo,
            IGenericRepository<SecurityTransaction> transactionRepo,
            IGenericRepository<SecurityMaturityEodJob> maturityJobRepo,
            IGenericRepository<CouponSchedule> couponScheduleRepo,
            IGenericRepository<SecurityValuationEodEntry> valuationEntryRepo,
            ILogger<MaturityProcessingService> logger,
            ILoginService loginService,
            IHttpHelper client,
            IEocLogService eocLogService)
        {
            _productRepo = productRepo;
            _bookingRepo = bookingRepo;
            _portfolioRepo = portfolioRepo;
            _transactionRepo = transactionRepo;
            _maturityJobRepo = maturityJobRepo;
            _couponScheduleRepo = couponScheduleRepo;
            _valuationEntryRepo = valuationEntryRepo;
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

            // Phase 5 — Valuation Engine dependency check (Option 3 for Interest Engine: rely on EOC ordering)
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
                         b.MaturityDate == coreBankingDate &&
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
                        InstrumentName = product.InstrumentName, // use product name, not booking SecurityName
                        SecurityName = booking.SecurityName,
                        MaturityDate = coreBankingDate,
                        FaceValue = booking.FaceValue,
                        CBN_NostroAccount = portfolio.CBN_NostroAccount,
                        FaceValueAccount = portfolio.FaceValueAccount,
                        NewInvestmentAccount = portfolio.NewInvestmentAccount,
                        Category = portfolio.Category,
                        Currency = product.Currency,
                        // Phase 1.5 — populate new audit fields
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
                    // Phase 1.2 — set Processing before GL call
                    job.Status = Status.Processing;
                    job.MaturityProcessingStatus = MaturityProcessingStatus.Processing;
                    await _maturityJobRepo.UpdateAsync(job);

                    journalRsp = await PostJournal(job);

                    if (journalRsp.IsSuccess)
                    {
                        job.IsSuccessful = true;
                        job.TransactionReference = journalRsp.value?.transactionId;
                        job.Remarks = journalRsp.responseDescription;
                        job.Status = Status.Completed;
                        job.MaturityProcessingStatus = MaturityProcessingStatus.Completed;
                        // Phase 1.7 — record principal redeemed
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

                    job.JournalResponse = JsonConvert.SerializeObject(journalRsp); // log GL response on the maturity job row
                    job.Updated_At = DateTime.UtcNow;

                    _logger.LogInformation("Maturity processed for {InstrumentName}", job.InstrumentName);
                }
                catch (Exception ex)
                {
                    // Phase 1.4 — increment then evaluate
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
                await InsertTransactionRecordFromJob(job, journalRsp);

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

            // Phase 2.1 — set Product.State = Matured only when ALL jobs for a ProductId succeeded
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

            // Phase 2.2 — update SecurityBooking.MaturityProcessingStatus
            foreach (var job in unprocessedJobs)
            {
                var booking = await _bookingRepo.GetByIdAsync(job.SecurityBookingId);
                if (booking == null) continue;

                booking.MaturityProcessingStatus = job.IsSuccessful
                    ? MaturityProcessingStatus.Completed
                    : MaturityProcessingStatus.Failed;
                await _bookingRepo.UpdateAsync(booking);

                // Phase 3.1 — cancel future coupon schedules on successful maturity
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

            // Phase 7.1 — completion log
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
            var creditAccount = job.Category == Portfolio_Type_Category.FVPL
                ? job.NewInvestmentAccount
                : job.FaceValueAccount;

            var journal = new JournalPostModel
            {
                currencyCode = job.Currency,
                reconciliationRemarks = $"Maturity Payment Of {job.FaceValue} For {job.SecurityName}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                // Phase 1.1 — use job.Id as requestId (idempotency key for GL)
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
                creditAccountNumber = creditAccount,
                creditAmount = job.FaceValue,
                creditNarration = $"Maturity Payment For {job.SecurityName}"
            });

            journal.ValidateJournalEod(job.Created_By_Branch);

            job.JournalPayload = JsonConvert.SerializeObject(journal); // capture exact payload sent to GL before posting
            return await PostJournalInternal(journal);
        }

        public async Task InsertTransactionRecordFromJob(SecurityMaturityEodJob job, JournalPostResponse journalPosting)
        {
            var transaction = new SecurityTransaction
            {
                Id = Guid.NewGuid(),
                SecurityBookingId = job.SecurityBookingId,
                SecurityName = job.InstrumentName,
                TradeDate = job.MaturityDate,
                ValueDate = job.MaturityDate,
                FaceValue = job.FaceValue,
                Currency = job.Currency,
                JournalPostingReference = journalPosting.value?.transactionId,
                IsCompleted = journalPosting.IsSuccess,
                IsJournalPosted = journalPosting.IsSuccess,
                JournalPayload = job.JournalPayload,  // propagate payload to transaction record
                JournalResponse = JsonConvert.SerializeObject(journalPosting), // propagate GL response to transaction record
                // Phase 6.1 — populate missing fields
                TransactionType = BookingTransactionType.Settlement,
                BookingTransactionType = BookingTransactionType.Settlement,
                Created_By = job.Created_By,
                Created_By_Branch = job.Created_By_Branch,
                Created_At = DateTime.UtcNow
            };
            transaction.SetSettlementNarration();
            await _transactionRepo.AddAsync(transaction);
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