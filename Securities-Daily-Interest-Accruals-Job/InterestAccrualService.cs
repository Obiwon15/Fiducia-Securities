using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using RepoDb;
using RepoDb.Enumerations;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using Securities.Functions.Features.Bonds;
using Securities.Shared.infrastructure.Persistence.RepoDb;
using Securities.Shared.infrastructure.Utilitites;

namespace Securities_Daily_Interest_Accruals_Job;

public class InterestAccrualService
{
    private readonly IHttpClientHelper _httpclient;
    private readonly IGenericRepoDb<InterestAccrual> _interestAccruals;
    private readonly ILogger<InterestAccrualService> _logger;
    private readonly IGenericRepoDb<Product> _securityInstrumentDb;
    private readonly IGenericRepoDb<SecurityTransaction> _securityTransaction;

    public InterestAccrualService(IGenericRepoDb<Product> securityInstrumentDb, ILogger<InterestAccrualService> logger,
        IGenericRepoDb<InterestAccrual> interestAccruals, IGenericRepoDb<SecurityTransaction> securityTransaction,
        IHttpClientHelper httpHelper)
    {
        _securityInstrumentDb = securityInstrumentDb;
        _logger = logger;
        _interestAccruals = interestAccruals;
        _securityTransaction = securityTransaction;
        _httpclient = httpHelper;
    }

    public async Task ProcessDailyAccruals(DateOnly processingDate, CancellationToken cancellationToken)
    {
        try
        {
            _logger.LogInformation("Starting daily interest accrual processing for date: {ProcessingDate}",
                processingDate);
            //login to get JWT token for sending api request
            var loginstaus = await SystemUserLogin();
            var loginToken = loginstaus.Access;

            var hooidayDateBase = Environment.GetEnvironmentVariable(EnvNames.Fiscal_Period_Url) ??
                                  "https://qa-api-seabaas.sterling.ng/fiscal-period/api/v2/fiscal-periods/date-info";
            var isHolidayData = await _httpclient.Post<IsHolidayResponseModel>($"{hooidayDateBase}",
                new { date = processingDate.ToString("yyyy-MM-dd") }, loginToken);

            var processingInfo = new AccrualProcessingInfo
            {
                ProcessingDate = processingDate,
                IsHolidayPeriod = isHolidayData.Data.Data.IsHoliday,
                NextBusinessDay = isHolidayData.Data.Data.IsHoliday ? DateOnly.Parse(isHolidayData.Data.Data.NextBusinessDay) : null
            };

            // Get all active interest-bearing securities
            var activeSecurities = await _securityInstrumentDb.GetWhereAsync(
                new QueryGroup(new List<QueryField>
                {
                    new("IssueDate", Operation.LessThanOrEqual, processingDate),
                    new("MaturityDate", Operation.GreaterThan, processingDate)
                }));

            _logger.LogInformation("Found {activeSecurities} active securities for processing",
                activeSecurities.Count());

            foreach (var security in activeSecurities)
            {
                await ProcessSecurityAccrual(security, processingDate, processingInfo, cancellationToken);
            }

            _logger.LogInformation("Completed daily interest accrual processing for date: {ProcessingDate}",
                processingDate);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing daily accruals for date {ProcessingDate}", processingDate);
            throw;
        }
    }

