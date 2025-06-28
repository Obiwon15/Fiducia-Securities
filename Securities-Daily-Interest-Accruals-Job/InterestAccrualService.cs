using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure.Data;
using RetailCore_Securities_Management.Service.Features.EocLogFeature;
using RetailCore_Securities_Management.Service.Features.FiscalPeriodFeature;
using RetailCore_Securities_Management.Service.Features.JobModels;
using RetailCore_Securities_Management.Service.Features.LoginFeature;
using Securities_Daily_Interest_Accruals_Job.Repositories;
using System;
using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;

namespace Securities_Daily_Interest_Accruals_Job;

public class InterestAccrualService : IInterestAccrualService
{
    private readonly ILoginService _loginService;
    private readonly IFiscalPeriod _fiscalPeriod;
    private readonly IGenericRepository<InterestAccrual> _interestAccruals;
    private readonly ILogger<InterestAccrualService> _logger;
    private readonly IGenericRepository<Product> _productRepository;
    private readonly IGenericRepository<SecurityBooking> _securityBooking;
    private readonly IGenericRepository<SecurityTransaction> _securityTransaction;
    private readonly IGenericRepository<PortfolioCategory> _portfolioCategoryRepository;
    private const int MAX_RETRY_ATTEMPTS = 3;
    private const int RETRY_DELAY_MS = 1000;
    private readonly IHttpHelper _httpHelper;
    private readonly IEocLogService _eocLogService;
    private readonly IEodRepository _eodRepository;
    private readonly IInterestAccrualRepository _interestAccrualRepository;

    public InterestAccrualService(
        IGenericRepository<SecurityBooking> securityBooking,
        IGenericRepository<Product> productRepository,
        IGenericRepository<InterestAccrual> interestAccruals,
        IGenericRepository<SecurityTransaction> securityTransaction,
        IGenericRepository<PortfolioCategory> portfolioCategoryRepository,
        ILoginService loginService,
        IFiscalPeriod fiscalPeriod,
        IHttpHelper httpHelper,

    ILogger<InterestAccrualService> logger,
    IEocLogService eocLogService,
    IEodRepository eodRepository,
    IInterestAccrualRepository interestAccrualRepository)
    {
        _securityBooking = securityBooking;
        _productRepository = productRepository;
        _logger = logger;
        _interestAccruals = interestAccruals;
        _securityTransaction = securityTransaction;
        _portfolioCategoryRepository = portfolioCategoryRepository;
        _loginService = loginService;
        _fiscalPeriod = fiscalPeriod;
        _httpHelper = httpHelper;
        _eocLogService = eocLogService;
        _eodRepository = eodRepository;
        _interestAccrualRepository = interestAccrualRepository;
    }

