using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RepoDb;
using RepoDb.Enumerations;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using Securities.Functions.Domain;
using Securities.Functions.Features.Bonds;
using Securities_Jobs.Persistence;
using Securities_Jobs.Persistence.RepoDb;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Securities_Jobs.DailyInterestAccrualsWorker1Services;

public class InterestAccrualService
{
    private readonly IGenericRepoDb<SecurityInstrument> _securityInstrumentDb;
    private readonly IGenericRepoDb<InterestAccrual> _interestAccruals;
    private readonly ILogger<InterestAccrualService> _logger;

    public InterestAccrualService(IGenericRepoDb<SecurityInstrument> securityInstrumentDb, ILogger<InterestAccrualService> logger, IGenericRepoDb<InterestAccrual> interestAccruals)
    {
        _securityInstrumentDb = securityInstrumentDb;
        _logger = logger;
        _interestAccruals = interestAccruals;
    }

    public async Task ProcessDailyAccruals(DateOnly processingDate, CancellationToken cancellationToken)
    {
        try
        {
            _logger.LogInformation("Starting daily interest accrual processing for date: {ProcessingDate}", processingDate);
            //login to get JWT token for sending api request
            //var loginstaus = await SystemUserLogin(string email);//API(https://qa-peerless-seabaas-accountmanagement.sterling.ng/systemlogin)
            // string loginToken = loginstaus.access;

            //IsHolidayResponseModel isHolidayData = await IsFiscalPeriodHoliday(startofday, loginToken);//api to call ($"https://qa-peerless-seabaas-accountmanagement.sterling.ng/api/v2/fiscal-periods/date-info";)


            // Get all active interest-bearing securities
            var activeSecurities = await _securityInstrumentDb.GetWhereAsync(
            new QueryGroup(new List<QueryField>
            {
                    new("IssueDate", Operation.LessThanOrEqual, processingDate),
                    new("MaturityDate", Operation.GreaterThan, processingDate),
            }));

            _logger.LogInformation("Found {activeSecurities} active securities for processing", activeSecurities.Count());

            foreach (var security in activeSecurities)
            {
                try
                {
                    await ProcessSecurityAccrual(security, processingDate, cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error processing accrual for security {SecurityCode}", security.SecurityCode);
                }
            }

            //await _context.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("Completed daily interest accrual processing for date: {ProcessingDate}", processingDate);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing daily accruals for date {ProcessingDate}", processingDate);
            throw;
        }
    }

    private async Task ProcessSecurityAccrual(SecurityInstrument security, DateOnly processingDate, CancellationToken cancellationToken)
    {
        // Validate the security data
        ValidateSecurityData(security);

        // Get previous day's cumulative accrual
        var previousAccruals = await _interestAccruals.GetWhereAsync(
                       new QueryGroup(new List<QueryField>
                       {
                            new("SecurityCode", Operation.LessThanOrEqual, security.SecurityCode),
                       }),
                       new List<OrderField> { new("AccrualDate", Order.Descending) });
        var previousAccrual = previousAccruals?.FirstOrDefault();

        // Calculate daily accrual
        var dailyAccrual = CalculateDailyAccrual(security, processingDate);

        // Calculate new cumulative accrual
        var cumulativeAccrual = (previousAccrual?.CumulativeAccruedInterest ?? 0) + dailyAccrual;

        // Create accrual record
        var accrualRecord = new InterestAccrual
        {
            Id = Guid.NewGuid(),
            SecurityCode = security.SecurityCode,
            AccrualDate = processingDate,
            DailyAccrualAmount = dailyAccrual,
            CumulativeAccruedInterest = cumulativeAccrual,
            FaceValue = security.FaceValue,
            CouponRate = security.CouponRate,
            NextCouponDate = security.NextCouponDate,
            MaturityDate = security.MaturityDate,
            Portfolio = security.Portfolio,
            DayCountBasis = security.DayCountBasis,
            Currency = security.Currency,
            PortfolioTypeCategory = security.PortfolioTypeCategory,
            TransactionReference = GenerateTransactionReference(security.SecurityCode, processingDate),
            IsActive = true
        };

        await _interestAccruals.InsertAsync(accrualRecord);

        // Handle coupon payment date
        if (processingDate == security.NextCouponDate)
        {
            security.LastCouponDate = security.NextCouponDate;
            security.NextCouponDate = CouponDates.COUPNCDCalc(processingDate, security.MaturityDate, security.CouponInterval);
            security.CurrentAccruedInterest = 0;
            await _securityInstrumentDb.UpdateAsync(security);

            _logger.LogInformation(
                "Reset accrual for security {SecurityCode} on coupon date. New next coupon date: {NextCouponDate}",
                security.SecurityCode,
                security.NextCouponDate);
        }
        else
        {
            security.CurrentAccruedInterest = cumulativeAccrual;
            await _securityInstrumentDb.UpdateAsync(security);
        }
    }

    private async Task<JournalPostResponse> PostToLedgerForDailyInterestAccural(decimal interest, int days, string InterestAccount, string CustomerInvestmentAccount, string ExpenseAccount, string CurrencyCode, string producttype, string Approved_By_BranchName, string Created_By_Branch, string token, DateOnly coreBankingDate, DateOnly? startDateOnly)
    {
       var result = new JournalPostResponse();
        string error = "";
        if (string.IsNullOrEmpty(InterestAccount))
        {
            error = "{booking.InvestmentId}|{booking.CustomerInvestmentAccount} ledger for booking {booking.CustomerName} or product {investmentProduct.ProductName} is null empty {booking.Id}";
            _logger.LogWarning(error);
            return new JournalPostResponse { HasError = true, IsSuccess = false, ErrorMessage = error };
        }

        if (string.IsNullOrEmpty(ExpenseAccount))
        {
            error = "{booking.InvestmentId}|{booking.CustomerInvestmentAccount} ledger for booking {booking.CustomerName} or product {investmentProduct.ProductName} is null or empty {booking.Id}";
            _logger.LogError(error);
            return new JournalPostResponse { HasError = true, IsSuccess = false, ErrorMessage = error };
        }

        //var coreBankingDateModel = await _repocams.GetEocDateEntity();
        //coreBankingDate = (DateOnly)coreBankingDateModel.CoreBankingDate;

        _logger.LogInformation("{booking.InvestmentId}|{booking.CustomerInvestmentAccount} Starting daily interest posting {booking.Id}");
        var journalLedgerPost = new JournalPostModel()
        {
            creditEntries = new List<Creditentry>() { new Creditentry() { creditAmount = interest, creditAccountNumber = InterestAccount.ToString(), creditNarration = "{booking.InvestmentId} daily interest accural" } },
            debitEntries = new List<Debitentry>() { new Debitentry() { debitAmount = interest, debitAccountNumber = ExpenseAccount.ToString(), debitNarration = "{booking.InvestmentId} daily interest accural" } },
            currencyCode = CurrencyCode,
            reconciliationRemarks = "{booking.InvestmentId} Investment Daily interest of {days} days for {producttype} product {investmentProduct.ProductName}",
            transactionSubSource = TransactionSubSource.DEPOSITINTERESTACCRUAL,
            valueDate = coreBankingDate,
            transactionCategory = TransactionCategory.SI,
            ChannelId = "EOC_001",

        };

        if (string.IsNullOrEmpty(token))
        {
            _logger.LogWarning("{booking.InvestmentId}|{booking.CustomerInvestmentAccount} token is empty {booking.Id}");
        }
        try
        {
            _logger.LogWarning("{booking.InvestmentId}|{booking.CustomerInvestmentAccount} Booking object  -- {JsonSerializer.Serialize(booking)} {booking.Id}");
            result = await PostJournalDailyEOD(journalLedgerPost,Approved_By_BranchName,Created_By_Branch,CurrencyCode,token,coreBankingDate);
            //if (result is not null)
            //    result.JournalPost = journalLedgerPost;
        }
        catch (Exception ex)
        {
            _logger.LogError("{booking.InvestmentId}|{booking.CustomerInvestmentAccount} PostToLedgerForDailyInterestAccural - PostJournalDailyEOD {ex} {booking.Id}");

            //return (false, ex.Message ?? ex.InnerException?.Message ?? "An error occured", journalLedgerPost);
            return new JournalPostResponse { HasError = true, IsSuccess = false, ErrorMessage = ex.Message };
        }
        await SaveAccrualTransaction(booking, investmentProduct, journalLedgerPost, interest, startDateOnly, result, false);

        return result;

    }

    public async Task SaveAccrualTransaction(JournalPostModel journalPost, decimal Interest, DateOnly? startDate, JournalPostResponse postResponse, bool reversal)
    {
        try
        {
            var acrrualTransaction = new InvestmentTransaction();
            acrrualTransaction.TransactionType = TransactionType.DailyIntrestAccrual;
            acrrualTransaction.Amount = Interest;
            acrrualTransaction.Id = Guid.NewGuid();

            acrrualTransaction.CustomerId = booking.CustomerId;
            acrrualTransaction.InvestmentBookingId = booking.Id;
            if (postResponse is not null && postResponse.IsSuccess)
                acrrualTransaction.TransactionId = postResponse.value.transactionId;

            if (journalPost is not null)
            {
                acrrualTransaction.Narration = journalPost.reconciliationRemarks;
                acrrualTransaction.JournalPostingPayLoad = System.Text.Json.JsonSerializer.Serialize(journalPost);
                if (startDate is not null)
                    acrrualTransaction.TransactionDate = startDate;
                else
                    acrrualTransaction.TransactionDate = journalPost.valueDate;
            }
            else
            {
                // Handle the case where journalPost is null
                acrrualTransaction.Narration = "No narration";
            }

            if (reversal)
            {
                acrrualTransaction.Amount = -acrrualTransaction.Amount;
            }

            if (investmentProduct.TermDepositType is not null && investmentProduct.TermDepositType == TermDepositType.Placement)
                acrrualTransaction.SourceCasaAccount = $"{investmentProduct.LiabilityAccount} {investmentProduct.LiabilityAccountName}";
            else
                acrrualTransaction.SourceCasaAccount = booking.CustomerInvestmentAccount;

            acrrualTransaction.Created_By = booking.Created_By;
            acrrualTransaction.Approved_By = booking.Approved_By;

            acrrualTransaction.DestinationCasaAccount = $"{booking.CustomerAccount}";

            acrrualTransaction.JournalPostingStatus = true;
            acrrualTransaction.Completed = true;


            _eodRepository.AddInvestmentTransaction(acrrualTransaction);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, ex.Message ?? ex.InnerException?.Message);

        }

    }


