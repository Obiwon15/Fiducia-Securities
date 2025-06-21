global using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.JobModels;
using System.ComponentModel.DataAnnotations;

namespace Securities_Daily_Interest_Accruals_Job;

public partial class InterestAccrualService : IInterestAccrualService
{
    private readonly IHttpHelper _httpclient;
    private readonly IInterestAccrualRepository _interestAccrualRepository;
    private readonly IGenericRepository<InterestAccrual> _interestAccruals;
    private readonly ILogger<InterestAccrualService> _logger;
    private readonly IGenericRepository<Product> _productRepository;
    private readonly IGenericRepository<SecurityBooking> _securityBooking;
    private readonly IGenericRepository<SecurityTransaction> _securityTransaction;
    private readonly IGenericRepository<PortfolioCategory> _portfolioCategoryRepository;
    private const int MAX_RETRY_ATTEMPTS = 3;
    private const int RETRY_DELAY_MS = 1000;

    public InterestAccrualService(
        IGenericRepository<SecurityBooking> securityBooking,
        IGenericRepository<Product> productRepository,
        IGenericRepository<InterestAccrual> interestAccruals,
        IGenericRepository<SecurityTransaction> securityTransaction,
        IGenericRepository<PortfolioCategory> portfolioCategoryRepository,
        IHttpHelper httpHelper,
        ILogger<InterestAccrualService> logger,
        IInterestAccrualRepository interestAccrualRepository)
    {
        _securityBooking = securityBooking;
        _productRepository = productRepository;
        _logger = logger;
        _interestAccruals = interestAccruals;
        _securityTransaction = securityTransaction;
        _portfolioCategoryRepository = portfolioCategoryRepository;
        _httpclient = httpHelper;
        _interestAccrualRepository = interestAccrualRepository;
    }

    public async Task ProcessDailyAccruals(DateOnly processingDate)
    {
        _logger.LogInformation("Starting daily interest accrual processing for Date: {ProcessingDate}", processingDate);
        AccrualProcessingInfo processingInfo = null;
        try
        {
            var loginResponse = await SystemUserLogin();
            var loginToken = loginResponse.Access;

            var isHolidayResult = await _httpclient.PostData<IsHolidayResponseModel>(
                new { date = processingDate.ToString("yyyy-MM-dd") },
                Environment.GetEnvironmentVariable(EnvNames.Fiscal_Period_Url),
                loginToken);
            ValidateHolidayData(isHolidayResult, processingDate);

            processingInfo = CreateProcessingInfo(isHolidayResult, processingDate);
            var activeBookings = await GetActiveBookingDtos(processingDate);
            _logger.LogInformation("Found {Count} active security bookings for processing", activeBookings.Count);

            foreach (var booking in activeBookings)
                await ProcessBookingWithHandling(booking, processingInfo, loginResponse);

            LogProcessingSummary(processingDate, processingInfo);
            LogHolidayInfoIfNeeded(processingInfo);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing daily accruals for date {ProcessingDate}", processingDate);
            if (processingInfo != null)
                LogProcessingSummary(processingDate, processingInfo);
            throw;
        }
    }

    private void LogProcessingSummary(DateOnly processingDate, AccrualProcessingInfo processingInfo)
    {
        _logger.LogInformation(
            "Completed daily interest accrual processing for date: {ProcessingDate}. Processed: {ProcessedCount}, Errors: {ErrorCount}",
            processingDate, processingInfo.ProcessedCount, processingInfo.ErrorCount);
    }

    private void LogHolidayInfoIfNeeded(AccrualProcessingInfo processingInfo)
    {
        if (processingInfo.IsHolidayPeriod)
        {
            _logger.LogInformation(
                "Holiday period detected. Next processing date: {NextBusinessDay}",
                processingInfo.NextBusinessDay);
        }
    }

