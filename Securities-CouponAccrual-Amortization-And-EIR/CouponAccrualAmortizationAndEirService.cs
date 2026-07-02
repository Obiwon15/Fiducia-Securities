using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Infrastructure.Data;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model;
using RetailCore_Securities_Management.Service.Features.EocLogFeature;
using RetailCore_Securities_Management.Service.Features.FiscalPeriodFeature;
using RetailCore_Securities_Management.Service.Features.JobModels;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using RetailCore_Securities_Management.Service.Features.LoginFeature;
using RetailCore_Securities_Management.Service.Util;
using Securities_CouponAccrual_Amortization_And_EIR.Repositories;
using Securities_Daily_Interest_Accruals_Job.Repositories;

namespace Securities_CouponAccrual_Amortization_And_EIR;

public class CouponAccrualAmortizationAndEirService : ICouponAccrualAmortizationAndEirService
{
    private readonly ILogger<CouponAccrualAmortizationAndEirService> _logger;
    private readonly IEirInterestRepository _eirInterestRepository;
    private readonly ILoginService _loginService;
    private readonly IFiscalPeriod _fiscalPeriod;
    private readonly IEocLogService _eocLogService;
    private readonly IInterestAccrualRepository _interestAccrualRepository;
    private readonly IGenericRepository<Product> _productRepository;
    private readonly IGenericRepository<PortfolioCategory> _portfolioCategoryRepository;
    private readonly IHttpHelper _httpHelper;
    private readonly IEodRepository _eodRepository;
    private readonly IBondCalculationService _bondCalculationService;
    private readonly IJournalPostService _journalPostService;

    public CouponAccrualAmortizationAndEirService(
        ILogger<CouponAccrualAmortizationAndEirService> logger,
        IEirInterestRepository eirInterestRepository,
        ILoginService loginService,
        IFiscalPeriod fiscalPeriod,
        IEocLogService eocLogService,
        IInterestAccrualRepository interestAccrualRepository,
        IGenericRepository<Product> productRepository,
        IGenericRepository<PortfolioCategory> portfolioCategoryRepository,
        IHttpHelper httpHelper,
        IEodRepository eodRepository,
        IBondCalculationService bondCalculationService,
        IJournalPostService journalPostService)
    {
        _logger = logger;
        _eirInterestRepository = eirInterestRepository;
        _loginService = loginService;
        _fiscalPeriod = fiscalPeriod;
        _eocLogService = eocLogService;
        _interestAccrualRepository = interestAccrualRepository;
        _productRepository = productRepository;
        _portfolioCategoryRepository = portfolioCategoryRepository;
        _httpHelper = httpHelper;
        _eodRepository = eodRepository;
        _bondCalculationService = bondCalculationService;
        _journalPostService = journalPostService;
    }

    // ════════════════════════════════════════════════════════════════
    // MAIN ENTRY POINT — ORCHESTRATED INTEREST ENGINE
    // Runs Step-1 Coupon Accrual, Step-2 Amortization, Step-3 EIR Interest
    // ════════════════════════════════════════════════════════════════

    public async Task ProcessDailyEirInterest(EocRequestModel model)
    {
        var coreBankingDate = DateOnly.Parse(model.coreBankingDate);
        var processingJobId = model.eocRunId == Guid.Empty ? Guid.NewGuid() : model.eocRunId;
        var transactionReference = GenerateEirTransactionReference(processingJobId, coreBankingDate);
        LoginResponse? loginResponse =  await _loginService.SystemUserLogin();

        await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
        {
            RequestModel = model,
            ActivityStatus = ActivityStatus.Initiated.ToString(),
            LogMessage = $"Interest engine started for {coreBankingDate:yyyy-MM-dd}. Sequence: Step-1 Daily Coupon Accrual, Step-2 Daily Amortization, Step-3 Daily EIR Interest",
            LogLevel = LogLevel.Information.ToString(),
            AuditLogToken = loginResponse?.access,
            ImpactedDatabaseTables = ["InterestAccruals", "SecurityAmortization", "SecurityBookings"],
            HasActivityRunEnded = false,
            TotalSuccessful = 0,
            TotalFailed = 0,
            IsSuccess = true
        });

