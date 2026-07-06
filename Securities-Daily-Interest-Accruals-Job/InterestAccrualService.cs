using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure.Data;
using RetailCore_Securities_Management.Service.Features.EocLogFeature;
using RetailCore_Securities_Management.Service.Features.FiscalPeriodFeature;
using RetailCore_Securities_Management.Service.Features.JobModels;
using RetailCore_Securities_Management.Service.Features.LoginFeature;
using Securities_Daily_Interest_Accruals_Job.Repositories;
using System.ComponentModel.DataAnnotations;

namespace Securities_Daily_Interest_Accruals_Job;

public class InterestAccrualService : IInterestAccrualService
{
    private readonly ILoginService _loginService;
    private readonly IFiscalPeriod _fiscalPeriod;
    private readonly IGenericRepository<InterestAccrual> _interestAccruals;
    private readonly ILogger<InterestAccrualService> _logger;
    private readonly IGenericRepository<Product> _productRepository;
    private readonly IGenericRepository<PortfolioCategory> _portfolioCategoryRepository;
    private const int MAX_RETRY_ATTEMPTS = 3;
    private readonly IHttpHelper _httpHelper;
    private readonly IEocLogService _eocLogService;
    private readonly IInterestAccrualRepository _interestAccrualRepository;

    public InterestAccrualService(
        IGenericRepository<Product> productRepository,
        IGenericRepository<InterestAccrual> interestAccruals,
        IGenericRepository<PortfolioCategory> portfolioCategoryRepository,
        ILoginService loginService,
        IFiscalPeriod fiscalPeriod,
        IHttpHelper httpHelper,
        ILogger<InterestAccrualService> logger,
        IEocLogService eocLogService,
        IInterestAccrualRepository interestAccrualRepository)
    {
        _productRepository = productRepository;
        _logger = logger;
        _interestAccruals = interestAccruals;
        _portfolioCategoryRepository = portfolioCategoryRepository;
        _loginService = loginService;
        _fiscalPeriod = fiscalPeriod;
        _httpHelper = httpHelper;
        _eocLogService = eocLogService;
        _interestAccrualRepository = interestAccrualRepository;
    }