    public async Task ProcessDailyAccruals(EocRequestModel model)
    {
        var coreBankingDate = DateOnly.Parse(model.coreBankingDate);
        var dateFrom = DateTime.Parse(model.coreBankingDate);
        var startofday = DateTime.SpecifyKind(dateFrom, DateTimeKind.Utc).StartofDay();

        try
        {
            _logger.LogInformation("Starting daily interest accrual processing for Date: {coreBankingDate}", coreBankingDate);

            var testingSql = await _interestAccrualRepository.GetAccrualBatchBooking(coreBankingDate);
            var loginResponse = await _loginService.SystemUserLogin();
            var loginToken = loginResponse.access;

            var isHolidayData = await _fiscalPeriod.isFiscalPeriodHoliday(startofday, loginToken);
            if (isHolidayData == null || isHolidayData.data == null || !isHolidayData.success)
            {
                var message = $"Failed to retrieve holiday info for Date: {coreBankingDate}";
                _logger.LogWarning("Failed to retrieve holiday info for Date: {coreBankingDate}. Message: {Message} Model: {mode}",
                    coreBankingDate, message, model);
                throw new ValidationException(message);
            }

            var processingInfo = new AccrualProcessingInfo
            {
                ProcessingDate = coreBankingDate,
                IsHolidayPeriod = isHolidayData.data.is_holiday,
                NextBusinessDay = isHolidayData.data.is_holiday ?
                    DateOnly.Parse(isHolidayData.data.next_business_day) : null,
                AccrualDays = isHolidayData.data.is_holiday ?
                    (DateOnly.Parse(isHolidayData.data.next_business_day).DayNumber - coreBankingDate.DayNumber) : 1,
                JobId = model.eocRunId,
            };
            // Get active securities query
            var activeBookingsQuery = await _securityBooking.GetAllQueryable(
                filter: booking =>
                    booking.ValueDate <= coreBankingDate && // Only settled positions
                    booking.ProductType == ProductType.InterestBearing && // Only interest bearing
                    !booking.Deleted &&
                    booking.Position != 0 && // Has position
                    booking.MaturityDate > coreBankingDate); // Not matured

            var activeBookings = await activeBookingsQuery.ToListAsync();

            _logger.LogInformation("Found {Count} active security bookings for processing for Date: {coreBankingDate}.",
                activeBookings.Count, coreBankingDate);

            foreach (var booking in activeBookings)
            {
                try
                {
                    var product = await _productRepository.GetByIdAsync(booking.ProductId);
                    if (product == null)
                    {
                        _logger.LogError("Product not found for booking {BookingId}", booking.Id);
                        continue;
                    }

                    await ProcessSecurityBookingAccrual(booking, product, processingInfo, loginResponse);
                }
                catch (Exception ex)
                {
                    processingInfo.ErrorCount++;
                    processingInfo.Errors.Add($"Error processing booking {booking.Id}: {ex.Message}");
                    _logger.LogError(ex, "Error processing accrual for booking {BookingId}", booking.Id);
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
            throw;
        }
    }

    private async Task ProcessSecurityBookingAccrual(
        SecurityBooking booking,
        Product product,
        AccrualProcessingInfo processingInfo,
        LoginResponse loginToken)
    {
        try
        {
            ValidateBookingData(booking, product);

            var previousAccrual = await GetPreviousAccrual(booking.Id, processingInfo.ProcessingDate);

            var dailyAccrual = CalculateDailyAccrual(
                Math.Abs(booking.Position),
                product.CouponRate.Value,
                product.CountBasis,
                processingInfo.ProcessingDate,
                processingInfo.AccrualDays);

            // Calculate new cumulative accrual
            var cumulativeAccrual = (previousAccrual?.CumulativeAccruedInterest ?? 0) + dailyAccrual;

            var accrualRecord = new InterestAccrual
            {
                Id = Guid.NewGuid(),
                SecurityBookingId = booking.Id,
                SecurityCode = product.SecurityCode,
                AccrualDate = processingInfo.ProcessingDate,
                DailyAccrualAmount = dailyAccrual,
                CumulativeAccruedInterest = cumulativeAccrual,
                CouponRate = product.CouponRate,
                NextCouponDate = product.NextCouponDate.Value,
                MaturityDate = product.MaturityDate,
                PortfolioTypeCategory = booking.Portfolio_Type_Category,
                DayCountBasis = product.CountBasis,
                Currency = booking.Currency,
                TransactionReference = GenerateTransactionReference(booking.Id.ToString(), processingInfo.ProcessingDate),
                IsActive = true,
                ProcessingJobId = processingInfo.JobId,
                DaysAccrued = processingInfo.AccrualDays,
                IsHolidayPeriod = processingInfo.IsHolidayPeriod,
                NextBusinessDay = processingInfo.NextBusinessDay,
                BookingType = booking.BookingType,
                Position = booking.Position,
            };

            await _interestAccruals.AddAsync(accrualRecord);

            // Handle coupon payment date
            if (processingInfo.ProcessingDate == product.NextCouponDate)
            {
                await HandleCouponDate(booking, product, processingInfo.ProcessingDate);
            }

            // Post to ledger based on booking type
            await PostAccrualToLedger(booking, product, accrualRecord, processingInfo, loginToken);

            processingInfo.ProcessedCount++;
        }
        catch (Exception ex)
        {
            processingInfo.ErrorCount++;
            processingInfo.Errors.Add($"Error processing {booking.Id}: {ex.Message}");
            _logger.LogError(ex, "Error processing accrual for booking {BookingId}", booking.Id);
        }
    }

    private async Task HandleCouponDate(SecurityBooking booking, Product product, DateOnly processingDate)
    {
        product.LastCouponDate = product.NextCouponDate;
        product.NextCouponDate = CouponDates.COUPNCDCalc(
            processingDate,
            product.MaturityDate,
            (int)product.CouponFrequency); // Use correct frequency

        await _productRepository.UpdateAsync(product);

        _logger.LogInformation(
            "Reset accrual for booking {BookingId} on coupon date. New next coupon date: {NextCouponDate}",
            booking.Id,
            product.NextCouponDate);
    }

    private async Task<InterestAccrual> GetPreviousAccrual(Guid bookingId, DateOnly beforeDate)
    {
        var previousAccruals = await _interestAccruals.GetAllQueryable(x =>
            x.SecurityBookingId == bookingId &&
            x.AccrualDate < beforeDate,
            q => q.OrderByDescending(x => x.AccrualDate));

        return previousAccruals?.FirstOrDefault();
    }

    private decimal CalculateDailyAccrual(
        decimal position,
        decimal couponRate,
        CountBasis dayCountBasis,
        DateOnly processingDate,
        int daysToAccrue = 1)
    {
        var perCouponRate = couponRate / 100;
        var denominator = dayCountBasis switch
        {
            CountBasis.Actual_Actual => DateTime.IsLeapYear(processingDate.Year) ? 366m : 365m,
            CountBasis.Actual_360 => 360m,
            CountBasis.Actual_365 => 365m,
            CountBasis.Thirty_360 => 360m,
            _ => throw new ArgumentException($"Unsupported day count basis: {dayCountBasis}")
        };

        var dailyAccrual = (position * perCouponRate) / denominator;
        return Math.Round(dailyAccrual * daysToAccrue, 8);
    }

    private void ValidateBookingData(SecurityBooking booking, Product product)
    {
        if (product.CouponRate <= 0)
            throw new ArgumentException($"Invalid coupon rate for booking {booking.Id}");

        if (booking.Position == 0)
            throw new ArgumentException($"Zero position for booking {booking.Id}");

        if (booking.MaturityDate <= booking.ValueDate)
            throw new ArgumentException($"Invalid maturity date for booking {booking.Id}");

        if (product.CouponFrequency <= 0)
            throw new ArgumentException($"Invalid coupon frequency for booking {booking.Id}");
    }

    private string GenerateTransactionReference(string bookingId, DateOnly processingDate)
    {
        return $"ACCR_{bookingId}_{processingDate:yyyyMMdd}_{Guid.NewGuid().ToString("N").Substring(0, 8)}";
    }

    //private async Task<LoginResponse> SystemUserLogin()
    //{
    //    var baseUrl = Environment.GetEnvironmentVariable(EnvNames.AuthUrl);
    //    LoginModel model = new()
    //    {
    //        Email = Environment.GetEnvironmentVariable(EnvNames.EodUser) ?? "admin@peerless.com",
    //        Password = Environment.GetEnvironmentVariable(EnvNames.EodPassword) ?? "Password@@1"
    //    };

    //    var url = $"{baseUrl}/api/v1/auth/login/";
    //    try
    //    {
    //        var data = await _httpclient.PostData<LoginResponse>(model, url, "");
    //        if (!data.status)
    //        {
    //            var logError = $"Login failed for {model.Email}, background processing aborted";
    //            throw new ValidationException(logError);
    //        }

    //        return data.data;
    //    }
    //    catch (Exception ex)
    //    {
    //        var logError =
    //            $"Login failed for {model.Email}, background processing aborted,{ex.Message ?? ex.InnerException?.Message}";
    //        throw new ValidationException(logError);
    //    }
    //}

    private async Task PostAccrualToLedger(
        SecurityBooking booking,
        Product product,
        InterestAccrual accrual,
        AccrualProcessingInfo processingInfo,
        LoginResponse loginToken)
    {
        try
        {
            // Check for duplicate posting
            var existingPosting = await _securityTransaction.GetBy(t =>
                t.SecurityBookingId == booking.Id &&
                t.ValueDate == processingInfo.ProcessingDate &&
                t.TransactionType == BookingTransactionType.DailyAccrual &&
                t.IsJournalPosted);

            if (existingPosting != null)
            {
                _logger.LogWarning("Accrual already posted for booking {BookingId} on {Date}",
                    booking.Id, processingInfo.ProcessingDate);
                return;
            }

            // Get portfolio GL accounts
            var portfolioCategory = await _portfolioCategoryRepository.GetBy(p =>
                p.Category == booking.Portfolio_Type_Category &&
                p.Sub_Category == product.InterestBearingInstrumentType &&
                !p.Deleted);

            if (portfolioCategory == null)
            {
                throw new ValidationException($"Portfolio category GL mapping not found for {booking.Portfolio_Type_Category}");
            }

            if (accrual.DailyAccrualAmount <= 0)
            {
                _logger.LogWarning("Skipping zero or negative accrual amount for booking {BookingId}", booking.Id);
                return;
            }

            var retryCount = 0;
            JournalPostResponse journalResponse;

            do
            {
                if (retryCount > 0)
                {
                    await Task.Delay(RETRY_DELAY_MS * retryCount);
                    _logger.LogInformation("Retry attempt {RetryCount} for booking {BookingId}",
                        retryCount, booking.Id);
                }

                // Prepare journal entries using portfolio accounts
                journalResponse = await PostToLedgerForDailyInterestAccural(
                    accrual.DailyAccrualAmount,
                    processingInfo.AccrualDays,
                    portfolioCategory.CouponRecievableAccount,  // Debit - Accrued Interest Receivable
                    booking.CustomerInvestmentAccount,
                    portfolioCategory.PorLAccount,  // Credit - Interest Income Account
                    booking.Currency,
                    $"Daily Interest Accrual - {booking.Portfolio_Type_Category} - {booking.BookingType}",
                    booking.Approved_By_BranchName,
                    booking.Created_By_Branch,
                    loginToken,
                    processingInfo.ProcessingDate);

                retryCount++;

            } while (!journalResponse.IsSuccess && retryCount < MAX_RETRY_ATTEMPTS);

            if (!journalResponse.IsSuccess)
            {
                _logger.LogError("Failed to post journal for booking {BookingId} after {RetryCount} attempts: {Error}",
                    booking.Id, retryCount, journalResponse.ErrorMessage);

                accrual.JournalPostingStatus = "Failed";
                accrual.JournalPostingError = journalResponse.ErrorMessage;
                await _interestAccruals.UpdateAsync(accrual);
                return;
            }

            // Record transaction with portfolio information
            await SaveAccrualTransaction(
                booking,
                portfolioCategory,
                accrual,
                journalResponse,
                processingInfo);

            // Update booking's accrued interest
            booking.CurrentAccruedInterest = (booking?.CurrentAccruedInterest ?? 0) + accrual.DailyAccrualAmount;
            await _securityBooking.UpdateAsync(booking);

            _logger.LogInformation(
                "Successfully posted accrual for booking {BookingId}, Amount: {Amount}, Portfolio: {Portfolio}",
                booking.Id,
                accrual.DailyAccrualAmount,
                booking.Portfolio_Type_Category);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error posting journal for booking {BookingId}", booking.Id);
            throw;
        }
    }

    private async Task SaveAccrualTransaction(
        SecurityBooking booking,
        PortfolioCategory portfolioCategory,
        InterestAccrual accrual,
        JournalPostResponse journalResponse,
        AccrualProcessingInfo processingInfo)
    {
        try
        {
            if (journalResponse?.value == null)
                throw new ValidationException("Journal response or transaction ID is null");

            var transaction = new SecurityTransaction
            {
                Id = Guid.NewGuid(),
                SecurityBookingId = booking.Id,
                SecurityCode = booking.SecurityCode,
                SecurityName = booking.SecurityName,
                BookingTransactionType = BookingTransactionType.DailyAccrual,
                TransactionType = BookingTransactionType.DailyAccrual,
                CustomerTransactionType = BookingTransactionType.DailyAccrual,
                AccruedInterest = accrual.DailyAccrualAmount,
                CouponRate = accrual.CouponRate ?? 0,
                ValueDate = processingInfo.ProcessingDate,
                TradeDate = processingInfo.ProcessingDate,
                Currency = booking.Currency,
                JournalPostingReference = journalResponse.value.transactionId,
                TransactionId = journalResponse.value.transactionId,
                IsJournalPosted = true,
                IsCompleted = true,

                // Customer/Owner Information
                //OwnerId = booking.OwnerId,
                CustomerPortfolioId = booking.CustomerPortfolioId?.ToString(),
                SubAccountId = booking.SubAccountId?.ToString(),

                // Transaction Details
                FaceValue = booking.FaceValue,
                Price = booking.Price,
                Consideration = accrual.DailyAccrualAmount,
                DirtyPrice = booking.DirtyPrice,
                Yield = booking.Yield,
                Position = booking.Position,

                //// Portfolio Information
                //Portfolio_Type_Category = booking.Portfolio_Type_Category,
                //Portfolio_Type_Sub_Category = booking.Portfolio_Type_Sub_Category,

                // GL Accounts
                DestinationCasaAccount = portfolioCategory.CouponRecievableAccount,

                // Processing Information
                Created_By = Environment.GetEnvironmentVariable(EnvNames.EodUser),
                Approved_By = Environment.GetEnvironmentVariable(EnvNames.EodUser),
                Created_By_Branch = booking.Created_By_Branch,
                Approved_By_BranchName = booking.Approved_By_BranchName,

                // Accrual Specific
                AccrualDays = processingInfo.AccrualDays,
                Narration = $"Daily Interest Accrual for {booking.SecurityCode} - {booking.Portfolio_Type_Category} - {booking.BookingType}",

                // Additional Fields
                Discount_Premium = booking.Discount_Premium,
                Mtm_Adjustment_Amount = booking?.Mtm_Adjustment_Amount ?? 0,
                Commission = 0, // No commission for accruals
                TradeDirection = null, // Not applicable for accruals,
                BuyPrice = booking?.BuyPrice ?? booking.Price, // confirm this logic and know why Buyg Price is not nullable
                SellPrice = booking.SellPrice,
                BuyYield = booking?.BuyYield ?? booking.Yield,
                SellYield = booking.SellYield,
                NetSettlement = booking.NetSettlement,
                BuyConsideration = booking.BuyConsideration ?? 0,
                SellConsideration = booking.SellConsideration ?? 0,
                WithHoldingTax = booking.WithHoldingTax ?? 0,
                SellCounterParty = booking.SellCounterParty ?? string.Empty,
                BuyCounterParty = booking.BuyCounterParty ?? string.Empty,
                SecurityBookingRequestId = booking.SecurityBookingRequestId ?? Guid.Empty,
                BookingType = booking.BookingType,
                FMDQCharge = booking.FMDQCharge ?? 0,
                CustodyFee = booking.CustodyFee ?? 0,
                Created_By_BranchName = booking.Created_By_BranchName ?? string.Empty,
                Department = booking.Department ?? string.Empty,
                Created_By_Id = booking.Created_By_Id ?? string.Empty,
                Created_At = DateTime.UtcNow,
            };

            // Validate critical fields
            if (string.IsNullOrEmpty(transaction.SecurityCode))
                throw new ValidationException($"Security code is required for booking {booking.Id}");

            if (transaction.AccruedInterest <= 0)
                throw new ValidationException($"Invalid accrued interest amount for booking {booking.Id}");

            await _securityTransaction.AddAsync(transaction);

            _logger.LogInformation(
                "Saved accrual transaction for booking {BookingId}, Amount: {Amount}, Portfolio: {Portfolio}, TransactionId: {TransactionId}",
                booking.Id,
                transaction.AccruedInterest,
                transaction.CustomerPortfolioId,
                transaction.TransactionId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error saving accrual transaction for booking {BookingId}", booking.Id);
            throw;
        }
    }

    private async Task<JournalPostResponse> PostToLedgerForDailyInterestAccural(
        decimal interest,
        int days,
        string interestAccount,
        string customerInvestmentAccount,
        string expenseAccount,
        string currencyCode,
        string producttype,
        string approved_By_BranchName,
        string created_By_Branch,
        LoginResponse token,
        DateOnly coreBankingDate)
    {
        var transactionId = Guid.NewGuid().ToString();
        var result = new JournalPostResponse();
        var postingLogInfo = new Dictionary<string, object>
        {
            ["TransactionId"] = transactionId,
            ["InterestAccount"] = interestAccount,
            ["CustomerAccount"] = customerInvestmentAccount,
            ["ExpenseAccount"] = expenseAccount,
            ["Amount"] = interest,
            ["Currency"] = currencyCode,
            ["ValueDate"] = coreBankingDate,
            ["ProductType"] = producttype
        };

        try
        {
            if (string.IsNullOrEmpty(interestAccount))
            {
                var error = "Interest account is null or empty";
                _logger.LogWarning("{Error} - Transaction: {TransactionId}, Account: {Account}",
                    error, transactionId, interestAccount);
                return new JournalPostResponse
                {
                    hasError = true,
                    IsSuccess = false,
                    ErrorMessage = error,
                    requestId = transactionId
                };
            }

            if (string.IsNullOrEmpty(expenseAccount))
            {
                var error = "Expense account is null or empty";
                _logger.LogError("{Error} - Transaction: {TransactionId}, Account: {Account}",
                    error, transactionId, expenseAccount);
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
                creditEntries = new List<Creditentry>
                {
                    new()
                    {
                        creditAmount = interest,
                        creditAccountNumber = interestAccount,
                        creditNarration = $"Daily interest accrual for {producttype} - {transactionId}"
                    }
                },
                debitEntries = new List<Debitentry>
                {
                    new()
                    {
                        debitAmount = interest,
                        debitAccountNumber = expenseAccount,
                        debitNarration = $"Daily interest accrual for {producttype} - {transactionId}"
                    }
                },
                currencyCode = currencyCode ?? "NGN",//TODO: Remove before , just for test
                reconciliationRemarks = $"Investment Daily interest of {days} days for {producttype} - {transactionId}",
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

            var baseUrl = Environment.GetEnvironmentVariable(EnvNames.AccountingUrl);
            var url = $"{baseUrl}/postjournal/investment";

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