    private async Task ProcessSecurityAccrual(Product security, DateOnly processingDate, 
        AccrualProcessingInfo processingInfo, CancellationToken cancellationToken)
    {
        try
        {
            // Validate the security data
            ValidateSecurityData(security);

            // Get previous day's cumulative accrual
            var previousAccrual = await GetPreviousAccrual(security.SecurityCode, processingDate);

            // Calculate accrual for the period
            var dailyAccrual = CalculateDailyAccrual(security, processingDate, processingInfo.AccrualDays);

            // Calculate new cumulative accrual
            var cumulativeAccrual = (previousAccrual?.CumulativeAccruedInterest ?? 0) + dailyAccrual;

            // Create accrual record with holiday period tracking
            var accrualRecord = new InterestAccrual
            {
                Id = Guid.NewGuid(),
                SecurityCode = security.SecurityCode,
                AccrualDate = processingDate,
                DailyAccrualAmount = dailyAccrual,
                CumulativeAccruedInterest = cumulativeAccrual,
                CouponRate = security.CouponRate,
                NextCouponDate = security.NextCouponDate.Value,
                MaturityDate = security.MaturityDate,
                DayCountBasis = security.CountBasis,
                Currency = security.Currency,
                TransactionReference = GenerateTransactionReference(security.SecurityCode, processingDate),
                IsActive = true,
                ProcessingJobId = processingInfo.JobId,
                DaysAccrued = processingInfo.AccrualDays,
                IsHolidayPeriod = processingInfo.IsHolidayPeriod,
                NextBusinessDay = processingInfo.NextBusinessDay
            };

            // Save the accrual record
            await _interestAccruals.InsertAsync(accrualRecord);

            // Handle coupon payment date correctly using configured frequency
            if (processingDate == security.NextCouponDate)
            {
                await HandleCouponDate(security, processingDate);
            }

            // Post to ledger
            await PostAccrualToLedger(security, accrualRecord, processingInfo);

            processingInfo.ProcessedCount++;
        }
        catch (Exception ex)
        {
            processingInfo.ErrorCount++;
            processingInfo.Errors.Add($"Error processing {security.SecurityCode}: {ex.Message}");
            _logger.LogError(ex, "Error processing accrual for security {SecurityCode}", security.SecurityCode);
            
            // Don't throw - we want to continue processing other securities
        }
    }

    private async Task HandleCouponDate(Product security, DateOnly processingDate)
    {
        security.LastCouponDate = security.NextCouponDate;
        
        // Use correct coupon frequency instead of hardcoded value
        security.NextCouponDate = CouponDates.COUPNCDCalc(
            processingDate, 
            security.MaturityDate,
            (int)security.CouponFrequency);
        
        security.CurrentAccruedInterest = 0; // Reset accrued interest on coupon date
        
        await _securityInstrumentDb.UpdateAsync(security);

        _logger.LogInformation(
            "Reset accrual for security {SecurityCode} on coupon date. New next coupon date: {NextCouponDate}",
            security.SecurityCode,
            security.NextCouponDate);
    }

    private async Task<InterestAccrual> GetPreviousAccrual(string securityCode, DateOnly beforeDate)
    {
        var previousAccruals = await _interestAccruals.GetWhereAsync(
            new QueryGroup(new List<QueryField>
            {
                new("SecurityCode", Operation.Equal, securityCode),
                new("AccrualDate", Operation.LessThan, beforeDate)
            }),
            new List<OrderField> { new("AccrualDate", Order.Descending) },
            limit: 1); // Get only the most recent record

        return previousAccruals?.FirstOrDefault();
    }

    private async Task PostAccrualToLedger(Product security, InterestAccrual accrual, AccrualProcessingInfo processingInfo)
    {
        try
        {
           /* var journalResponse = await PostToLedgerForDailyInterestAccural(
                accrual.DailyAccrualAmount,
                processingInfo.AccrualDays,
                security.InterestAccount,
                security.CustomerInvestmentAccount,
                security.ExpenseAccount,
                security.Currency,
                security.ProductType.ToString(),
                security.BranchName,
                security.Created_By_Branch,
                processingInfo.Token,
                processingInfo.ProcessingDate,
                null);

            if (!journalResponse.IsSuccess)
            {
                _logger.LogError("Failed to post journal for {SecurityCode}: {Error}",
                    security.SecurityCode, journalResponse.ErrorMessage);
                
                // Update accrual record with posting status
                accrual.JournalPostingStatus = "Failed";
                accrual.JournalPostingError = journalResponse.ErrorMessage;
                await _interestAccruals.UpdateAsync(accrual);
            }*/
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error posting journal for security {SecurityCode}", security.SecurityCode);
            throw; // Rethrow to mark security processing as failed
        }
    }

