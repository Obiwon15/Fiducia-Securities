using Microsoft.Extensions.Logging;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore; // Add this for ToListAsync

namespace Securities_Daily_Interest_Accruals_Job;

public class InterestAccrualService : IInterestAccrualService
{
    private readonly IHttpHelper _httpclient;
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
        ILogger<InterestAccrualService> logger)
    {
        _securityBooking = securityBooking;
        _productRepository = productRepository;
        _logger = logger;
        _interestAccruals = interestAccruals;
        _securityTransaction = securityTransaction;
        _portfolioCategoryRepository = portfolioCategoryRepository;
        _httpclient = httpHelper;
    }

    public async Task ProcessDailyAccruals(DateOnly processingDate)
    {
        try
        {
            _logger.LogInformation("Starting daily interest accrual processing for date: {ProcessingDate}", processingDate);

            var loginstaus = await SystemUserLogin();
            var loginToken = loginstaus.Access;

            var isHolidayData = await _httpclient.PostData<IsHolidayResponseModel>(
                new { date = processingDate.ToString("yyyy-MM-dd") },
                Environment.GetEnvironmentVariable(EnvNames.Fiscal_Period_Url) ??
                "https://dev-api-seabaas.sterling.ng/fiscal-period/api/v2/fiscal-periods/date-info",
                loginToken);

            //test data for isHolidayData
            isHolidayData = isHolidayData.status ? isHolidayData : new(true, "Successfully fetched holiday info", new IsHolidayResponseModel
            {
                Data = new IsHolidayDataContent
                {
                    Date = "2025-06-09",
                    NextBusinessDay = "2025-06-10",
                    IsHoliday = false,
                    IsBusinessDay = false,
                    IsWeekend = true,
                    IsGracePeriod = false,
                    FiscalPeriodCode = "FZ-2025",
                    IsWithinCurrentFiscal = true,
                    WeekBegins = "2025-06-10",
                    WeekEnds = "2025-06-14"
                }
            })
            {
                status = true,
                message = "Successfully fetched holiday info"
            };

            var processingInfo = new AccrualProcessingInfo
            {
                ProcessingDate = processingDate,
                IsHolidayPeriod = isHolidayData.data.Data.IsHoliday,
                NextBusinessDay = isHolidayData.data.Data.IsHoliday ?
                    DateOnly.Parse(isHolidayData.data.Data.NextBusinessDay) : null,
                AccrualDays = isHolidayData.data.Data.IsHoliday ?
                    (DateOnly.Parse(isHolidayData.data.Data.NextBusinessDay).DayNumber - processingDate.DayNumber) : 1,
                JobId = Guid.NewGuid()
            };

            // Get active securities query
            var activeBookingsQuery = await _securityBooking.GetAllQueryable(
                filter: booking =>
                    booking.ValueDate <= processingDate && // Only settled positions
                    booking.ProductType == ProductType.InterestBearing && // Only interest bearing
                    !booking.Deleted &&
                    booking.Position != 0 && // Has position
                    booking.MaturityDate > processingDate); // Not matured

            // Execute query and materialize results
            var activeBookings = await activeBookingsQuery.ToListAsync();

            _logger.LogInformation("Found {Count} active security bookings for processing",
                activeBookings.Count);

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

                    await ProcessSecurityBookingAccrual(booking, product, processingInfo, loginToken);
                }
                catch (Exception ex)
                {
                    processingInfo.ErrorCount++;
                    processingInfo.Errors.Add($"Error processing booking {booking.Id}: {ex.Message}");
                    _logger.LogError(ex, "Error processing accrual for booking {BookingId}", booking.Id);
                }
            }

            _logger.LogInformation(
                "Completed daily interest accrual processing for date: {ProcessingDate}. " +
                "Processed: {ProcessedCount}, Errors: {ErrorCount}",
                processingDate, processingInfo.ProcessedCount, processingInfo.ErrorCount);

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
            _logger.LogError(ex, "Error processing daily accruals for date {ProcessingDate}", processingDate);
            throw;
        }
    }

    private async Task ProcessSecurityBookingAccrual(
        SecurityBooking booking,
        Product product,
        AccrualProcessingInfo processingInfo,
        string loginToken)
    {
        try
        {
            ValidateBookingData(booking, product);

            var previousAccrual = await GetPreviousAccrual(booking.Id, processingInfo.ProcessingDate);

            var dailyAccrual = CalculateDailyAccrual(
                Math.Abs(booking.Position), // Use absolute position value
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

        // Daily Interest = (Position × Annual Coupon Rate) / Day Count Denominator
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

    private async Task<LoginResponse> SystemUserLogin()
    {
        LoginModel model = new()
        {
            Email = Environment.GetEnvironmentVariable(EnvNames.EodUser) ?? "admin@peerless.com",
            Password = Environment.GetEnvironmentVariable(EnvNames.EodPassword) ?? "Password@@1"
        };

        var baseUrl = Environment.GetEnvironmentVariable(EnvNames.AuthUrl) ??
                      "https://dev-retailcore-auth-api.sterling.ng";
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
        SecurityBooking booking,
        Product product,
        InterestAccrual accrual,
        AccrualProcessingInfo processingInfo,
        string loginToken)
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

            // Validate accrual amount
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
                    processingInfo.ProcessingDate,
                    null);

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
            throw; // Rethrow to mark the entire booking processing as failed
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
            // Validate required data
            if (journalResponse?.value == null)
            {
                throw new ValidationException("Journal response or transaction ID is null");
            }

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
                TradeDirection = null // Not applicable for accruals
            };

            // Validate critical fields
            if (string.IsNullOrEmpty(transaction.SecurityCode))
            {
                throw new ValidationException($"Security code is required for booking {booking.Id}");
            }

            if (transaction.AccruedInterest <= 0)
            {
                throw new ValidationException($"Invalid accrued interest amount for booking {booking.Id}");
            }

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
            throw; // Rethrow to rollback the entire posting
        }
    }

    private async Task SaveAccrualTransactionTemp(JournalPostModel journalPost, decimal Interest, DateOnly? startDate,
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
                acrrualTransaction.TransactionId = postResponse.value.transactionId;

            if (journalPost is not null)
            {
                acrrualTransaction.Narration = journalPost.reconciliationRemarks;
                if (startDate is not null)
                    acrrualTransaction.ValueDate = startDate.Value;
                else
                    acrrualTransaction.ValueDate = journalPost.valueDate;
            }
            else
            {
                acrrualTransaction.Narration = "No narration";
            }

            acrrualTransaction.Created_By = CreatedBy;
            acrrualTransaction.Approved_By = ApprovedBy;

            acrrualTransaction.DestinationCasaAccount = $"{CustomerAccount}";

            acrrualTransaction.IsJournalPosted = true;
            acrrualTransaction.IsCompleted = true;

            await _securityTransaction.AddAsync(acrrualTransaction);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, ex.Message ?? ex.InnerException?.Message);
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
        string token,
        DateOnly coreBankingDate, 
        DateOnly? startDateOnly)
    {
        var result = new JournalPostResponse();
        var error = "";
        
        if (string.IsNullOrEmpty(interestAccount))
        {
            error = "Interest account is null or empty";
            _logger.LogWarning(error);
            return new JournalPostResponse { hasError = true, IsSuccess = false, ErrorMessage = error };
        }

        if (string.IsNullOrEmpty(expenseAccount))
        {
            error = "Expense account is null or empty";
            _logger.LogError(error);
            return new JournalPostResponse { hasError = true, IsSuccess = false, ErrorMessage = error };
        }

        _logger.LogInformation("Starting daily interest posting for {Amount} {Currency}", 
            interest, currencyCode);

        var journalLedgerPost = new JournalPostModel
        {
            creditEntries = new List<Creditentry>
            {
                new()
                {
                    creditAmount = interest,
                    creditAccountNumber = interestAccount,
                    creditNarration = $"Daily interest accrual for {producttype}"
                }
            },
            debitEntries = new List<Debitentry>
            {
                new()
                {
                    debitAmount = interest,
                    debitAccountNumber = expenseAccount,
                    debitNarration = $"Daily interest accrual for {producttype}"
                }
            },
            currencyCode = currencyCode,
            reconciliationRemarks = $"Investment Daily interest of {days} days for {producttype}",
            transactionSubSource = TransactionSubSource.DEPOSITINTERESTACCRUAL,
            valueDate = coreBankingDate,
            transactionCategory = TransactionCategory.SI,
            ChannelId = "EOC_001"
        };

        if (string.IsNullOrEmpty(token))
        {
            _logger.LogWarning("Authentication token is empty");
        }

        try
        {
            result = await PostJournalDailyEOD(
                journalLedgerPost, 
                approved_By_BranchName, 
                created_By_Branch,
                currencyCode, 
                token, 
                coreBankingDate);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in PostToLedgerForDailyInterestAccural - PostJournalDailyEOD");
            return new JournalPostResponse { hasError = true, IsSuccess = false, ErrorMessage = ex.Message };
        }

        return result;
    }

    private async Task<JournalPostResponse> PostJournalDailyEOD(JournalPostModel model, string approved_By_BranchName,
        string created_By_Branch, string currencyCode, string token, DateOnly coreBankingDate)
    {
        model.valueDate = coreBankingDate;

        JournalDefaultsforEod(model, approved_By_BranchName, created_By_Branch, currencyCode, coreBankingDate);

        var jsonModel = JsonConvert.SerializeObject(model);
        if (string.IsNullOrEmpty(model.currencyCode))
        {
            _logger.LogWarning("{investmentProduct.ProductCode} does not have a currency code, {booking.InvestmentId}");
            return new JournalPostResponse
            { hasError = true, IsSuccess = false, ErrorMessage = $"does not have a currency code: {jsonModel}" };
        }

        var baseUrl = Environment.GetEnvironmentVariable(EnvNames.AccountingUrl);

        var url = $"{baseUrl}/postjournal/investment";

        JournalPostResponse result = default;

        if (result is null)
            return new JournalPostResponse
            { hasError = true, IsSuccess = false, ErrorMessage = $"Journal Posting Returned Null: {jsonModel}" };

        if (!result.IsSuccess && result.hasError)
            return new JournalPostResponse
            {
                ErrorMessage =
                    $"{result.ErrorMessage} {string.Join(",", result.errors?.Values.SelectMany(e => e).Select(er => er).ToArray())}",
                hasError = true,
                IsSuccess = false
            };
        return result;
    }

    private static void JournalDefaultsforEod(JournalPostModel model, string approved_By_BranchName,
        string created_By_Branch, string currencyCode, DateOnly coreBankingDate)
    {
        model.approvedBy = Environment.GetEnvironmentVariable(EnvNames.EodUser);
        model.postedBy = Environment.GetEnvironmentVariable(EnvNames.EodUser);
        model.InitiatedBy = Environment.GetEnvironmentVariable(EnvNames.EodUser);
        model.InitiatedByBranchCode =
            string.IsNullOrEmpty(created_By_Branch) ? Guid.Empty.ToString() : created_By_Branch;
        model.PostedByBranchCode = model.InitiatedByBranchCode;
        model.approvedBy = Environment.GetEnvironmentVariable(EnvNames.EodUser);
        if (!string.IsNullOrEmpty(approved_By_BranchName))
            model.ApprovedByBranchCode = approved_By_BranchName;
        else
            model.ApprovedByBranchCode = Guid.Empty.ToString();

        model.currencyCode = currencyCode;
        model.valueDate = coreBankingDate;

        model.approvedDate = new DateTime(DateTime.UtcNow.Date.Year, DateTime.UtcNow.Date.Month,
            DateTime.UtcNow.Date.Day, 2, 0, 0, DateTimeKind.Utc);
        model.postedDate = new DateTime(DateTime.UtcNow.Date.Year, DateTime.UtcNow.Date.Month, DateTime.UtcNow.Date.Day,
            2, 0, 0, DateTimeKind.Utc);
        model.InitiatedDate = new DateTime(DateTime.UtcNow.Date.Year, DateTime.UtcNow.Date.Month,
            DateTime.UtcNow.Date.Day, 2, 0, 0, DateTimeKind.Utc);
    }
}