        try
        {
            // ── STEP 1: DAILY COUPON ACCRUAL ──
            _logger.LogInformation("Step-1 started: Daily coupon accrual processing for {Date}. TransactionReference={TransactionReference}",
                coreBankingDate,
                transactionReference);

            await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
            {
                RequestModel = model,
                ActivityStatus = ActivityStatus.Initiated.ToString(),
                LogMessage = $"Step-1 started: Daily coupon accrual processing for {coreBankingDate:yyyy-MM-dd}",
                LogLevel = LogLevel.Information.ToString(),
                AuditLogToken = loginResponse?.access,
                ImpactedDatabaseTables = ["InterestAccruals"],
                HasActivityRunEnded = false,
                TotalSuccessful = 0,
                TotalFailed = 0,
                IsSuccess = true
            });

            await ExecuteDailyCouponAccrualStep(model, loginResponse);

            _logger.LogInformation("Step-1 completed: Daily coupon accrual processing for {Date}. TransactionReference={TransactionReference}",
                coreBankingDate,
                transactionReference);

            await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
            {
                RequestModel = model,
                ActivityStatus = ActivityStatus.Successful.ToString(),
                LogMessage = $"Step-1 completed: Daily coupon accrual processing for {coreBankingDate:yyyy-MM-dd}",
                LogLevel = LogLevel.Information.ToString(),
                AuditLogToken = loginResponse.access,
                ImpactedDatabaseTables = ["InterestAccruals"],
                HasActivityRunEnded = false,
                TotalSuccessful = 1,
                TotalFailed = 0,
                IsSuccess = true
            });

            _logger.LogInformation("Step-2 started: Daily amortization processing for {Date}. TransactionReference={TransactionReference}",
                coreBankingDate,
                transactionReference);

            await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
            {
                RequestModel = model,
                ActivityStatus = ActivityStatus.Initiated.ToString(),
                LogMessage = $"Step-2 started: Daily amortization processing for {coreBankingDate:yyyy-MM-dd}",
                LogLevel = LogLevel.Information.ToString(),
                AuditLogToken = loginResponse.access,
                ImpactedDatabaseTables = ["SecurityAmortization"],
                HasActivityRunEnded = false,
                TotalSuccessful = 0,
                TotalFailed = 0,
                IsSuccess = true
            });

            // ── STEP 2: DAILY AMORTIZATION / ACCRETION ──
            await ExecuteDailyAmortizationStep(model, loginResponse);

            _logger.LogInformation("Step-2 completed: Daily amortization processing for {Date}. TransactionReference={TransactionReference}",
                coreBankingDate,
                transactionReference);

            await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
            {
                RequestModel = model,
                ActivityStatus = ActivityStatus.Successful.ToString(),
                LogMessage = $"Step-2 completed: Daily amortization processing for {coreBankingDate:yyyy-MM-dd}",
                LogLevel = LogLevel.Information.ToString(),
                AuditLogToken = loginResponse.access,
                ImpactedDatabaseTables = ["SecurityAmortization"],
                HasActivityRunEnded = false,
                TotalSuccessful = 1,
                TotalFailed = 0,
                IsSuccess = true
            });

            // ── STEP 3: DAILY EIR INTEREST (BOOK VALUE UPDATE) ──
            _logger.LogInformation("Step-3 started: Daily EIR interest processing for {Date}. TransactionReference={TransactionReference}",
                coreBankingDate,
                transactionReference);

            var totalDailyEirInterest = await _eirInterestRepository.ProcessDailyEirInterest(coreBankingDate);

            _logger.LogInformation(
                "Step-3 completed: Daily EIR interest processing for {Date}. TransactionReference={TransactionReference}. Total EIR Interest={TotalEirInterest}",
                coreBankingDate,
                transactionReference,
                totalDailyEirInterest);

            await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
            {
                RequestModel = model,
                ActivityStatus = ActivityStatus.Successful.ToString(),
                LogMessage = $"Interest engine completed for {coreBankingDate:yyyy-MM-dd}. Step-3 Daily EIR interest: {totalDailyEirInterest}",
                LogLevel = LogLevel.Information.ToString(),
                AuditLogToken = loginResponse.access,
                ImpactedDatabaseTables = ["InterestAccruals", "SecurityAmortization", "SecurityBookings"],
                HasActivityRunEnded = true,
                TotalSuccessful = 1,
                TotalFailed = 0,
                IsSuccess = true,
                LogObjects =
                [
                    new LogObject
                    {
                        amountToAccrue = totalDailyEirInterest
                    }
                ]
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Daily EIR interest engine failed for {Date}. TransactionReference={TransactionReference}",
                coreBankingDate,
                transactionReference);

            await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
            {
                RequestModel = model,
                ActivityStatus = ActivityStatus.Failed.ToString(),
                LogMessage = $"Interest engine failed for {coreBankingDate:yyyy-MM-dd}: {ex.Message}",
                LogLevel = LogLevel.Error.ToString(),
                AuditLogToken = loginResponse.access,
                ImpactedDatabaseTables = ["InterestAccruals", "SecurityAmortization", "SecurityBookings"],
                HasActivityRunEnded = true,
                TotalSuccessful = 0,
                TotalFailed = 1,
                IsSuccess = false,
                Errors = ex.Message
            });

            throw;
        }
    }

    // ════════════════════════════════════════════════════════════════
    // STEP 1 IMPLEMENTATION — DAILY COUPON ACCRUAL
    // Source parity: InterestAccrualService.ProcessDailyAccruals
    // ════════════════════════════════════════════════════════════════

    private async Task ExecuteDailyCouponAccrualStep(EocRequestModel model, LoginResponse loginResponse)
    {
        var coreBankingDate = DateOnly.Parse(model.coreBankingDate);
        var dateFrom = DateTime.Parse(model.coreBankingDate);
        var startOfDay = DateTime.SpecifyKind(dateFrom, DateTimeKind.Utc).StartofDay();
        try
        {
            var isHolidayData = await _fiscalPeriod.isFiscalPeriodHoliday(startOfDay, loginResponse.access);
            if (isHolidayData == null || isHolidayData.data == null || !isHolidayData.success)
            {
                throw new ValidationException($"Failed to retrieve holiday info for Date: {coreBankingDate}");
            }

            var processingInfo = new AccrualProcessingInfo
            {
                ProcessingDate = coreBankingDate,
                IsHolidayPeriod = isHolidayData.data.is_holiday,
                NextBusinessDay = isHolidayData.data.is_holiday ? DateOnly.Parse(isHolidayData.data.next_business_day) : null,
                ProcessingJobId = model.eocRunId,
                CoreBankingDate = coreBankingDate,
                StartTime = DateTime.UtcNow
            };

            var portfolioCategories = await _portfolioCategoryRepository.GetAllQueryable(p => !p.Deleted);
            if (portfolioCategories == null || !portfolioCategories.Any())
            {
                _logger.LogWarning("No active portfolio categories found for accrual processing on {Date}", coreBankingDate);
                return;
            }

            foreach (var portfolioCategory in portfolioCategories.ToList())
            {
                // Process accruals at portfolio category level using mapped products.
                var products = await _productRepository.GetAllQueryable(x => x.InterestBearingInstrumentType == portfolioCategory.Sub_Category);
                if (products == null || !products.Any())
                {
                    _logger.LogWarning("No products found for portfolio category {Category} on {Date}", portfolioCategory.Category, coreBankingDate);
                    continue;
                }

                processingInfo.ProductIds = products.Select(x => x.Id).ToArray();
                processingInfo.Portfolio_Type_Category = portfolioCategory.Category;
                processingInfo.TransactionReference = GenerateAccrualTransactionReference(Guid.NewGuid().ToString(), processingInfo.ProcessingDate);

                // Create batch accrual rows in DB before posting consolidated daily journal.
                var totalAccrualAmount = await _interestAccrualRepository.InsertAccrualBatchBooking(processingInfo);
                if (totalAccrualAmount == 0)
                {
                    _logger.LogInformation("No accrual amount for portfolio category {Category} on {Date}, skipping journal posting.", portfolioCategory.Category, coreBankingDate);
                    continue;
                }

                // For HTM portfolios, use InterestIncomeAccount first, then fallback to P&L account.
                var incomeAccount = portfolioCategory.Category == Portfolio_Type_Category.Amortized_Cost
                    && !string.IsNullOrEmpty(portfolioCategory.InterestIncomeAccount)
                    ? portfolioCategory.InterestIncomeAccount
                    : portfolioCategory.PorLAccount;

                var firstProduct = products.FirstOrDefault();
                var journalResponse = await PostToLedgerForDailyInterestAccural(
                    totalAccrualAmount,
                    portfolioCategory.CouponRecievableAccount,
                    incomeAccount,
                    firstProduct?.Currency ?? "NGN",
                    $"Daily Interest Accrual - {portfolioCategory.Category}",
                    firstProduct?.Approved_By_BranchName,
                    firstProduct?.Created_By_Branch,
                    processingInfo.TransactionReference,
                    loginResponse,
                    processingInfo.ProcessingDate);

                var accrualLedgerUpdate = new
                {
                    processingInfo.TransactionReference,
                    JournalPostingStatus = journalResponse.IsSuccess ? Status.Completed.ToString() : Status.Failed.ToString(),
                    JournalPostingError = journalResponse.ErrorMessage,
                    Status = journalResponse.IsSuccess ? Status.Completed : Status.Failed,
                };

                // Backfill posting status into accrual records for audit/reconciliation.
                await _interestAccrualRepository.UpdateAccrualJournalPostingStatus(accrualLedgerUpdate);
            }
        }
        catch(Exception ex)
        {

        }
    }

    // ════════════════════════════════════════════════════════════════
    // STEP 2 IMPLEMENTATION — DAILY AMORTIZATION / ACCRETION
    // Source parity: AmortizationService.ProcessAmortization
    // ════════════════════════════════════════════════════════════════

    private async Task ExecuteDailyAmortizationStep(EocRequestModel model, LoginResponse loginResponse)
    {
        var coreBankingDate = DateOnly.Parse(model.coreBankingDate);
        var dateFrom = DateTime.Parse(model.coreBankingDate);
        var startOfDay = DateTime.SpecifyKind(dateFrom, DateTimeKind.Utc).StartofDay();

        // Keep holiday lookup parity with existing amortization process behavior.
        await _fiscalPeriod.isFiscalPeriodHoliday(startOfDay, loginResponse.access);

        var inserted = _eodRepository.InsertAmortization(dateFrom.Date);
        if (inserted <= 0)
        {
            await _eocLogService.PublishNoRecordEocLog(model, 0);
            return;
        }

        var records = _eodRepository.GetSecurityAmortizations().ToList();
        if (!records.Any())
        {
            await _eocLogService.PublishNoRecordEocLog(model, 0);
            return;
        }

        var lastRecord = records.Last();
        const int batchSize = 1000;
        var batchProcessed = 0;

        await _eocLogService.PublishFirstEocLog(model, records.Count, "", $"Daily Security Amortization Started. Processing {records.Count} records");

        // Process in chunks to keep memory usage predictable on large books.
        while (batchProcessed < records.Count)
        {
            var activeBookings = records.Skip(batchProcessed).Take(batchSize).ToList();
            foreach (var booking in activeBookings)
            {
                var isLastActivity = booking == lastRecord;
                await ProcessSingleAmortizationRecord(booking, model, coreBankingDate, isLastActivity);
            }

            batchProcessed += batchSize;
        }
    }

    // ════════════════════════════════════════════════════════════════
    // STEP 2A — SINGLE HOLDING AMORTIZATION CALCULATION + POSTING
    // Applies: Daily Amortization = Daily EIR Interest - Daily Coupon Accrual
    // ════════════════════════════════════════════════════════════════

    private async Task ProcessSingleAmortizationRecord(SecurityAmortization record, EocRequestModel model, DateOnly coreBankingDate, bool lastActivity)
    {
        var message = string.Empty;
        var processing = new SecurityAmortizationProcessing();
        var postJournal = new JournalPostResponse();

        try
        {
            // For amortized-cost holdings, derive effective yield from bond analytics.
            var bondCal = new AppResponse<CalcInvestmentBondResponse>();
            var calBond = new CalcInvestmentBondModel();

            if (record.Portfolio_Type_Category == Portfolio_Type_Category.Amortized_Cost)
            {
                calBond.CleanPrice = record.InitialFaceValue == record.FaceValue ? record.InitialPrice : record.PurchasePriceOrInitailCarryingValue;
                calBond.FaceValue = record.InitialFaceValue;
                calBond.ValueDate = DateOnly.FromDateTime(record.ValueDate);
                calBond.MaturityDate = DateOnly.FromDateTime(record.MaturityDate);
                calBond.CouponRate = record.CouponRate;
                calBond.Interval = (SecurityPurchaseIntervals)record.CouponFrequency;
                bondCal = _bondCalculationService.AllBondCalc(calBond);
            }

            processing.Id = Guid.NewGuid();
            processing.SecurityName = record.SecurityName;
            processing.FaceValue = record.InitialFaceValue;
            processing.Price = record.PurchasePriceOrInitailCarryingValue;
            processing.CouponRate = record.CouponRate;
            processing.MaturityDate = record.MaturityDate;
            processing.PurchaseDate = record.CreatedAt;
            processing.LastAmortizationDate = coreBankingDate.ToDateTime(TimeOnly.MinValue);
            processing.CreatedAt = DateTime.UtcNow;
            processing.Consideration = record.Portfolio_Type_Category == Portfolio_Type_Category.Amortized_Cost
                ? bondCal?.Data?.BondConsideration ?? 0M
                : record.CurrentCarryingValue;
            processing.PurchasePrice = record.Portfolio_Type_Category == Portfolio_Type_Category.Amortized_Cost
                ? calBond.CleanPrice ?? 0M
                : 0M;

            if (record.Portfolio_Type_Category == Portfolio_Type_Category.Amortized_Cost && (bondCal == null || bondCal.Data == null))
            {
                processing.Message = $"{record.SecurityName} AllBondCal Failed";
                processing.DailyAmortizationAmount = 0M;
                processing.TotalDiscount = 0M;
                await _eodRepository.AddSecurityAmortizationProcessing(processing);
                return;
            }

            var dailyInput = await _eodRepository.GetDailyAmortizationInput(record.SecurityCode);
            var faceValue = dailyInput?.FaceValue ?? record.FaceValue;
            var openingBookValue = dailyInput?.OpeningBookValue ?? record.CurrentCarryingValue;
            var couponRate = dailyInput?.CouponRate ?? record.CouponRate;

            if (faceValue <= 0)
            {
                processing.Message = $"{record.SecurityName} skipped for amortization because holding Face Value is non-positive.";
                processing.DailyAmortizationAmount = 0M;
                processing.TotalDiscount = 0M;
                await _eodRepository.AddSecurityAmortizationProcessing(processing);
                return;
            }

            var portfolioEir = dailyInput?.PortfolioEIR > 0
                ? dailyInput.PortfolioEIR
                : (bondCal?.Data?.YieldRate > 0 ? bondCal.Data.YieldRate : couponRate);

            var dayFraction = 1M / ResolveDayCountDivisor(dailyInput?.DayCountBasis);
            var dailyCouponAccrual = Math.Round(faceValue * (couponRate / 100M) * dayFraction, 8);
            var dailyEirInterest = Math.Round(openingBookValue * (portfolioEir / 100M) * dayFraction, 8);
            var dailyAmortizationAmount = Math.Round(dailyEirInterest - dailyCouponAccrual, 8);
            var totalDiscount = record.InitialFaceValue - record.CurrentCarryingValue;

            processing.DailyAmortizationAmount = dailyAmortizationAmount;
            processing.TotalDiscount = totalDiscount;

            var consideration = record.Portfolio_Type_Category == Portfolio_Type_Category.Amortized_Cost
                ? bondCal?.Data?.BondConsideration ?? 0M
                : record.CurrentCarryingValue;

            postJournal = await JournalPostAmortization(record, dailyAmortizationAmount, consideration, model.branchCode);

            if (postJournal != null && postJournal.value != null && postJournal.IsSuccess && !postJournal.hasError)
            {
                message = $"{record.SecurityName}, Daily Amortization for booking {record.SecurityCode} is {dailyAmortizationAmount} (EIR Interest: {dailyEirInterest}, Coupon Accrual: {dailyCouponAccrual})";
                await _eocLogService.PublishEocLogSecurityAmortization(model, null, 0, true, lastActivity, postJournal.ErrorMessage, "", Environment.GetEnvironmentVariable(EnvNames.SecurityAssetGl), Environment.GetEnvironmentVariable(EnvNames.InterestIncomeGl));
            }
            else
            {
                message = $"{record.SecurityName} {postJournal?.ErrorMessage}";
                await _eocLogService.PublishEocLogSecurityAmortization(model, null, 0, false, lastActivity, postJournal?.ErrorMessage, "", Environment.GetEnvironmentVariable(EnvNames.SecurityAssetGl), Environment.GetEnvironmentVariable(EnvNames.InterestIncomeGl));
            }

            processing.Message = message;
            processing.Request = JsonConvert.SerializeObject(model);
            processing.Response = JsonConvert.SerializeObject(postJournal);
            await _eodRepository.AddSecurityAmortizationProcessing(processing);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "{SecurityName} Error processing amortization record", record.SecurityName);
            processing.Message = ex.Message;
            processing.Request = JsonConvert.SerializeObject(model);
            if (postJournal != null)
            {
                processing.Response = JsonConvert.SerializeObject(postJournal);
            }

            await _eodRepository.AddSecurityAmortizationProcessing(processing);
            await _eocLogService.PublishEocLogSecurityAmortization(model, null, 0, false, lastActivity, ex.Message, "", "", "");
        }
    }

    private static decimal ResolveDayCountDivisor(CountBasis? dayCountBasis)
    {
        // 1-day accrual principle: day fraction is 1 / basis.
        return dayCountBasis switch
        {
            CountBasis.Actual_360 => 360M,
            CountBasis.Thirty_360 => 360M,
            CountBasis.Actual_365 => 365M,
            _ => 365M
        };
    }

    // ════════════════════════════════════════════════════════════════
    // JOURNAL HELPERS
    // - Amortization entries (premium amortization / discount accretion)
    // - Daily coupon accrual entries
    // ════════════════════════════════════════════════════════════════

    private async Task<JournalPostResponse> JournalPostAmortization(SecurityAmortization amortization, decimal amount, decimal consideration, string branchCode)
    {
        var journal = new JournalPostModel
        {
            currencyCode = amortization.Currency,
            reconciliationRemarks = $"Amortization for {amortization.SecurityName} security",
            transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
            requestId = Guid.NewGuid().ToString(),
        };

        if (amortization.Portfolio_Type_Category == Portfolio_Type_Category.Amortized_Cost)
        {
            // HTM/Amortized Cost: post to portfolio income + premium/discount ledgers.
            var incomeAccount = !string.IsNullOrEmpty(amortization.InterestIncomeAccount)
                ? amortization.InterestIncomeAccount
                : !string.IsNullOrEmpty(amortization.PorLAccount)
                    ? amortization.PorLAccount
                    : Environment.GetEnvironmentVariable(EnvNames.InterestIncomeGl);

            if (amount >= 0)
            {
                // Discount accretion increases carrying amount and recognizes income.
                var discountAccount = !string.IsNullOrEmpty(amortization.DiscountPremiumAccount)
                    ? amortization.DiscountPremiumAccount
                    : Environment.GetEnvironmentVariable(EnvNames.SecurityAssetGl);

                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = discountAccount,
                    debitAmount = Math.Abs(amount),
                    debitNarration = $"Discount Accretion for {amortization.SecurityName}"
                });

                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = incomeAccount,
                    creditAmount = Math.Abs(amount),
                    creditNarration = $"Discount Accretion Income for {amortization.SecurityName}"
                });
            }
            else
            {
                // Premium amortization reduces carrying amount and offsets income.
                var premiumAccount = !string.IsNullOrEmpty(amortization.PremiumAccount)
                    ? amortization.PremiumAccount
                    : Environment.GetEnvironmentVariable(EnvNames.SecurityAssetGl);

                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = incomeAccount,
                    debitAmount = Math.Abs(amount),
                    debitNarration = $"Premium Amortisation for {amortization.SecurityName}"
                });

                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = premiumAccount,
                    creditAmount = Math.Abs(amount),
                    creditNarration = $"Premium Amortisation for {amortization.SecurityName}"
                });
            }
        }
        else
        {
            // Non-HTM fallback: keep existing legacy GL behavior.
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = Environment.GetEnvironmentVariable(EnvNames.InterestIncomeGl),
                debitAmount = Math.Abs(amount),
                debitNarration = $"Amortization for {amortization.SecurityName} security"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = Environment.GetEnvironmentVariable(EnvNames.SecurityAssetGl),
                creditAmount = Math.Abs(amount),
                creditNarration = $"Amortization for {amortization.SecurityName} security"
            });
        }

        journal.ValidateJournalEod(branchCode);
        return await _journalPostService.PostJournal(journal, null, null);
    }

    private async Task<JournalPostResponse> PostToLedgerForDailyInterestAccural(
        decimal interest,
        string couponRecievableAccount,
        string porLAccount,
        string currencyCode,
        string productType,
        string? approvedByBranchName,
        string? createdByBranch,
        string transactionId,
        LoginResponse token,
        DateOnly coreBankingDate)
    {
        try
        {
            if (string.IsNullOrEmpty(couponRecievableAccount) || string.IsNullOrEmpty(porLAccount))
            {
                return new JournalPostResponse
                {
                    hasError = true,
                    IsSuccess = false,
                    ErrorMessage = "Interest account or expenseAccount account is null or empty",
                    requestId = transactionId
                };
            }

            var journalLedgerPost = new JournalPostModel
            {
                requestId = transactionId,
                debitEntries =
                [
                    new()
                    {
                        debitAmount = interest,
                        debitAccountNumber = couponRecievableAccount,
                        debitNarration = $"Daily coupon accrual receivable for {productType} - {transactionId}"
                    }
                ],
                creditEntries =
                [
                    new()
                    {
                        creditAmount = interest,
                        creditAccountNumber = porLAccount,
                        creditNarration = $"Daily coupon interest income for {productType} - {transactionId}"
                    }
                ],
                currencyCode = currencyCode,
                reconciliationRemarks = $"Investment Daily interest for {productType} - {transactionId}",
                transactionSubSource = TransactionSubSource.DEPOSITINTERESTACCRUAL,
                valueDate = coreBankingDate,
                transactionCategory = TransactionCategory.SI,
                ChannelId = "EOC_001"
            };

            var result = await PostJournalDailyEod(
                journalLedgerPost,
                approvedByBranchName,
                createdByBranch,
                currencyCode,
                token,
                coreBankingDate);

            result.requestId = transactionId;
            return result;
        }
        catch (Exception ex)
        {
            return new JournalPostResponse
            {
                hasError = true,
                IsSuccess = false,
                ErrorMessage = ex.Message,
                requestId = transactionId
            };
        }
    }

    private async Task<JournalPostResponse> PostJournalDailyEod(
        JournalPostModel model,
        string? approvedByBranchName,
        string? createdByBranch,
        string currencyCode,
        LoginResponse token,
        DateOnly coreBankingDate)
    {
        try
        {
            model.valueDate = coreBankingDate;
            // EOD jobs must stamp common metadata consistently for auditability.
            JournalDefaultsForEod(model, approvedByBranchName, createdByBranch, currencyCode, coreBankingDate);

            var baseUrl = Environment.GetEnvironmentVariable(EnvNames.journalPostingUrl);
            var url = $"{baseUrl}/postjournal";

            var result = await _httpHelper.PostDatawithkey<JournalPostResponse>(model, url, token.access, EnvNames.ServiceKey, true);

            if (!result.status && result.message != null && result.message.Contains("ERROR401", StringComparison.OrdinalIgnoreCase))
            {
                token = await _loginService.SystemUserLogin();
                result = await _httpHelper.PostDatawithkey<JournalPostResponse>(model, url, token.access, EnvNames.ServiceKey, true);
            }

            if (!result.status)
            {
                return new JournalPostResponse
                {
                    hasError = true,
                    IsSuccess = false,
                    ErrorMessage = result.message,
                    requestId = model.requestId
                };
            }

            return result.data;
        }
        catch (Exception ex)
        {
            return new JournalPostResponse
            {
                hasError = true,
                IsSuccess = false,
                ErrorMessage = ex.Message,
                requestId = model.requestId
            };
        }
    }

    private static void JournalDefaultsForEod(
        JournalPostModel model,
        string? approvedByBranchName,
        string? createdByBranch,
        string currencyCode,
        DateOnly coreBankingDate)
    {
        model.approvedBy = Environment.GetEnvironmentVariable(EnvNames.EodUser);
        model.postedBy = Environment.GetEnvironmentVariable(EnvNames.EodUser);
        model.InitiatedBy = Environment.GetEnvironmentVariable(EnvNames.EodUser);
        model.InitiatedByBranchCode = string.IsNullOrEmpty(createdByBranch) ? Guid.Empty.ToString() : createdByBranch;
        model.PostedByBranchCode = model.InitiatedByBranchCode;
        model.ApprovedByBranchCode = string.IsNullOrEmpty(approvedByBranchName) ? Guid.Empty.ToString() : approvedByBranchName;
        model.currencyCode = currencyCode ?? "NGN";
        model.valueDate = coreBankingDate;

        var processingTime = new DateTime(DateTime.UtcNow.Date.Year, DateTime.UtcNow.Date.Month, DateTime.UtcNow.Date.Day, 2, 0, 0, DateTimeKind.Utc);
        model.approvedDate = processingTime;
        model.postedDate = processingTime;
        model.InitiatedDate = processingTime;
    }

    private static string GenerateAccrualTransactionReference(string bookingId, DateOnly processingDate)
    {
        return $"ACCR_{bookingId}_{processingDate:yyyyMMdd}_{Guid.NewGuid().ToString("N").Substring(0, 8)}";
    }

    private static string GenerateEirTransactionReference(Guid eocRunId, DateOnly processingDate)
    {
        return $"EIR_{eocRunId}_{processingDate:yyyyMMdd}_{Guid.NewGuid().ToString("N")[..8]}";
    }
}