    private async Task<JournalPostResponse> PostToLedgerForDailyInterestAccural(decimal interest, int days,
        string InterestAccount, string CustomerInvestmentAccount, string ExpenseAccount, string CurrencyCode,
        string producttype, string Approved_By_BranchName, string Created_By_Branch, string token,
        DateOnly coreBankingDate, DateOnly? startDateOnly)
    {
        var result = new JournalPostResponse();
        var error = "";
        if (string.IsNullOrEmpty(InterestAccount))
        {
            error =
                "{booking.InvestmentId}|{booking.CustomerInvestmentAccount} ledger for booking {booking.CustomerName} or product {investmentProduct.ProductName} is null empty {booking.Id}";
            _logger.LogWarning(error);
            return new JournalPostResponse { HasError = true, IsSuccess = false, ErrorMessage = error };
        }

        if (string.IsNullOrEmpty(ExpenseAccount))
        {
            error =
                "{booking.InvestmentId}|{booking.CustomerInvestmentAccount} ledger for booking {booking.CustomerName} or product {investmentProduct.ProductName} is null or empty {booking.Id}";
            _logger.LogError(error);
            return new JournalPostResponse { HasError = true, IsSuccess = false, ErrorMessage = error };
        }

        //var coreBankingDateModel = await _repocams.GetEocDateEntity();
        //coreBankingDate = (DateOnly)coreBankingDateModel.CoreBankingDate;

        _logger.LogInformation(
            "{booking.InvestmentId}|{booking.CustomerInvestmentAccount} Starting daily interest posting {booking.Id}");
        var journalLedgerPost = new JournalPostModel
        {
            creditEntries = new List<Creditentry>
            {
                new()
                {
                    creditAmount = interest, creditAccountNumber = InterestAccount,
                    creditNarration = "{booking.InvestmentId} daily interest accural"
                }
            },
            debitEntries = new List<Debitentry>
            {
                new()
                {
                    debitAmount = interest, debitAccountNumber = ExpenseAccount,
                    debitNarration = "{booking.InvestmentId} daily interest accural"
                }
            },
            currencyCode = CurrencyCode,
            reconciliationRemarks =
                "{booking.InvestmentId} Investment Daily interest of {days} days for {producttype} product {investmentProduct.ProductName}",
            transactionSubSource = TransactionSubSource.DEPOSITINTERESTACCRUAL,
            valueDate = coreBankingDate,
            transactionCategory = TransactionCategory.SI,
            ChannelId = "EOC_001"
        };

        if (string.IsNullOrEmpty(token))
            _logger.LogWarning(
                "{booking.InvestmentId}|{booking.CustomerInvestmentAccount} token is empty {booking.Id}");

        try
        {
            _logger.LogWarning(
                "{booking.InvestmentId}|{booking.CustomerInvestmentAccount} Booking object  -- {JsonSerializer.Serialize(booking)} {booking.Id}");
            result = await PostJournalDailyEOD(journalLedgerPost, Approved_By_BranchName, Created_By_Branch,
                CurrencyCode, token, coreBankingDate);
            //if (result is not null)
            //    result.JournalPost = journalLedgerPost;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                "{booking.InvestmentId}|{booking.CustomerInvestmentAccount} PostToLedgerForDailyInterestAccural - PostJournalDailyEOD {ex} {booking.Id}");

            //return (false, ex.Message ?? ex.InnerException?.Message ?? "An error occured", journalLedgerPost);
            return new JournalPostResponse { HasError = true, IsSuccess = false, ErrorMessage = ex.Message };
        }

        await SaveAccrualTransaction(journalLedgerPost, interest, startDateOnly, result, false, "CustomerId",
            Guid.Parse("bookinId"), "createdBy", "ApproveBy", "customer account");

        return result;
    }