    public async Task<JournalPostResponse> PostJournalDailyEOD(JournalPostModel model, string Approved_By_BranchName, string Created_By_Branch, string CurrencyCode, string token, DateOnly coreBankingDate)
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
            return new JournalPostResponse { HasError = true, IsSuccess = false, ErrorMessage = $"does not have a currency code: {jsonModel}" };
        }

        var baseUrl = Environment.GetEnvironmentVariable(EnvNames.AccountingUrl);

        var url = $"{baseUrl}/postjournal/investment";

        //var getservicekey = await _serviceKey.GetSavedKeyOnly();
        JournalPostResponse result = default;// await _client.PostDatawithkey<JournalPostResponse>(model, url, $"Bearer {token}", getservicekey.data.key, true);

        if (result is null)
        {
            return new JournalPostResponse { HasError = true, IsSuccess = false, ErrorMessage = $"Journal Posting Returned Null: {jsonModel}" };
        }

        if (!result.IsSuccess && result.HasError)
            return new JournalPostResponse { ErrorMessage = $"{result.ErrorMessage} {string.Join(",", result.Errors?.Values.SelectMany(e => e).Select(er => er).ToArray())}", HasError = true, IsSuccess = false };
        return result;
    }

    public static void JournalDefaultsforEod(JournalPostModel model, string Approved_By_BranchName, string Created_By_Branch, string CurrencyCode, DateOnly coreBankingDate)
    {
        model.approvedBy = Environment.GetEnvironmentVariable(EnvNames.EodUser);
        model.postedBy = Environment.GetEnvironmentVariable(EnvNames.EodUser);
        model.InitiatedBy = Environment.GetEnvironmentVariable(EnvNames.EodUser);
        model.InitiatedByBranchCode = (string.IsNullOrEmpty(Created_By_Branch)) ? Guid.Empty.ToString() : Created_By_Branch;
        model.PostedByBranchCode = model.InitiatedByBranchCode;
        // booking.Created_By_Branch ?? Guid.Empty.ToString();
        model.approvedBy = Environment.GetEnvironmentVariable(EnvNames.EodUser);
        if (!string.IsNullOrEmpty(Approved_By_BranchName))
        {
            model.ApprovedByBranchCode = Approved_By_BranchName;
        }
        else
        {
            model.ApprovedByBranchCode = Guid.Empty.ToString();
        }
        model.currencyCode = CurrencyCode;
        model.valueDate = coreBankingDate;

        model.approvedDate = new DateTime(DateTime.UtcNow.Date.Year, DateTime.UtcNow.Date.Month, DateTime.UtcNow.Date.Day, 2, 0, 0, DateTimeKind.Utc);
        model.postedDate = new DateTime(DateTime.UtcNow.Date.Year, DateTime.UtcNow.Date.Month, DateTime.UtcNow.Date.Day, 2, 0, 0, DateTimeKind.Utc);
        model.InitiatedDate = new DateTime(DateTime.UtcNow.Date.Year, DateTime.UtcNow.Date.Month, DateTime.UtcNow.Date.Day, 2, 0, 0, DateTimeKind.Utc);

    }


    private decimal CalculateDailyAccrual(SecurityInstrument security, DateOnly processingDate)
    {
        var perCouponRate = security.CouponRate / 100;

        decimal dailyAccrual = security.DayCountBasis switch
        {
            "ACT/ACT" => CalculateActualActual(security, processingDate, perCouponRate),
            "ACT/360" => CalculateActual360(security, perCouponRate),
            "ACT/365" => CalculateActual365(security, perCouponRate),
            "30/360-US" => Calculate30360US(security, processingDate, perCouponRate),
            "30/360" => Calculate30360Euro(security, processingDate, perCouponRate),
            _ => throw new ArgumentException($"Unsupported day count basis: {security.DayCountBasis}")
        };

        return Math.Round(dailyAccrual * security.FaceValue, 8);
    }
    #region CalculateActual
    private decimal CalculateActualActual(SecurityInstrument security, DateOnly processingDate, decimal perCouponRate)
    {
        var daysInYear = DateTime.IsLeapYear(processingDate.Year) ? 366m : 365m;
        return BondsCalculator.AccruedInterestCalc(processingDate, security.MaturityDate, perCouponRate, security.CouponInterval, 1);
    }

    private decimal CalculateActual360(SecurityInstrument security, decimal perCouponRate)
    {
        return perCouponRate / 360m;
    }

    private decimal CalculateActual365(SecurityInstrument security, decimal perCouponRate)
    {
        return perCouponRate / 365m;
    }

    private decimal Calculate30360US(SecurityInstrument security, DateOnly processingDate, decimal perCouponRate)
    {
        return BondsCalculator.AccruedInterestCalc(processingDate, security.MaturityDate, perCouponRate, security.CouponInterval, 4);
    }

    private decimal Calculate30360Euro(SecurityInstrument security, DateOnly processingDate, decimal perCouponRate)
    {
        return BondsCalculator.AccruedInterestCalc(processingDate, security.MaturityDate, perCouponRate, security.CouponInterval, 4);
    }
    #endregion
    private void ValidateSecurityData(SecurityInstrument security)
    {
        if (security.CouponRate <= 0)
            throw new ArgumentException($"Invalid coupon rate for security {security.SecurityCode}");

        if (security.FaceValue <= 0)
            throw new ArgumentException($"Invalid face value for security {security.SecurityCode}");

        if (security.MaturityDate <= security.IssueDate)
            throw new ArgumentException($"Invalid maturity date for security {security.SecurityCode}");

        if (security.CouponInterval <= 0)
            throw new ArgumentException($"Invalid coupon interval for security {security.SecurityCode}");
    }

    private string GenerateTransactionReference(string securityCode, DateOnly processingDate)
    {
        return $"ACCR_{securityCode}_{processingDate:yyyyMMdd}_{Guid.NewGuid().ToString("N").Substring(0, 8)}";
    }
}

