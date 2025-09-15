using Microsoft.Identity.Client;
using Newtonsoft.Json;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Infrastructure.Migrations;
using RetailCore_Securities_Management.Service.Features.EocLogFeature;
using RetailCore_Securities_Management.Service.Features.FiscalPeriodFeature;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using RetailCore_Securities_Management.Service.Features.LoginFeature;
using RetailCore_Securities_Management.Service.Features.NotificationFeature.Model;
using RetailCore_Securities_Management.Service.Util;
using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using System.Linq;
using System.Runtime.InteropServices.Marshalling;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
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
        private readonly ILogger<MaturityProcessingService> _logger;
        private readonly IEocLogService _eocLogService;
        private readonly IFiscalPeriod _fiscalPeriod;
        private readonly ILoginService _loginService;
        private readonly IHttpHelper _client;


        public MaturityProcessingService(IGenericRepository<Product> productRepo, IGenericRepository<SecurityBooking> bookingRepo, IGenericRepository<PortfolioCategory> portfolioRepo, IGenericRepository<SecurityTransaction> transactionRepo, IGenericRepository<SecurityMaturityEodJob> maturityJobRepo, ILogger<MaturityProcessingService> logger, IFiscalPeriod fiscalPeriod, ILoginService loginService, IHttpHelper client, IEocLogService eocLogService)
        {
            _productRepo = productRepo;
            _bookingRepo = bookingRepo;
            _portfolioRepo = portfolioRepo;
            _transactionRepo = transactionRepo;
            _maturityJobRepo = maturityJobRepo;
            _logger = logger;
            _fiscalPeriod = fiscalPeriod;
            _loginService = loginService;
            _client = client;
            _eocLogService = eocLogService;
        }

        public async Task<string> ProcessMaturingSecuritiesAsync(EocRequestModel model)
        {
            var coreBankingDate = DateOnly.Parse(model.coreBankingDate);

            // EOC audit log for process start
            await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
            {
                RequestModel = model,
                ActivityStatus = "Initiated",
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

            var maturingProducts = await _productRepo.GetAsync(x => x.MaturityDate == coreBankingDate && x.State == ProductState.Active);

            var maturityJobEntries = new List<SecurityMaturityEodJob>();

            foreach (var product in maturingProducts)
            {
                var bookings = await _bookingRepo.GetAsync(b => b.SecurityName == product.SecurityName && b.MaturityDate == coreBankingDate && b.Deleted == false);

                if (!bookings.Any())
                {
                    _logger.LogWarning($"No bookings found for {product.InstrumentName}");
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
                    // Check if a maturity job for this booking already exists
                    var existingJob = await _maturityJobRepo.GetBy(x =>
                        x.ProductId == product.Id &&
                        x.SecurityBookingId == booking.Id &&
                        x.MaturityDate == coreBankingDate);

                    if (existingJob != null)
                    {
                        _logger.LogInformation($"Skipping existing maturity job for BookingId: {booking.Id}, ProductId: {product.Id}");
                        continue;
                    }

                    var subCategory = TryParseCategory(product.InstrumentName);

                    var portfolio = await _portfolioRepo.GetBy(x => x.Category == booking.Portfolio_Type_Category && x.Deleted == false && x.Sub_Category == subCategory && x.State == ProductState.Active);

                    if (portfolio == null)
                    {
                        _logger.LogError($"Missing portfolio for {bookings.First().Portfolio_Type_Category}");
                        continue;
                    }

                    maturityJobEntries.Add(new SecurityMaturityEodJob
                    {
                        Id = Guid.NewGuid(),
                        ProductId = product.Id,
                        SecurityBookingId = booking.Id,
                        InstrumentName = booking.SecurityName,
                        SecurityName = booking.SecurityName,
                        MaturityDate = coreBankingDate,
                        FaceValue = booking.FaceValue,
                        CBN_NostroAccount = portfolio.CBN_NostroAccount,
                        FaceValueAccount = portfolio.FaceValueAccount,
                        NewInvestmentAccount = portfolio.NewInvestmentAccount,
                        Category = portfolio.Category,
                        IsSuccessful = false,
                        RetryCount = 0,
                        IsFinalFailure = false,
                        Created_At = DateTime.UtcNow,
                        Created_By = model.eocRunName,
                        Created_By_Branch = model.branchCode,
                        Created_By_BranchName = model.branchName,
                        Created_By_Id = model.id,
                        Currency = product.Currency,
                        EocRequestModel = JsonConvert.SerializeObject(model)
                    });
                }
            }

            if (maturityJobEntries.Any())
                await _maturityJobRepo.AddManyAsync(maturityJobEntries);

            await ExecuteTransaction(model);
            var logObjects = maturityJobEntries
                .Select(job => new LogObject
                {
                    accountNumber = job.CBN_NostroAccount,
                    amountToAccrue = job.FaceValue
                }).ToList();
            var logmessage = $"Maturity Processing initiated for {maturityJobEntries.Count} securities with total face value {maturityJobEntries.Sum(x => x.FaceValue)}";

            await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
            {
                RequestModel = model,
                ActivityStatus = ActivityStatus.Successful.ToString(),
                LogMessage = logmessage,
                LogLevel = LogLevel.Information.ToString(),
                AuditLogToken = "Null",
                ImpactedDatabaseTables = ["SecurityMaturityEodJob"],
                HasActivityRunEnded = false,
                TotalSuccessful = 0,
                TotalFailed = 0,
                IsSuccess = false,
                LogObjects = logObjects
            });
            return "DONE";
        }

        public async Task ExecuteTransaction(EocRequestModel model)
        {
            var unprocessedJobs = await _maturityJobRepo.GetAsync(x => !x.IsSuccessful && !x.IsFinalFailure && x.Status == Status.Pending);
            var journalRsp = new JournalPostResponse();
            var journalReq = new JournalPostModel();

            foreach (var job in unprocessedJobs)
            {
                try
                {
                    journalRsp = await PostJournal(job);

                    if (journalRsp.IsSuccess)
                    {
                        job.IsSuccessful = true;
                        job.TransactionReference = journalRsp.value?.transactionId;
                        job.Remarks = journalRsp.responseDescription;
                        job.Status = Status.Completed;

                        await _productRepo.UpdateAsync(new Product
                        {
                            State = ProductState.Inactive
                        });
                    }
                    else if (journalRsp.hasError)
                    {
                        job.FailureReason = journalRsp.ErrorMessage;
                        job.Remarks = $"Failed: {journalRsp.ErrorMessage}";
                        job.IsFinalFailure = journalRsp.hasError;

                        _logger.LogInformation(journalRsp?.ErrorMessage ?? $"Journal Posting error {journalRsp.ErrorMessage} for {job.Id} | {job.InstrumentName}");
                    }
                    else
                    {
                        job.FailureReason = journalRsp.ErrorMessage ?? "unable to process journal posting";
                        job.Remarks = $"Failed: {journalRsp.ErrorMessage}";
                        job.IsFinalFailure = true;

                        _logger.LogInformation(journalRsp?.ErrorMessage ?? $"Journal Posting returned Null for {job.Id} | {job.InstrumentName}");
                    }

                    job.JournalPayload = JsonConvert.SerializeObject(journalReq);
                    job.JournalResponse = JsonConvert.SerializeObject(journalRsp);
                    job.Updated_At = DateTime.UtcNow;


                    _logger.LogInformation($"Maturity processed for {job.InstrumentName}");
                }
                catch (Exception ex)
                {
                    job.RetryCount += 1;
                    job.FailureReason = ex.Message;
                    job.Remarks = $"Failed: {ex.Message}";
                    job.IsFinalFailure = job.RetryCount >= 3;
                    _logger.LogError(ex, $"Failed processing {job.InstrumentName}");

                    await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                    {
                        RequestModel = model,
                        ActivityStatus = ActivityStatus.Failed.ToString(),
                        LogMessage = ex.Message,
                        LogLevel = LogLevel.Error.ToString(),
                        AuditLogToken = "Null",
                        ImpactedDatabaseTables = ["SecurityMaturityEodJob"],
                        HasActivityRunEnded = false,
                        TotalSuccessful = 0,
                        TotalFailed = 0,
                        IsSuccess = false,
                        LogObjects = [],
                    });
                }

                await _maturityJobRepo.UpdateAsync(job);
                await InsertTransactionRecordFromJob(job, journalRsp);

                await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                {
                    RequestModel = model,
                    ActivityStatus = job.IsFinalFailure ? ActivityStatus.Failed.ToString() : ActivityStatus.Successful.ToString(),
                    LogMessage = job.Remarks,
                    LogLevel = job.IsFinalFailure ? LogLevel.Error.ToString() : LogLevel.Information.ToString(),
                    AuditLogToken = "Null",
                    ImpactedDatabaseTables = ["SecurityMaturityEodJob"],
                    HasActivityRunEnded = !job.IsFinalFailure,
                    TotalSuccessful = 0,
                    TotalFailed = 0,
                    IsSuccess = !job.IsFinalFailure,
                    LogObjects = [],
                });
            }

            // Completion log after all jobs processed
           /* await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
            {
                RequestModel = model,
                ActivityStatus = failCount == 0 ? ActivityStatus.Successful.ToString() : ActivityStatus.Failed.ToString(),
                LogMessage = $"Completed maturity processing. Success: {successCount}, Failed: {failCount}",
                LogLevel = failCount == 0 ? LogLevel.Information.ToString() : LogLevel.Error.ToString(),
                AuditLogToken = "Null",
                ImpactedDatabaseTables = ["SecurityMaturityEodJob"],
                HasActivityRunEnded = true,
                TotalSuccessful = successCount,
                TotalFailed = failCount,
                IsSuccess = failCount == 0,
                LogObjects = [],
            });*/
        }

        public async Task<JournalPostResponse> PostJournal(SecurityMaturityEodJob job)
        {

            var creditAccount = job.Category == Portfolio_Type_Category.FVPL ? job.NewInvestmentAccount : job.FaceValueAccount;

            var journal = new JournalPostModel
            {
                currencyCode = job.Currency,
                reconciliationRemarks = $"Maturity Payment Of {job.FaceValue} For {job.SecurityName}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                requestId = Guid.NewGuid().ToString(),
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

            return await PostJournal(journal, null, null);
        }

        public async Task InsertTransactionRecordFromJob(SecurityMaturityEodJob job, JournalPostResponse journalPosting)
        {
            var transaction = new SecurityTransaction
            {
                SecurityBookingId = job.SecurityBookingId,
                TradeDate = job.MaturityDate,
                ValueDate = job.MaturityDate,
                FaceValue = job.FaceValue,
                SecurityName = job.InstrumentName,
                Currency = job.Currency,
                JournalPostingReference = journalPosting.value?.transactionId,
                //Narration = $"Journal posted for maturity of {job.InstrumentName}",
                IsCompleted = journalPosting.IsSuccess,
                IsJournalPosted = journalPosting.IsSuccess,
                JournalPayload = job.JournalPayload,
                JournalResponse = JsonConvert.SerializeObject(journalPosting),
            };
            transaction.Narration = SettlementNarrationHelper.GenerateSettlementNarration(transaction);
            await _transactionRepo.AddAsync(transaction);
        }

        public async Task<JournalPostResponse> PostJournal(JournalPostModel model, AppUser user, string token)
        {
            var baseUrl = Environment.GetEnvironmentVariable(EnvNames.AccountingUrl);

            var url = $"{baseUrl}/postjournal/investment";

            _logger.LogInformation($" JournalPost Request: {JsonConvert.SerializeObject(model)}");

            var result = await _client.PostDatawithkey<JournalPostResponse>(model, url, token, "", true);

            _logger.LogInformation($" JournalPost Response: {JsonConvert.SerializeObject(result)}");

            if (!result.status)
                return new JournalPostResponse { ErrorMessage = result.message };

            if (!result.data.IsSuccess)
                return new JournalPostResponse { ErrorMessage = $"{string.Join(",", result.data?.errors?.Values.SelectMany(e => e).Select(er => er).ToArray())}" };

            return result.data;
        }

        private static readonly Dictionary<string, Security_Category> _map = new(StringComparer.OrdinalIgnoreCase)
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