    public async Task SaveAccrualTransaction(JournalPostModel journalPost, decimal Interest, DateOnly? startDate,
        JournalPostResponse postResponse, bool reversal, string CustomerId, Guid bookingId, string CreatedBy,
        string ApprovedBy, string CustomerAccount)
    {
        try
        {
            var acrrualTransaction = new SecurityTransaction();
            acrrualTransaction.Id = Guid.NewGuid();
            acrrualTransaction.BookingTransactionType = BookingTransactionType.SoloTrade;
            acrrualTransaction.CouponRate = Interest;
            acrrualTransaction.OwnerId = CustomerId;
            acrrualTransaction.SecurityBookingId = bookingId;
            if (postResponse is not null && postResponse.IsSuccess)
                acrrualTransaction.TransactionId = postResponse.Value.TransactionId;

            if (journalPost is not null)
            {
                acrrualTransaction.Narration = journalPost.reconciliationRemarks;
                //acrrualTransaction.JournalPostingPayLoad = System.Text.Json.JsonSerializer.Serialize(journalPost);
                if (startDate is not null)
                    acrrualTransaction.ValueDate = startDate.Value;
                else
                    acrrualTransaction.ValueDate = journalPost.valueDate;
            }
            else
            {
                acrrualTransaction.Narration = "No narration";
            }

            //if (reversal)
            //{
            //    acrrualTransaction.Amount = -acrrualTransaction.Amount;
            //}

            /*   if (investmentProduct.TermDepositType is not null && investmentProduct.TermDepositType == TermDepositType.Placement)
                   acrrualTransaction.SourceCasaAccount = $"{investmentProduct.LiabilityAccount} {investmentProduct.LiabilityAccountName}";
               else
                   acrrualTransaction.SourceCasaAccount = booking.CustomerInvestmentAccount;
   */
            acrrualTransaction.Created_By = CreatedBy;
            acrrualTransaction.Approved_By = ApprovedBy;

            acrrualTransaction.DestinationCasaAccount = $"{CustomerAccount}";

            acrrualTransaction.IsJournalPosted = true;
            acrrualTransaction.IsCompleted = true;


            await _securityTransaction.InsertAsync(acrrualTransaction);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, ex.Message ?? ex.InnerException?.Message);
        }
    }


    public async Task<JournalPostResponse> PostJournalDailyEOD(JournalPostModel model, string Approved_By_BranchName,
        string Created_By_Branch, string CurrencyCode, string token, DateOnly coreBankingDate)
    {
        model.valueDate = coreBankingDate;

        JournalDefaultsforEod(model, Approved_By_BranchName, Created_By_Branch, CurrencyCode, coreBankingDate);
        //#if DEBUG
        //            return;
        //#endif
        var jsonModel = JsonSerializer.Serialize(model);
        if (string.IsNullOrEmpty(model.currencyCode))
        {
            _logger.LogWarning("{investmentProduct.ProductCode} does not have a currency code, {booking.InvestmentId}");
            return new JournalPostResponse
                { HasError = true, IsSuccess = false, ErrorMessage = $"does not have a currency code: {jsonModel}" };
        }

        var baseUrl = Environment.GetEnvironmentVariable(EnvNames.AccountingUrl);

        var url = $"{baseUrl}/postjournal/investment";

        //var getservicekey = await _serviceKey.GetSavedKeyOnly();
        JournalPostResponse
            result = default; // await _client.PostDatawithkey<JournalPostResponse>(model, url, $"Bearer {token}", getservicekey.data.key, true);

        if (result is null)
            return new JournalPostResponse
                { HasError = true, IsSuccess = false, ErrorMessage = $"Journal Posting Returned Null: {jsonModel}" };

        if (!result.IsSuccess && result.HasError)
            return new JournalPostResponse
            {
                ErrorMessage =
                    $"{result.ErrorMessage} {string.Join(",", result.Errors?.Values.SelectMany(e => e).Select(er => er).ToArray())}",
                HasError = true, IsSuccess = false
            };
        return result;
    }

    public static void JournalDefaultsforEod(JournalPostModel model, string Approved_By_BranchName,
        string Created_By_Branch, string CurrencyCode, DateOnly coreBankingDate)
    {
        model.approvedBy = Environment.GetEnvironmentVariable(EnvNames.EodUser);
        model.postedBy = Environment.GetEnvironmentVariable(EnvNames.EodUser);
        model.InitiatedBy = Environment.GetEnvironmentVariable(EnvNames.EodUser);
        model.InitiatedByBranchCode =
            string.IsNullOrEmpty(Created_By_Branch) ? Guid.Empty.ToString() : Created_By_Branch;
        model.PostedByBranchCode = model.InitiatedByBranchCode;
        // booking.Created_By_Branch ?? Guid.Empty.ToString();
        model.approvedBy = Environment.GetEnvironmentVariable(EnvNames.EodUser);
        if (!string.IsNullOrEmpty(Approved_By_BranchName))
            model.ApprovedByBranchCode = Approved_By_BranchName;
        else
            model.ApprovedByBranchCode = Guid.Empty.ToString();

        model.currencyCode = CurrencyCode;
        model.valueDate = coreBankingDate;

        model.approvedDate = new DateTime(DateTime.UtcNow.Date.Year, DateTime.UtcNow.Date.Month,
            DateTime.UtcNow.Date.Day, 2, 0, 0, DateTimeKind.Utc);
        model.postedDate = new DateTime(DateTime.UtcNow.Date.Year, DateTime.UtcNow.Date.Month, DateTime.UtcNow.Date.Day,
            2, 0, 0, DateTimeKind.Utc);
        model.InitiatedDate = new DateTime(DateTime.UtcNow.Date.Year, DateTime.UtcNow.Date.Month,
            DateTime.UtcNow.Date.Day, 2, 0, 0, DateTimeKind.Utc);
    }

    public async Task<LoginResponse> SystemUserLogin()
    {
        LoginModel model = new()
        {
            Email = Environment.GetEnvironmentVariable(EnvNames.EodUser) ?? "admin@appquest.com",
            Password = Environment.GetEnvironmentVariable(EnvNames.EodPassword)
        };

        var baseUrl = Environment.GetEnvironmentVariable(EnvNames.AuthUrl) ??
                      "https://qa-retailcore-auth-api.sterling.ng";
        var url = $"{baseUrl}/api/v1/auth/login/";
        try
        {
            var data = await _httpclient.Post<LoginResponse>(url, model);
            if (!data.IsSuccess)
            {
                var logError = $"Login failed for {model.Email}, background processing aborted";
                //await PublishEocLogMaturity(requestModel, null, null, 0, false, true, logError, logError, "");
                throw new ValidationException(logError);
            }

            return data.Data;
        }
        catch (Exception ex)
        {
            var logError =
                $"Login failed for {model.Email}, background processing aborted,{ex.Message ?? ex.InnerException?.Message}";
            //await PublishEocLogMaturity(requestModel, null, null, 0, false, true, logError, logError, "");
            throw new ValidationException(logError);
        }
    }

    /// <summary>
    ///     Calculates the daily interest accrual for a given financial product based on its coupon rate,
    ///     day count basis, and the provided processing date.
    /// </summary>
    /// <param name="security">The financial product for which the daily interest accrual is calculated.</param>
    /// <param name="processingDate">The date for which the daily accrual is being calculated.</param>
    /// <param name="daysToAccrue">The number of days to accrue interest for. Defaults to 1.</param>
    /// <returns>The calculated daily accrual amount as a decimal value.</returns>
    private decimal CalculateDailyAccrual(Product security, DateOnly processingDate, int daysToAccrue = 1)
    {
        var perCouponRate = security.CouponRate.Value / 100;
        var faceValue = security.FaceValue;

        // Basic daily interest formula: (Face Value × Annual Coupon Rate) / Day Count Denominator
        var denominator = security.CountBasis switch
        {
            CountBasis.Actual_Actual => DateTime.IsLeapYear(processingDate.Year) ? 366m : 365m,
            CountBasis.Actual_360 => 360m,
            CountBasis.Actual_365 => 365m,
            CountBasis.A360_360 => 360m,
            _ => throw new ArgumentException($"Unsupported day count basis: {security.CountBasis}")
        };

        var dailyAccrual = (faceValue * perCouponRate) / denominator;
        return Math.Round(dailyAccrual * daysToAccrue, 8);
    }

    /// <summary>
    ///     Calculates the accrued interest for a given financial product between two dates.
    /// </summary>
    /// <param name="security">The financial product for which the accrued interest is calculated.</param>
    /// <param name="startDate">The start date of the accrual period.</param>
    /// <param name="endDate">The end date of the accrual period.</param>
    /// <returns>The calculated accrued interest as a decimal value.</returns>
    private async Task<decimal> CalculateAccruedInterest(Product security, DateOnly startDate, DateOnly endDate)
    {
        var daysElapsed = (endDate.DayNumber - startDate.DayNumber) + 1; // Include both start and end dates

        var denominator = security.CountBasis switch
        {
            CountBasis.Actual_Actual => DateTime.IsLeapYear(startDate.Year) ? 366m : 365m,
            CountBasis.Actual_360 => 360m,
            CountBasis.Actual_365 => 365m,
            CountBasis.A360_360 => 360m,
            _ => throw new ArgumentException($"Unsupported day count basis: {security.CountBasis}")
        };

        var perCouponRate = security.CouponRate.Value / 100;
        return Math.Round((security.FaceValue * perCouponRate * daysElapsed) / denominator, 8);
    }

    private void ValidateSecurityData(Product product)
    {
        if (product.CouponRate <= 0)
            throw new ArgumentException($"Invalid coupon rate for security {product.SecurityCode}");

        if (product.FaceValue <= 0)
            throw new ArgumentException($"Invalid face value for security {product.SecurityCode}");

        if (product.MaturityDate <= product.IssueDate)
            throw new ArgumentException($"Invalid maturity date for security {product.SecurityCode}");

        if (product.CouponFrequency <= 0)
            throw new ArgumentException($"Invalid coupon interval for security {product.SecurityCode}");
    }

    private string GenerateTransactionReference(string securityCode, DateOnly processingDate)
    {
        return $"ACCR_{securityCode}_{processingDate:yyyyMMdd}_{Guid.NewGuid().ToString("N").Substring(0, 8)}";
    }

    #region CalculateActual

    private decimal CalculateActualActual(Product security, DateOnly processingDate, decimal perCouponRate)
    {
        var daysInYear = DateTime.IsLeapYear(processingDate.Year) ? 366m : 365m;
        return BondsCalculator.AccruedInterestCalc(
            processingDate,
            security.MaturityDate,
            perCouponRate,
            (int)security.CouponFrequency,
            (int)CountBasis.Actual_Actual);
    }

    private decimal CalculateActual360(Product security, DateOnly processingDate, decimal perCouponRate)
    {
        return BondsCalculator.AccruedInterestCalc(
            processingDate,
            security.MaturityDate,
            perCouponRate,
            (int)security.CouponFrequency,
            (int)CountBasis.Actual_360
        );
    }

    private decimal CalculateActual365(Product security, DateOnly processingDate, decimal perCouponRate)
    {
        return BondsCalculator.AccruedInterestCalc(
            processingDate,
            security.MaturityDate,
            perCouponRate,
            (int)security.CouponFrequency,
            (int)CountBasis.Actual_365
        );
    }

    private decimal Calculate30360Euro(Product security, DateOnly processingDate, decimal perCouponRate)
    {
        return BondsCalculator.AccruedInterestCalc(
            processingDate,
            security.MaturityDate,
            perCouponRate,
            (int)security.CouponFrequency,
            (int)CountBasis.A360_360);
    }

    #endregion
}