    private void ValidateHolidayData((bool status, string message, IsHolidayResponseModel? data) isHolidayResult, DateOnly processingDate)
    {
        if (!isHolidayResult.status)
        {
            _logger.LogWarning("Failed to retrieve holiday info for Date: {ProcessingDate}. Message: {Message}",
                processingDate, isHolidayResult.message);
            throw new ValidationException(isHolidayResult.message);
        }
        if (isHolidayResult.data == null)
        {
            _logger.LogWarning("Holiday data is null for Date: {ProcessingDate}", processingDate);
            throw new ValidationException("Holiday data is null");
        }
    }

    private AccrualProcessingInfo CreateProcessingInfo((bool status, string message, IsHolidayResponseModel? data) isHolidayResult, DateOnly processingDate)
    {
        var data = isHolidayResult.data!.Data;
        return new AccrualProcessingInfo
        {
            ProcessingDate = processingDate,
            IsHolidayPeriod = data.IsHoliday,
            NextBusinessDay = data.IsHoliday ? DateOnly.Parse(data.NextBusinessDay) : null,
            AccrualDays = data.IsHoliday ? (DateOnly.Parse(data.NextBusinessDay).DayNumber - processingDate.DayNumber) : 1,
            JobId = Guid.NewGuid()
        };
    }

    private async Task<List<AccrualBatchBookingDto>> GetActiveBookingDtos(DateOnly processingDate)
    {
        //do not tampere with this comment i will handle it myself later
        /*   var query = _securityBooking.Query()
               .AsNoTracking()
               .Where(booking =>
                   booking.ValueDate <= processingDate &&
                   booking.ProductType == ProductType.InterestBearing &&
                   !booking.Deleted &&
                   booking.Position != 0 &&
                   booking.MaturityDate > processingDate)
               .Join(_productRepository.Query().AsNoTracking(),
                   booking => booking.ProductId,
                   product => product.Id,
                   (booking, product) => new { booking, product })
               .Join(_portfolioCategoryRepository.Query().AsNoTracking(),
                   bp => new { Category = bp.booking.Portfolio_Type_Category, Sub_Category = bp.product.InterestBearingInstrumentType },
                   pc => new { Category = pc.Category, Sub_Category = pc.Sub_Category },
                   (bp, pc) => new { bp.booking, bp.product, pc })
               .Select(x => new AccrualBatchBookingDto
               {
                   BookingId = x.booking.Id,
                   ProductId = x.product.Id,
                   SecurityCode = x.product.SecurityCode,
                   Currency = x.booking.Currency,
                   Position = x.booking.Position,
                   FaceValue = x.booking.FaceValue,
                   Price = x.booking.Price,
                   CurrentAccruedInterest = x.booking.CurrentAccruedInterest,
                   ValueDate = x.booking.ValueDate,
                   MaturityDate = x.booking.MaturityDate,
                   PortfolioTypeCategory = x.booking.Portfolio_Type_Category,
                   CustomerInvestmentAccount = x.booking.CustomerInvestmentAccount,
                   Approved_By_BranchName = x.booking.Approved_By_BranchName,
                   Created_By_Branch = x.booking.Created_By_Branch,
                   BookingType = x.booking.BookingType,
                   Discount_Premium = x.booking.Discount_Premium,
                   DirtyPrice = x.booking.DirtyPrice,
                   Yield = x.booking.Yield,
                   BuyPrice = x.booking.BuyPrice,
                   SellPrice = x.booking.SellPrice,
                   BuyYield = x.booking.BuyYield,
                   SellYield = x.booking.SellYield,
                   NetSettlement = x.booking.NetSettlement,
                   BuyConsideration = x.booking.BuyConsideration,
                   SellConsideration = x.booking.SellConsideration,
                   WithHoldingTax = x.booking.WithHoldingTax,
                   SellCounterParty = x.booking.SellCounterParty,
                   BuyCounterParty = x.booking.BuyCounterParty,
                   SecurityBookingRequestId = x.booking.SecurityBookingRequestId,
                   FMDQCharge = x.booking.FMDQCharge,
                   CustodyFee = x.booking.CustodyFee,
                   Created_By_BranchName = x.booking.Created_By_BranchName,
                   Department = x.booking.Department,
                   Created_By_Id = x.booking.Created_By_Id,
                   CustomerPortfolioId = x.booking.CustomerPortfolioId,
                   SubAccountId = x.booking.SubAccountId,
                   CouponRate = x.product.CouponRate ?? 0,
                   CouponFrequency = (int)x.product.CouponFrequency,
                   CountBasis = x.product.CountBasis,
                   NextCouponDate = x.product.NextCouponDate,
                   LastCouponDate = x.product.LastCouponDate ?? DateOnly.MinValue,
                   ProductMaturityDate = x.product.MaturityDate,
                   InterestBearingInstrumentType = x.product.InterestBearingInstrumentType,
                   CouponRecievableAccount = x.pc.CouponRecievableAccount,
                   PorLAccount = x.pc.PorLAccount,
                   PreviousCumulativeAccruedInterest = null // Will be filled in next step
               });*/

        // To get previous accruals, fetch in a separate query and join in memory
        var dtos = _interestAccrualRepository.GetAccrualBatchBooking(processingDate); // await query.ToListAsync();
                                                                                      //do not tampere with this comment i will handle it myself later
        /*    var bookingIds = dtos.Select(x => x.BookingId).ToList();
            var prevAccruals = await _interestAccruals.AsNoTracking()
                .Where(x => bookingIds.Contains(x.SecurityBookingId) && x.AccrualDate < processingDate)
                .GroupBy(x => x.SecurityBookingId)
                .Select(g => new { BookingId = g.Key, PrevCumulative = g.OrderByDescending(x => x.AccrualDate).FirstOrDefault().CumulativeAccruedInterest })
                .ToListAsync();*/
        var bookingIds = dtos.Select(x => x.BookingId).ToList();
        var prevAccrualDict = _interestAccrualRepository.PrevAccruals(bookingIds);// prevAccruals.ToDictionary(x => x.BookingId, x => x.PrevCumulative);
        foreach (var dto in dtos)
        {
            if (prevAccrualDict.TryGetValue(dto.BookingId, out var prev))
                dto.PreviousCumulativeAccruedInterest = prev;
        }
        return dtos;
    }