#region FiscalPeriodHolidayModel
public class FiscalPeriodHolidayModel
{
    [DefaultValue("2024-01-15")]
    public string Date { get; set; }
}

public class IsHolidayDataContent
{
    [JsonPropertyName("date")]
    public string Date { get; set; }

    [JsonPropertyName("next_business_day")]
    public string NextBusinessDay { get; set; }

    [JsonPropertyName("is_holiday")]
    public bool IsHoliday { get; set; }

    [JsonPropertyName("is_business_day")]
    public bool IsBusinessDay { get; set; }

    [JsonPropertyName("is_weekend")]
    public bool IsWeekend { get; set; }

    [JsonPropertyName("is_grace_period")]
    public bool IsGracePeriod { get; set; }

    [JsonPropertyName("fiscal_period_code")]
    public string FiscalPeriodCode { get; set; }

    [JsonPropertyName("is_within_current_fiscal")]
    public bool IsWithinCurrentFiscal { get; set; }

    [JsonPropertyName("week_ends")]
    public object WeekEnds { get; set; }

    [JsonPropertyName("week_begins")]
    public object WeekBegins { get; set; }
}

public class IsHolidayResponseModel
{
    [JsonPropertyName("success")]
    public bool Success { get; set; }

    [JsonPropertyName("data")]
    public IsHolidayDataContent Data { get; set; }
}
#endregion


#region JournalPostResponse
public class JournalPostResponse
{
    [JsonPropertyName("value")]
    public Value Value { get; set; }

    [JsonPropertyName("requestId")]
    public string RequestId { get; set; }

    [JsonPropertyName("errorMessage")]
    public string ErrorMessage { get; set; }

    [JsonPropertyName("errors")]
    public IDictionary<string, string[]> Errors { get; set; } = new Dictionary<string, string[]>();

    [JsonPropertyName("hasError")]
    public bool HasError { get; set; }

    [JsonPropertyName("responseCode")]
    public string ResponseCode { get; set; }

    [JsonPropertyName("responseDescription")]
    public string ResponseDescription { get; set; }

    [JsonPropertyName("requestTime")]
    public DateTime RequestTime { get; set; }

    [JsonPropertyName("responseTime")]
    public DateTime ResponseTime { get; set; }

    [JsonPropertyName("activityTime")]
    public decimal ActivityTime { get; set; }

    [JsonPropertyName("isSuccess")]
    public bool IsSuccess { get; set; }

    //[JsonPropertyName("journalPost")]
    //public JournalPostModel? JournalPost { get; set; }
}

public class Value
{
    [JsonPropertyName("transactionId")]
    public string TransactionId { get; set; }
}
#endregion