#region FiscalPeriodHolidayModel

public class FiscalPeriodHolidayModel
{
    [DefaultValue("2024-01-15")] public string Date { get; set; }
}

public class IsHolidayDataContent
{
    [JsonPropertyName("date")] public string Date { get; set; }

    [JsonPropertyName("next_business_day")]
    public string NextBusinessDay { get; set; }

    [JsonPropertyName("is_holiday")] public bool IsHoliday { get; set; }

    [JsonPropertyName("is_business_day")] public bool IsBusinessDay { get; set; }

    [JsonPropertyName("is_weekend")] public bool IsWeekend { get; set; }

    [JsonPropertyName("is_grace_period")] public bool IsGracePeriod { get; set; }

    [JsonPropertyName("fiscal_period_code")]
    public string FiscalPeriodCode { get; set; }

    [JsonPropertyName("is_within_current_fiscal")]
    public bool IsWithinCurrentFiscal { get; set; }

    [JsonPropertyName("week_ends")] public object WeekEnds { get; set; }

    [JsonPropertyName("week_begins")] public object WeekBegins { get; set; }
}

public class IsHolidayResponseModel
{
    [JsonPropertyName("success")] public bool Success { get; set; }

    [JsonPropertyName("data")] public IsHolidayDataContent Data { get; set; }
}