    private async Task ProcessBookingWithHandling(AccrualBatchBookingDto booking, AccrualProcessingInfo processingInfo, LoginResponse loginResponse)
    {
        try
        {
            ValidateBookingData(booking);

            var dailyAccrual = CalculateDailyAccrual(
                Math.Abs(booking.Position),
                booking.CouponRate,
                booking.CountBasis,
                processingInfo.ProcessingDate,
                processingInfo.AccrualDays);

            // Calculate new cumulative accrual
            var cumulativeAccrual = (booking.PreviousCumulativeAccruedInterest ?? 0) + dailyAccrual;

            var accrualRecord = new InterestAccrual
            {
                Id = Guid.NewGuid(),
                SecurityBookingId = booking.BookingId,
                SecurityCode = booking.SecurityCode,
                AccrualDate = processingInfo.ProcessingDate,
                DailyAccrualAmount = dailyAccrual,
                CumulativeAccruedInterest = cumulativeAccrual,
                CouponRate = booking.CouponRate,
                NextCouponDate = booking.NextCouponDate.Value,
                MaturityDate = booking.ProductMaturityDate,
                PortfolioTypeCategory = Enum.Parse<Portfolio_Type_Category>(booking.PortfolioTypeCategory),
                DayCountBasis = booking.CountBasis,
                Currency = booking.Currency,
                TransactionReference = GenerateTransactionReference(booking.BookingId.ToString(), processingInfo.ProcessingDate),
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
            if (processingInfo.ProcessingDate == booking.NextCouponDate)
            {
                await HandleCouponDate(booking, processingInfo.ProcessingDate);
            }

            // Post to ledger based on booking type
            await PostAccrualToLedger(booking, accrualRecord, processingInfo, loginResponse);

            processingInfo.ProcessedCount++;
        }
        catch (Exception ex)
        {
            processingInfo.ErrorCount++;
            processingInfo.Errors.Add($"Error processing {booking.BookingId}: {ex.Message}");
            _logger.LogError(ex, "Error processing accrual for booking {BookingId}", booking.BookingId);
        }
    }

    private async Task HandleCouponDate(AccrualBatchBookingDto booking, DateOnly processingDate)
    {
        booking.LastCouponDate = booking.NextCouponDate.Value;
        booking.NextCouponDate = CouponDates.COUPNCDCalc(
            processingDate,
            booking.ProductMaturityDate,
            booking.CouponFrequency); // Use correct frequency

        _logger.LogInformation(
            "Reset accrual for booking {BookingId} on coupon date. New next coupon date: {NextCouponDate}",
            booking.BookingId,
            booking.NextCouponDate);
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

    private void ValidateBookingData(AccrualBatchBookingDto booking)
    {
        if (booking.CouponRate <= 0)
            throw new ArgumentException($"Invalid coupon rate for booking {booking.BookingId}");

        if (booking.Position == 0)
            throw new ArgumentException($"Zero position for booking {booking.BookingId}");

        if (booking.MaturityDate <= booking.ValueDate)
            throw new ArgumentException($"Invalid maturity date for booking {booking.BookingId}");

        if (booking.CouponFrequency <= 0)
            throw new ArgumentException($"Invalid coupon frequency for booking {booking.BookingId}");
    }

    private string GenerateTransactionReference(string bookingId, DateOnly processingDate)
    {
        return $"ACCR_{bookingId}_{processingDate:yyyyMMdd}_{Guid.NewGuid().ToString("N").Substring(0, 8)}";
    }

    private async Task<LoginResponse> SystemUserLogin()
    {
        var baseUrl = Environment.GetEnvironmentVariable(EnvNames.AuthUrl);
        LoginModel model = new()
        {
            Email = Environment.GetEnvironmentVariable(EnvNames.EodUser) ?? "admin@peerless.com",
            Password = Environment.GetEnvironmentVariable(EnvNames.EodPassword) ?? "Password@@1"
        };

        var url = $"{baseUrl}/api/v1/auth/login/";
        try
        {
            var data = await _httpclient.PostData<LoginResponse>(model, url, "");
            if (!data.status)
            {
                var logError = $"Login failed for {model.Email}, background processing aborted";
                throw new ValidationException(logError);
            }

            return data.data;
        }
        catch (Exception ex)
        {
            var logError =
                $"Login failed for {model.Email}, background processing aborted,{ex.Message ?? ex.InnerException?.Message}";
            throw new ValidationException(logError);
        }
    }

    private async Task PostAccrualToLedger(
        AccrualBatchBookingDto booking,
        InterestAccrual accrual,
        AccrualProcessingInfo processingInfo,
        LoginResponse loginToken)
    {
        try
        {
            // Check for duplicate posting
            var existingPosting = await _securityTransaction.GetBy(t =>
                t.SecurityBookingId == booking.BookingId &&
                t.ValueDate == processingInfo.ProcessingDate &&
                t.TransactionType == BookingTransactionType.DailyAccrual &&
                t.IsJournalPosted);

            if (existingPosting != null)
            {
                _logger.LogWarning("Accrual already posted for booking {BookingId} on {Date}",
                    booking.BookingId, processingInfo.ProcessingDate);
                return;
            }

            if (accrual.DailyAccrualAmount <= 0)
            {
                _logger.LogWarning("Skipping zero or negative accrual amount for booking {BookingId}", booking.BookingId);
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
                        retryCount, booking.BookingId);
                }

                // Prepare journal entries using portfolio accounts
                journalResponse = await PostToLedgerForDailyInterestAccural(
                    accrual.DailyAccrualAmount,
                    processingInfo.AccrualDays,
                    booking.CouponRecievableAccount,  // Debit - Accrued Interest Receivable
                    booking.CustomerInvestmentAccount,
                    booking.PorLAccount,  // Credit - Interest Income Account
                    booking.Currency,
                    $"Daily Interest Accrual - {booking.PortfolioTypeCategory} - {booking.BookingType}",
                    booking.Approved_By_BranchName,
                    booking.Created_By_Branch,
                    loginToken,
                    processingInfo.ProcessingDate);

                retryCount++;

            } while (!journalResponse.IsSuccess && retryCount < MAX_RETRY_ATTEMPTS);

            if (!journalResponse.IsSuccess)
            {
                _logger.LogError("Failed to post journal for booking {BookingId} after {RetryCount} attempts: {Error}",
                    booking.BookingId, retryCount, journalResponse.ErrorMessage);

                accrual.JournalPostingStatus = "Failed";
                accrual.JournalPostingError = journalResponse.ErrorMessage;
                await _interestAccruals.UpdateAsync(accrual);
                return;
            }

            // Record transaction with portfolio information
            await SaveAccrualTransaction(
                booking,
                accrual,
                journalResponse,
                processingInfo);

            _logger.LogInformation(
                "Successfully posted accrual for booking {BookingId}, Amount: {Amount}, Portfolio: {Portfolio}",
                booking.BookingId,
                accrual.DailyAccrualAmount,
                booking.PortfolioTypeCategory);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error posting journal for booking {BookingId}", booking.BookingId);
            throw;
        }
    }