    public async Task ProcessDailyAccruals(EocRequestModel model)
    {
        var coreBankingDate = DateOnly.Parse(model.coreBankingDate);
        var dateFrom = DateTime.Parse(model.coreBankingDate);
        var startofday = DateTime.SpecifyKind(dateFrom, DateTimeKind.Utc).StartofDay();

        var loginResponse = await _loginService.SystemUserLogin();
        try
        {
            _logger.LogInformation("Starting daily interest accrual processing for Date: {coreBankingDate}", coreBankingDate);

            // EOC log for starting daily accrual
            await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
            {
                RequestModel = model,
                ActivityStatus = ActivityStatus.Initiated.ToString(),
                LogMessage = $"Starting daily interest accrual processing for Date: {coreBankingDate}",
                LogLevel = LogLevel.Information.ToString(),
                AuditLogToken = loginResponse.access,
                ImpactedDatabaseTables = new List<string> { "InterestAccruals" },
                HasActivityRunEnded = false,
                TotalSuccessful = 0,
                TotalFailed = 0,
                IsSuccess = true,
                LogObjects = new List<LogObject>
                {
                    new LogObject()
                }
            });

            var loginToken = loginResponse.access;
            var isHolidayData = await _fiscalPeriod.isFiscalPeriodHoliday(startofday, loginToken);
            if (isHolidayData == null || isHolidayData.data == null || !isHolidayData.success)
            {
                var message = $"Failed to retrieve holiday info for Date: {coreBankingDate}";
                _logger.LogWarning("Failed to retrieve holiday info for Date: {coreBankingDate}. Message: {Message} Model: {Model}",
                    coreBankingDate, message, model);
                throw new ValidationException(message);
            }

            var processingInfo = new AccrualProcessingInfo
            {
                ProcessingDate = coreBankingDate,
                IsHolidayPeriod = isHolidayData.data.is_holiday,
                NextBusinessDay = isHolidayData.data.is_holiday ?
                     DateOnly.Parse(isHolidayData.data.next_business_day) : null,
                ProcessingJobId = model.eocRunId,
                CoreBankingDate = coreBankingDate,
                StartTime = DateTime.UtcNow
            };

            var created_By = Environment.GetEnvironmentVariable(EnvNames.EodUser);
            // Get portfolio GL accounts
            var portfolioCategories = await _portfolioCategoryRepository.GetAllQueryable(p => !p.Deleted);
            if (portfolioCategories == null || !portfolioCategories.Any())
            {
                _logger.LogWarning("No active portfolio categories found for accrual processing on {Date}", coreBankingDate);
                return;
            }

            foreach (var portfolioCategory in portfolioCategories.ToList())
            {
                var productIds = await _productRepository.GetAllQueryable(x => x.InterestBearingInstrumentType == portfolioCategory.Sub_Category);
                if (productIds == null || !productIds.Any())
                {
                    _logger.LogWarning("No products found for portfolio category {Category} on {Date}", portfolioCategory.Category, coreBankingDate);
                    continue;
                }
                processingInfo.ProductIds = productIds?.Select(x => x.Id).ToArray();
                processingInfo.Portfolio_Type_Category = portfolioCategory.Category;
                processingInfo.TransactionReference = GenerateTransactionReference(Guid.NewGuid().ToString(), processingInfo.ProcessingDate);
                var totalAccrualAmount = await _interestAccrualRepository.InsertAccrualBatchBooking(processingInfo);
                _logger.LogInformation(
                    "Inserted accrual records for portfolio category {PortfolioCategory} on date {CoreBankingDate} with Transaction id {TransactionReference}. TotalAccrualAmount: {TotalAccrualAmount}",
                    portfolioCategory.Category, coreBankingDate, processingInfo.TransactionReference, totalAccrualAmount);

                var logmessage = $"Daily Security Accrual Started. Processing total Accrual Amount of {totalAccrualAmount}";
                if (totalAccrualAmount > 0)
                {
                    await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                    {
                        RequestModel = model,
                        ActivityStatus = ActivityStatus.Initiated.ToString(),
                        LogMessage = logmessage,
                        LogLevel = LogLevel.Information.ToString(),
                        AuditLogToken = loginToken,
                        ImpactedDatabaseTables = ["InterestAccruals"],
                        HasActivityRunEnded = false,
                        TotalSuccessful = 0,
                        TotalFailed = 0,
                        IsSuccess = true,
                        LogObjects =
                        [
                            new LogObject
                        {
                            accountNumber =  portfolioCategory.CouponRecievableAccount,
                            amountToAccrue = totalAccrualAmount,
                        }
                        ]
                    });
                }

                if (totalAccrualAmount == 0)
                {
                    _logger.LogInformation("No accrual amount for portfolio category {Category} on {Date}, skipping journal posting.", portfolioCategory.Category, coreBankingDate);
                    continue;
                }

                // For HTM (Amortized_Cost): use InterestIncomeAccount if available, otherwise fall back to PorLAccount
                // Per HTM Spec: DR Accrued Interest Receivable, CR Interest Income (EIR-based)
                var incomeAccount = portfolioCategory.Category == Portfolio_Type_Category.Amortized_Cost
                    && !string.IsNullOrEmpty(portfolioCategory.InterestIncomeAccount)
                    ? portfolioCategory.InterestIncomeAccount
                    : portfolioCategory.PorLAccount;

                // Prepare journal entries using portfolio accounts
                var journalResponse = await PostToLedgerForDailyInterestAccural(
                                totalAccrualAmount,
                                portfolioCategory.CouponRecievableAccount,  // Debit - Accrued Interest Receivable
                                incomeAccount,  // Credit - Interest Income Account (EIR-based for HTM)
                                productIds?.FirstOrDefault()?.Currency ?? "NGN",
                                $"Daily Interest Accrual - {portfolioCategory.Category}",
                                  productIds?.FirstOrDefault()?.Approved_By_BranchName,
                                 productIds?.FirstOrDefault()?.Created_By_Branch,
                                processingInfo.TransactionReference,
                                loginResponse,
                                processingInfo.ProcessingDate);

                if (!journalResponse.IsSuccess)
                {
                    _logger.LogError("Failed to post journal for booking {BookingId}: {Error}",
                        processingInfo.ProcessingJobId, journalResponse.ErrorMessage);
                    await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                    {
                        RequestModel = model,
                        ActivityStatus = ActivityStatus.Failed.ToString(),
                        LogMessage = $"Failed to post journal for booking {processingInfo.ProcessingJobId}: {journalResponse.ErrorMessage}",
                        LogLevel = LogLevel.Error.ToString(),
                        AuditLogToken = loginToken,
                        ImpactedDatabaseTables = ["InterestAccruals"],
                        HasActivityRunEnded = true,
                        TotalSuccessful = 0,
                        TotalFailed = 1,
                        IsSuccess = false,
                        Errors = journalResponse.ErrorMessage,
                    });
                }
                else
                {
                    _logger.LogInformation(
                        "Successfully posted accrual for booking {BookingId}, Amount: {Amount}, Portfolio: {Portfolio}",
                        processingInfo.ProcessingJobId,
                        totalAccrualAmount,
                        portfolioCategory.Category);

                    await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                    {
                        RequestModel = model,
                        ActivityStatus = ActivityStatus.Successful.ToString(),
                        LogMessage = $"Daily Security Accrual Completed. Processed total Accrual Amount of {totalAccrualAmount}",
                        LogLevel = LogLevel.Information.ToString(),
                        AuditLogToken = loginToken,
                        ImpactedDatabaseTables = ["InterestAccruals"],
                        HasActivityRunEnded = true,
                        TotalSuccessful = 1,
                        TotalFailed = 0,
                        IsSuccess = true,
                        LogObjects =
                        [
                            new LogObject
                            {
                                accountNumber = portfolioCategory.CouponRecievableAccount,
                                amountToAccrue = totalAccrualAmount,
                                calculatedInterest = totalAccrualAmount,
                            }
                        ]
                    });
                }

                var accuralLedgerUpdate = new
                {
                    processingInfo.TransactionReference,
                    JournalPostingStatus = journalResponse.IsSuccess ? Status.Completed.ToString() : Status.Failed.ToString(),
                    JournalPostingError = journalResponse.ErrorMessage,
                    Status = journalResponse.IsSuccess ? Status.Completed : Status.Failed,
                };

                try
                {
                    var updatedRecord = await _interestAccrualRepository.UpdateAccrualJournalPostingStatus(accuralLedgerUpdate);
                }
                catch (Exception updateEx)
                {
                    _logger.LogError(updateEx, "Failed to update accrual journal posting status for bookings {ProcessingJobId}", processingInfo.ProcessingJobId);
                    await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                    {
                        RequestModel = model,
                        ActivityStatus = ActivityStatus.Failed.ToString(),
                        LogMessage = $"Failed to update accrual journal posting status for bookings {processingInfo.ProcessingJobId}: {updateEx.Message}",
                        LogLevel = LogLevel.Error.ToString(),
                        AuditLogToken = loginToken,
                        ImpactedDatabaseTables = ["InterestAccruals"],
                        HasActivityRunEnded = true,
                        TotalSuccessful = 0,
                        TotalFailed = 1,
                        IsSuccess = false,
                        Errors = updateEx.Message,
                    });
                }
            }

            _logger.LogInformation(
                "Completed daily interest accrual processing for date: {coreBankingDate}. " +
                "Processed: {ProcessedCount}, Errors: {ErrorCount}",
                coreBankingDate, processingInfo.ProcessedCount, processingInfo.ErrorCount);

            // If holiday period, log next processing date
            if (processingInfo.IsHolidayPeriod)
            {
                _logger.LogInformation(
                    "Holiday period detected. Next processing date: {NextBusinessDay}",
                    processingInfo.NextBusinessDay);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing daily accruals for date {coreBankingDate}", coreBankingDate);
            await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
            {
                RequestModel = model,
                ActivityStatus = ActivityStatus.Failed.ToString(),
                LogMessage = $"Error processing daily accruals for date {coreBankingDate}: {ex.Message}",
                LogLevel = LogLevel.Error.ToString(),
                AuditLogToken = loginResponse.access,
                ImpactedDatabaseTables = ["InterestAccruals"],
                HasActivityRunEnded = true,
                TotalSuccessful = 0,
                TotalFailed = 1,
                IsSuccess = false,
                Errors = ex.Message,
            });
            throw;
        }
    }
    private string GenerateTransactionReference(string bookingId, DateOnly processingDate)
    {
        return $"ACCR_{bookingId}_{processingDate:yyyyMMdd}_{Guid.NewGuid().ToString("N").Substring(0, 8)}";
    }

    private async Task<JournalPostResponse> PostToLedgerForDailyInterestAccural(
        decimal interest,
        string couponRecievableAccount,
        string porLAccount,
        string currencyCode,
        string producttype,
        string approved_By_BranchName,
        string created_By_Branch,
        string transactionId,
        LoginResponse token,
        DateOnly coreBankingDate)
    {
        var result = new JournalPostResponse();
        var postingLogInfo = new Dictionary<string, object>
        {
            ["TransactionId"] = transactionId,
            ["InterestAccount"] = couponRecievableAccount,
            ["ExpenseAccount"] = porLAccount,
            ["Amount"] = interest,
            ["Currency"] = currencyCode,
            ["ValueDate"] = coreBankingDate,
            ["ProductType"] = producttype
        };

        try
        {
            if (string.IsNullOrEmpty(couponRecievableAccount) || string.IsNullOrEmpty(porLAccount))
            {
                var error = "Interest account or expenseAccount account is null or empty";
                _logger.LogWarning("{Error} - Transaction: {TransactionId}, Account: {interestAccount} Expense Account: {expenseAccount}",
                    error, transactionId, couponRecievableAccount, porLAccount);
                return new JournalPostResponse
                {
                    hasError = true,
                    IsSuccess = false,
                    ErrorMessage = error,
                    requestId = transactionId
                };
            }

            _logger.LogInformation(
                "Starting daily interest posting - Transaction: {TransactionId}, Amount: {Amount}, Currency: {Currency}, Product: {Product}",
                transactionId, interest, currencyCode, producttype);

            var journalLedgerPost = new JournalPostModel
            {
                requestId = transactionId,
                debitEntries =
                [
                    new()
                    {
                        debitAmount = interest,
                        debitAccountNumber = couponRecievableAccount,
                        debitNarration = $"Daily coupon accrual receivable for {producttype} - {transactionId}"
                    }
                ],
                creditEntries =
                [
                    new()
                    {
                        creditAmount = interest,
                        creditAccountNumber = porLAccount,
                        creditNarration = $"Daily coupon interest income for {producttype} - {transactionId}"
                    }
                ],
                currencyCode = currencyCode,
                reconciliationRemarks = $"Investment Daily interest for {producttype} - {transactionId}",
                transactionSubSource = TransactionSubSource.DEPOSITINTERESTACCRUAL,
                valueDate = coreBankingDate,
                transactionCategory = TransactionCategory.SI,
                ChannelId = "EOC_001"
            };

            if (string.IsNullOrEmpty(token?.access))
                _logger.LogWarning("Authentication token is empty - Transaction: {TransactionId}", transactionId);

            // Post journal entry
            result = await PostJournalDailyEOD(
                journalLedgerPost,
                approved_By_BranchName,
                created_By_Branch,
                currencyCode,
                token,
                coreBankingDate);

            if (!result.IsSuccess)
            {
                _logger.LogError(
                    "Journal posting failed - Transaction: {TransactionId}, Error: {Error}, Context: {@Context}",
                    transactionId,
                    result.ErrorMessage,
                    postingLogInfo);
            }
            else
            {
                _logger.LogInformation(
                    "Journal posted successfully - Transaction: {TransactionId}, JournalId: {JournalId}",
                    transactionId,
                    result.value?.transactionId);
            }

            result.requestId = transactionId;
            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Error in PostToLedgerForDailyInterestAccural - Transaction: {TransactionId}, Context: {@Context}",
                transactionId,
                postingLogInfo);

            return new JournalPostResponse
            {
                hasError = true,
                IsSuccess = false,
                ErrorMessage = ex.Message,
                requestId = transactionId
            };
        }
    }

    private async Task<JournalPostResponse> PostJournalDailyEOD(
        JournalPostModel model,
        string approved_By_BranchName,
        string created_By_Branch,
        string currencyCode,
        LoginResponse token,
        DateOnly coreBankingDate)
    {
        try
        {
            model.valueDate = coreBankingDate;

            JournalDefaultsforEod(model, approved_By_BranchName, created_By_Branch, currencyCode, coreBankingDate);

            var jsonModel = JsonConvert.SerializeObject(model);

            if (string.IsNullOrEmpty(model.currencyCode))
            {
                _logger.LogWarning(
                    "Missing currency code - Transaction: {TransactionId}, Request: {Request}",
                    model.requestId,
                    jsonModel);

                return new JournalPostResponse
                {
                    hasError = true,
                    IsSuccess = false,
                    ErrorMessage = $"Currency code is required",
                    requestId = model.requestId
                };
            }

            var baseUrl = Environment.GetEnvironmentVariable(EnvNames.journalPostingUrl);
            var url = $"{baseUrl}/postjournal";

            _logger.LogInformation(
                "Posting journal - Transaction: {TransactionId}, URL: {Url}",
                model.requestId,
                url);

            var result = await _httpHelper.PostDatawithkey<JournalPostResponse>(
                model,
                url,
                token.access,
                EnvNames.ServiceKey,
                true);

            // If token expired, retry once with a new token
            if (!result.status && result.message != null && result.message.Contains("ERROR401", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogWarning("Token expired or unauthorized. Attempting to re-login and retry journal posting. Transaction: {TransactionId}", model.requestId);

                token = await _loginService.SystemUserLogin();
                result = await _httpHelper.PostDatawithkey<JournalPostResponse>(
                    model,
                    url,
                    token.access,
                    EnvNames.ServiceKey,
                    true);
            }

            if (!result.status)
            {
                _logger.LogError(
                    "Journal posting failed - Transaction: {TransactionId}, Error: {Error}, Request: {Request}",
                    model.requestId,
                    result.message,
                    jsonModel);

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
            _logger.LogError(ex,
                "Error posting journal - Transaction: {TransactionId}, Model: {@Model}",
                model.requestId,
                model);

            return new JournalPostResponse
            {
                hasError = true,
                IsSuccess = false,
                ErrorMessage = ex.Message,
                requestId = model.requestId
            };
        }
    }

    private static void JournalDefaultsforEod(
        JournalPostModel model,
        string approved_By_BranchName,
        string created_By_Branch,
        string currencyCode,
        DateOnly coreBankingDate)
    {
        try
        {
            model.approvedBy = Environment.GetEnvironmentVariable(EnvNames.EodUser);
            model.postedBy = Environment.GetEnvironmentVariable(EnvNames.EodUser);
            model.InitiatedBy = Environment.GetEnvironmentVariable(EnvNames.EodUser);
            model.InitiatedByBranchCode = string.IsNullOrEmpty(created_By_Branch) ?
                Guid.Empty.ToString() :
                created_By_Branch;
            model.PostedByBranchCode = model.InitiatedByBranchCode;
            model.ApprovedByBranchCode = string.IsNullOrEmpty(approved_By_BranchName) ?
                Guid.Empty.ToString() :
                approved_By_BranchName;

            model.currencyCode = currencyCode ?? "NGN";
            model.valueDate = coreBankingDate;

            var processingTime = new DateTime(DateTime.UtcNow.Date.Year,
                DateTime.UtcNow.Date.Month,
                DateTime.UtcNow.Date.Day,
                2, 0, 0,
                DateTimeKind.Utc);

            model.approvedDate = processingTime;
            model.postedDate = processingTime;
            model.InitiatedDate = processingTime;
        }
        catch (Exception ex)
        {
            throw new Exception($"Error setting journal defaults - Transaction: {model.requestId}", ex);
        }
    }

    public async Task<PagedResponse<IReadOnlyCollection<AccrualDetailsResponse>>> GetAccruals(
           DateTime? startDate,
           DateTime? endDate,
           string? securityCode,
           Portfolio_Type_Category? portfolioType,
           string? status,
           int pageNumber = 1,
           int pageSize = 20)
    {

        var query = await _interestAccruals.GetAllQueryable(
            filter: x =>
            (!startDate.HasValue || x.AccrualDate >= DateOnly.FromDateTime(startDate.Value)) &&
            (!endDate.HasValue || x.AccrualDate <= DateOnly.FromDateTime(endDate.Value)) &&
            (string.IsNullOrEmpty(securityCode) || x.SecurityCode == securityCode) &&
            (portfolioType == null || x.PortfolioTypeCategory == portfolioType) &&
            (string.IsNullOrEmpty(status) || x.JournalPostingStatus == status),
            orderBy: q => q.OrderByDescending(x => x.AccrualDate));

        var totalCount = await query.CountAsync();

        var accruals = await query
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(accrual => new AccrualDetailsResponse
            {
                AccrualId = accrual.Id,
                SecurityCode = accrual.SecurityCode,
                AccrualDate = accrual.AccrualDate,
                ProcessingJobId = accrual.ProcessingJobId,
                DailyAccrualAmount = accrual.DailyAccrualAmount,
                CumulativeAccruedInterest = accrual.CumulativeAccruedInterest,
                CouponRate = accrual.CouponRate ?? 0,
                NextCouponDate = accrual.NextCouponDate,
                MaturityDate = accrual.MaturityDate,
                PortfolioType = accrual.PortfolioTypeCategory.ToString(),
                DayCountBasis = accrual.DayCountBasis.ToString(),
                Currency = accrual.Currency,
                TransactionReference = accrual.TransactionReference,
                DaysAccrued = accrual.DaysAccrued,
                Position = accrual.Position,
                BookingType = accrual.BookingType.ToString(),
                JournalPostingStatus = accrual.JournalPostingStatus ?? "Pending",
                JournalPostingError = accrual.JournalPostingError,
                IsHolidayPeriod = accrual.IsHolidayPeriod,
                NextBusinessDay = accrual.NextBusinessDay,
                CreatedDate = accrual.Created_At,
                CreatedBy = accrual.Created_By
            })
            .ToListAsync();

        var response = new PagedResponse<IReadOnlyCollection<AccrualDetailsResponse>>(msg: "Successfully fetched accruals", accruals, accruals.Count, 5, 6);

        return response;
    }
}