#endregion

#region JournalPostResponse

public class JournalPostResponse
{
    [JsonPropertyName("value")] public Value Value { get; set; }

    [JsonPropertyName("requestId")] public string RequestId { get; set; }

    [JsonPropertyName("errorMessage")] public string ErrorMessage { get; set; }

    [JsonPropertyName("errors")]
    public IDictionary<string, string[]> Errors { get; set; } = new Dictionary<string, string[]>();

    [JsonPropertyName("hasError")] public bool HasError { get; set; }

    [JsonPropertyName("responseCode")] public string ResponseCode { get; set; }

    [JsonPropertyName("responseDescription")]
    public string ResponseDescription { get; set; }

    [JsonPropertyName("requestTime")] public DateTime RequestTime { get; set; }

    [JsonPropertyName("responseTime")] public DateTime ResponseTime { get; set; }

    [JsonPropertyName("activityTime")] public decimal ActivityTime { get; set; }

    [JsonPropertyName("isSuccess")] public bool IsSuccess { get; set; }

    //[JsonPropertyName("journalPost")]
    //public JournalPostModel? JournalPost { get; set; }
}

public class Value
{
    [JsonPropertyName("transactionId")] public string TransactionId { get; set; }
}

#endregion

public class LoginResponse
{
    [JsonPropertyName("refresh")] public string Refresh { get; set; }
    [JsonPropertyName("access")] public string Access { get; set; }
}

public class LoginModel
{
    [JsonPropertyName("email")] public string Email { get; set; }
    [JsonPropertyName("password")] public string Password { get; set; }
}

public class AccrualProcessingInfo
{
    public Guid JobId { get; } = Guid.NewGuid();
    public DateOnly ProcessingDate { get; set; }
    public DateOnly? NextBusinessDay { get; set; }
    public int AccrualDays { get; set; } = 1;
    public bool IsHolidayPeriod { get; set; }
    public string Status { get; set; }
    public DateTime StartTime { get; set; } = DateTime.UtcNow;
    public int ProcessedCount { get; set; }
    public int ErrorCount { get; set; }
    public List<string> Errors { get; } = new();
}