    private async Task SaveAccrualTransaction(
        AccrualBatchBookingDto booking,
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
                SecurityBookingId = booking.BookingId,
                SecurityCode = booking.SecurityCode,
                SecurityName = booking.SecurityCode, // Assuming SecurityName is same as SecurityCode for DTO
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
                CustomerPortfolioId = booking.CustomerPortfolioId?.ToString(),
                SubAccountId = booking.SubAccountId?.ToString(),

                // Transaction Details
                FaceValue = booking.FaceValue,
                Price = booking.Price,
                Consideration = accrual.DailyAccrualAmount,
                DirtyPrice = booking.DirtyPrice,
                Yield = booking.Yield,
                Position = booking.Position,

                // GL Accounts
                DestinationCasaAccount = booking.CouponRecievableAccount,

                // Processing Information
                Created_By = Environment.GetEnvironmentVariable(EnvNames.EodUser),
                Approved_By = Environment.GetEnvironmentVariable(EnvNames.EodUser),
                Created_By_Branch = booking.Created_By_Branch,
                Approved_By_BranchName = booking.Approved_By_BranchName,

                // Accrual Specific
                AccrualDays = processingInfo.AccrualDays,
                Narration = $"Daily Interest Accrual for {booking.SecurityCode} - {booking.PortfolioTypeCategory} - {booking.BookingType}",

                // Additional Fields
                Discount_Premium = booking.Discount_Premium,
                Mtm_Adjustment_Amount = 0, // Assuming no MTM adjustment for DTO
                Commission = 0, // No commission for accruals
                TradeDirection = null, // Not applicable for accruals,
                BuyPrice = booking.BuyPrice ?? booking.Price,
                SellPrice = booking.SellPrice,
                BuyYield = booking.BuyYield ?? booking.Yield,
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
                throw new ValidationException($"Security code is required for booking {booking.BookingId}");

            if (transaction.AccruedInterest <= 0)
                throw new ValidationException($"Invalid accrued interest amount for booking {booking.BookingId}");

            await _securityTransaction.AddAsync(transaction);

            _logger.LogInformation(
                "Saved accrual transaction for booking {BookingId}, Amount: {Amount}, Portfolio: {Portfolio}, TransactionId: {TransactionId}",
                booking.BookingId,
                transaction.AccruedInterest,
                transaction.CustomerPortfolioId,
                transaction.TransactionId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error saving accrual transaction for booking {BookingId}", booking.BookingId);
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

            if (string.IsNullOrEmpty(token?.Access))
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

            var result = await _httpclient.PostDatawithkey<JournalPostResponse>(
                model,
                url,
                token.Access,
                EnvNames.ServiceKey,
                true);

            // If token expired, retry once with a new token
            if (!result.status && result.message != null && result.message.Contains("ERROR401", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogWarning("Token expired or unauthorized. Attempting to re-login and retry journal posting. Transaction: {TransactionId}", model.requestId);

                token = await SystemUserLogin();
                result = await _httpclient.PostDatawithkey<JournalPostResponse>(
                    model,
                    url,
                    token.Access,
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
