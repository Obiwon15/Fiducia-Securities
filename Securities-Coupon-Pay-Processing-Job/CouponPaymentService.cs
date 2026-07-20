using Microsoft.EntityFrameworkCore;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.EocLogFeature;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using RetailCore_Securities_Management.Service.Features.LoginFeature;
using RetailCore_Securities_Management.Service.Util;
using Securities.Functions.Domain;
using Securities.Functions.Features.Bonds;

namespace Securities_Coupon_Pay_Processing_Job;

public class CouponPaymentService : ICouponPaymentService
{
    private readonly IGenericRepository<CouponSchedule> _couponSchedule;
    private readonly IGenericRepository<SecurityBooking> _securityBookings;
    private readonly IGenericRepository<Product> _productRepository;
    private readonly IGenericRepository<SecurityTransaction> _securityTransactions;
    private readonly IGenericRepository<PortfolioCategory> _portfolioCategories;
    private readonly IGenericRepository<CouponPayment> _couponPayments;
    private readonly IHttpHelper _httpClient;
    private readonly ILogger<CouponPaymentService> _logger;
    private readonly IEocLogService _eocLogService;
    private readonly ILoginService _loginService;
    private readonly BondsCalculator _calculator;
    private readonly SecurityDbContext _dbContext;

    private const int MAX_RETRY_ATTEMPTS = 3;
    private const int RETRY_DELAY_MS = 1000;

    public CouponPaymentService(
        ILogger<CouponPaymentService> logger,
        IGenericRepository<CouponSchedule> couponSchedule,
        IGenericRepository<SecurityBooking> securityBookings,
        IGenericRepository<SecurityTransaction> securityTransactions,
        IGenericRepository<PortfolioCategory> portfolioCategories,
        IGenericRepository<CouponPayment> couponPayments,
        IHttpHelper httpClient,
        IGenericRepository<Product> productRepository,
        SecurityDbContext dbContext,
        ILoginService loginService,
        IEocLogService eocLogService)
    {
        _logger = logger;
        _calculator = new BondsCalculator();
        _couponSchedule = couponSchedule;
        _securityBookings = securityBookings;
        _securityTransactions = securityTransactions;
        _portfolioCategories = portfolioCategories;
        _couponPayments = couponPayments;
        _httpClient = httpClient;
        _productRepository = productRepository;
        _dbContext = dbContext;
        _loginService = loginService;
        _eocLogService = eocLogService;
    }

    public async Task<CouponPaymentSummary> ProcessCouponPayments(
        EocRequestModel model,
        CancellationToken cancellationToken = default)
    {
        var summary = new CouponPaymentSummary();
        var coreBankingDate = DateOnly.Parse(model.coreBankingDate);
        var jobId = model.eocRunId;
        const int batchSize = 2000;
        var batchNumber = 1;

        try
        {
            _logger.LogInformation(
                "Starting coupon payment processing - Date: {ProcessingDate}, JobId: {JobId}, RunName: {RunName}, Stage: {StageName} ({StageId}/{TotalStages}), Activity: {ActivityName} ({ActivityId}/{TotalActivities}), Module: {Module}, Branch: {BranchName} ({BranchCode}), SortCode: {SortCode}, IsRetry: {IsRetry}, EocId: {EocId}", coreBankingDate, model.eocRunId, model.eocRunName, model.stageName, model.stageId, model.totalNumberOfStages, model.activityName, model.activityId, model.totalNumberOfActivities, model.module, model.branchName, model.branchCode, model.sortCode, model.isRetry, model.id);
            var loginResponse = await _loginService.SystemUserLogin();

            // Add EOC log to indicate the process has started
            await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
            {
                RequestModel = model,
                ActivityStatus = ActivityStatus.Initiated.ToString(),
                LogMessage = $"EOC process for coupon payment has started on {coreBankingDate}",
                LogLevel = LogLevel.Information.ToString(),
                AuditLogToken = loginResponse?.access ?? "Null",
                ImpactedDatabaseTables = new List<string> { "CouponSchedule", "CouponPayment" },
                HasActivityRunEnded = false,
                TotalSuccessful = 0,
                TotalFailed = 0,
                IsSuccess = true,
                LogObjects = new List<LogObject>()
            });


            // Get base query for coupon schedules
            var baseQuery = await _couponSchedule.GetAllQueryable(
                x => x.CouponDate == coreBankingDate &&
                     x.ProcessingStatus != CouponProcessingStatus.Completed &&
                     x.ProcessingStatus != CouponProcessingStatus.Cancelled && // Boundary 2: skip schedules cancelled by Maturity Engine
                     x.RetryCount < MAX_RETRY_ATTEMPTS,
                null,
                x => x.SecurityBooking);

            // Get total count for progress tracking
            var totalSchedules = await baseQuery.CountAsync(cancellationToken);
            _logger.LogInformation(
                "Found total {Count} coupon schedules for processing - JobId: {JobId}, Branch: {BranchName} ({BranchCode}), Date: {ProcessingDate}",
                totalSchedules, model.eocRunId, model.branchName, model.branchCode, coreBankingDate);
            if (!baseQuery.Any())
            {
                throw new InvalidOperationException("No coupon schedules found for processing on the specified date. Coupon payment processing cannot continue.");
            }

            var processedCount = 0;
            bool hasMoreRecords;

            do
            {
                var batchStart = DateTime.UtcNow;
                var batchErrors = new List<string>();

                // Get next batch of schedules
                var dueCoupons = await baseQuery
                    .Skip((batchNumber - 1) * batchSize)
                    .Take(batchSize)
                    .ToListAsync(cancellationToken);

                hasMoreRecords = dueCoupons.Count == batchSize;

                _logger.LogInformation(
                    "Processing batch {BatchNumber} with {Count} schedules - JobId: {JobId}, Branch: {BranchName} ({BranchCode}), Stage: {StageName}, Activity: {ActivityName}, Date: {ProcessingDate}", batchNumber, dueCoupons.Count, model.eocRunId, model.branchName, model.branchCode, model.stageName, model.activityName, coreBankingDate);

                foreach (var couponSchedule in dueCoupons)
                {
                    await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
                    try
                    {
                        // Mark schedule as processing
                        couponSchedule.ProcessingStatus = CouponProcessingStatus.Processing;
                        await _couponSchedule.UpdateAsync(couponSchedule);
                        await transaction.CommitAsync(cancellationToken);

                        // Get and process positions
                        var (success, error) = await ProcessScheduleWithPositions(
                            couponSchedule,
                            coreBankingDate,
                            loginResponse,
                            summary,
                            model,
                            cancellationToken);

                        // Start new transaction for status update
                        await using var updateTransaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
                        try
                        {
                            // Update schedule status based on processing results
                            if (success)
                            {
                                couponSchedule.ProcessingStatus = CouponProcessingStatus.Completed;
                                couponSchedule.IsProcessed = true;
                                couponSchedule.ProcessedDate = coreBankingDate;
                            }
                            else
                            {
                                couponSchedule.ProcessingStatus = CouponProcessingStatus.Failed;
                                couponSchedule.ErrorMessage = error;
                                couponSchedule.RetryCount++;
                                batchErrors.Add($"Schedule {couponSchedule.Id}: {error}");
                            }

                            await _couponSchedule.UpdateAsync(couponSchedule);
                            await updateTransaction.CommitAsync(cancellationToken);
                            processedCount++;
                        }
                        catch (Exception ex)
                        {
                            await updateTransaction.RollbackAsync(cancellationToken);
                            var errorMsg = $"Failed to update schedule status: {ex.Message}";
                            LogError(summary, errorMsg);
                            batchErrors.Add($"Schedule {couponSchedule.Id}: {errorMsg}");

                            await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                            {
                                RequestModel = model,
                                ActivityStatus = ActivityStatus.Failed.ToString(),
                                LogMessage = errorMsg,
                                LogLevel = LogLevel.Error.ToString(),
                                AuditLogToken = "Null",
                                ImpactedDatabaseTables = ["CouponSchedule"],
                                HasActivityRunEnded = false,
                                TotalSuccessful = 0,
                                TotalFailed = 0,
                                IsSuccess = false,
                                LogObjects = [],
                            });
                        }
                    }
                    catch (Exception ex)
                    {
                        await transaction.RollbackAsync(cancellationToken);
                        var errorMsg = $"Error processing coupon schedule {couponSchedule.Id}: {ex.Message}";
                        LogError(summary, errorMsg);
                        batchErrors.Add(errorMsg);

                        // Update schedule status in new transaction
                        await using var errorTransaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
                        try
                        {
                            couponSchedule.ProcessingStatus = CouponProcessingStatus.Failed;
                            couponSchedule.ErrorMessage = ex.Message;
                            couponSchedule.RetryCount++;
                            await _couponSchedule.UpdateAsync(couponSchedule);
                            await errorTransaction.CommitAsync(cancellationToken);
                        }
                        catch (Exception updateEx)
                        {
                            await errorTransaction.RollbackAsync(cancellationToken);
                            var updateErrorMsg = $"Failed to update error status: {updateEx.Message}";
                            LogError(summary, updateErrorMsg);
                            batchErrors.Add($"Schedule {couponSchedule.Id}: {updateErrorMsg}");

                            await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                            {
                                RequestModel = model,
                                ActivityStatus = ActivityStatus.Failed.ToString(),
                                LogMessage = updateErrorMsg,
                                LogLevel = LogLevel.Error.ToString(),
                                AuditLogToken = "Null",
                                ImpactedDatabaseTables = ["CouponSchedule"],
                                HasActivityRunEnded = false,
                                TotalSuccessful = 0,
                                TotalFailed = 0,
                                IsSuccess = false,
                                LogObjects = [],
                            });
                        }
                    }
                }

                var batchDuration = DateTime.UtcNow - batchStart;
                _logger.LogInformation(
                    "Completed batch {BatchNumber} - Processed: {ProcessedInBatch}, Errors: {ErrorCount}, Duration: {Duration:g}, Progress: {Progress}%, JobId: {JobId}, Branch: {BranchName} ({BranchCode}), Stage: {StageName}, Activity: {ActivityName}, Date: {ProcessingDate}", batchNumber, dueCoupons.Count, batchErrors.Count, batchDuration, Math.Round((double)processedCount / totalSchedules * 100, 1), model.eocRunId, model.branchName, model.branchCode, model.stageName, model.activityName, coreBankingDate);

                if (batchErrors.Any())
                {
                    _logger.LogWarning(
                        "Batch {BatchNumber} completed with {ErrorCount} errors - JobId: {JobId}, Branch: {BranchName} ({BranchCode}), Stage: {StageName}, Activity: {ActivityName}, Date: {ProcessingDate} Errors:\n{Errors}", batchNumber, batchErrors.Count, model.eocRunId, model.branchName, model.branchCode, model.stageName, model.activityName, coreBankingDate, string.Join("\n", batchErrors));
                }

                batchNumber++;

            } while (hasMoreRecords && !cancellationToken.IsCancellationRequested);

            _logger.LogInformation(
                "Completed coupon payment processing - Date: {ProcessingDate}, JobId: {JobId}, RunName: {RunName}, Stage: {StageName} ({StageId}/{TotalStages}), Activity: {ActivityName} ({ActivityId}/{TotalActivities}), Module: {Module}, Branch: {BranchName} ({BranchCode}), SortCode: {SortCode}, IsRetry: {IsRetry}, EocId: {EocId}, Total Batches: {BatchCount}, Processed: {ProcessedCount}, CustomerPayments: {CustomerPayments}, ProprietaryIncome: {ProprietaryIncome}, Errors: {ErrorCount}", coreBankingDate, model.eocRunId, model.eocRunName, model.stageName, model.stageId, model.totalNumberOfStages, model.activityName, model.activityId, model.totalNumberOfActivities, model.module, model.branchName, model.branchCode, model.sortCode, model.isRetry, model.id, batchNumber - 1, summary.ProcessedPaymentsCount, summary.TotalCustomerPayments, summary.TotalProprietaryIncome, summary.ErrorCount);
        }
        catch (Exception ex)
        {
            LogError(summary, $"Fatal error in coupon payment processing: {ex.Message}");
            _logger.LogError(ex, "Fatal error in coupon payment processing - JobId: {JobId}, RunName: {RunName}, Stage: {StageName} ({StageId}), Activity: {ActivityName} ({ActivityId}), Module: {Module}, Branch: {BranchName} ({BranchCode}), Date: {ProcessingDate}, EocId: {EocId}", model.eocRunId, model.eocRunName, model.stageName, model.stageId, model.activityName, model.activityId, model.module, model.branchName, model.branchCode, coreBankingDate, model.id);

            await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
            {
                RequestModel = model,
                ActivityStatus = ActivityStatus.Failed.ToString(),
                LogMessage = $"Fatal error in coupon payment processing: {ex.Message}",
                LogLevel = LogLevel.Error.ToString(),
                AuditLogToken = "Null",
                ImpactedDatabaseTables = ["CouponSchedule", "CouponPayment", "SecurityTransaction"],
                HasActivityRunEnded = true,
                TotalSuccessful = summary.ProcessedPaymentsCount,
                TotalFailed = summary.ErrorCount + 1,
                IsSuccess = false,
                LogObjects = []
            });
            throw;
        }

        // After the do-while loop
        if (summary.ProcessedPaymentsCount > 0)
        {
            await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
            {
                RequestModel = model,
                ActivityStatus = ActivityStatus.Successful.ToString(), // Use Successful for completion
                LogMessage = $"Completed processing {summary.ProcessedPaymentsCount} coupon payments. Customer Payments: {summary.TotalCustomerPayments:N2}, Proprietary Income: {summary.TotalProprietaryIncome:N2}",
                LogLevel = LogLevel.Information.ToString(),
                AuditLogToken = "Null",
                ImpactedDatabaseTables = ["CouponSchedule", "CouponPayment", "SecurityTransaction"],
                HasActivityRunEnded = true,
                TotalSuccessful = summary.ProcessedPaymentsCount,
                TotalFailed = summary.ErrorCount,
                IsSuccess = summary.ErrorCount == 0,
                LogObjects = []
            });
        }

        return summary;
    }

    public async Task<decimal> ProcessFinalCouponForBooking(Guid bookingId, DateOnly maturityDate, EocRequestModel model)
    {
        // Idempotency guard: if a CouponPayment SecurityTransaction already exists for this
        // booking on the maturity date (IsJournalPosted = true), the final coupon was already
        // settled — return zero so the caller does not double-count or re-post the journal.
        if (await HasExistingPayment(bookingId, maturityDate))
            return 0m;

        var booking = await _securityBookings.GetByIdAsync(bookingId);
        if (booking == null)
            throw new Exception($"Booking {bookingId} not found for final coupon processing");

        var schedule = await _couponSchedule.GetBy(s =>
            s.SecurityCode == booking.SecurityCode &&
            s.CouponDate == maturityDate &&
            s.ProcessingStatus != CouponProcessingStatus.Completed &&
            s.ProcessingStatus != CouponProcessingStatus.Cancelled);

        if (schedule == null)
            return 0m;

        // Transaction scope: the GL journal post, CouponPayment insert, and schedule status
        // update must all succeed or all roll back together. A partial commit here would leave
        // the schedule marked Completed without a corresponding payment record, or vice versa,
        // causing reconciliation failures on re-run.
        await using var tx = await _dbContext.Database.BeginTransactionAsync();
        try
        {
            var loginResponse = await _loginService.SystemUserLogin();

            // Use AccruedInterest set by the Interest Engine rather than recalculating.
            // The Interest Engine is the authoritative source for the coupon amount at maturity;
            // recalculating here would risk a mismatch against what was already accrued in the GL.
            var couponAmount = booking.AccruedInterest > 0
                ? booking.AccruedInterest
                : CalculateCouponAmount(
                    booking.FaceValue,
                    schedule.CouponRate,
                    GetDaysInPeriod((SecurityPurchaseIntervals)schedule.CouponFrequency),
                    GetDayCountDenominator(schedule.DayCountBasis, maturityDate));

            var product = await _productRepository.GetByIdAsync(booking.ProductId)
                ?? throw new Exception($"Product not found for booking {bookingId}");
            var portfolioCategory = await GetPortfolioCategory(booking, schedule, product);
            var transactionRef = GenerateTransactionReference(booking.SecurityCode, maturityDate);

            var payment = new CouponPayment
            {
                Id = Guid.NewGuid(),
                SecurityCode = booking.SecurityCode,
                PaymentDate = maturityDate,
                FaceValueHeld = booking.FaceValue,
                CouponRate = schedule.CouponRate,
                CouponAmount = couponAmount,
                TransactionReference = transactionRef,
                ProcessingDateTime = DateTime.UtcNow,
                Currency = booking.Currency,
                IsProcessed = true,
                ProcessingStatus = "Processed",
                PortfolioType = booking.Portfolio_Type_Category,
            };

            var journalModel = new JournalPostModel
            {
                requestId = transactionRef,
                currencyCode = booking.Currency,
                reconciliationRemarks = $"Final coupon at maturity for {booking.SecurityCode}",
                transactionCategory = TransactionCategory.SI,
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                valueDate = maturityDate,
                ChannelId = "EOC_001"
            };
            AddCouponPaymentJournalEntries(journalModel, payment, booking, portfolioCategory);
            SetJournalDefaults(journalModel, booking);

            var baseUrl = Environment.GetEnvironmentVariable(EnvNames.journalPostingUrl);
            var journalResult = await _httpClient.PostDatawithkey<JournalPostResponse>(
                journalModel, $"{baseUrl}/postjournal", loginResponse.access, EnvNames.ServiceKey, true);

            if (!journalResult.status || journalResult.data == null || !journalResult.data.IsSuccess)
                throw new Exception($"Final coupon journal failed for booking {bookingId}: {journalResult.message ?? journalResult.data?.ErrorMessage}");

            await _couponPayments.AddAsync(payment);

            schedule.ProcessingStatus = CouponProcessingStatus.Completed;
            schedule.IsProcessed = true;
            schedule.ProcessedDate = maturityDate;
            await _couponSchedule.UpdateAsync(schedule);

            await tx.CommitAsync();
            return couponAmount;
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    private async Task<bool> HasExistingPayment(Guid bookingId, DateOnly processingDate)
    {
        return await _securityTransactions.GetBy(t =>
            t.SecurityBookingId == bookingId &&
            t.ValueDate == processingDate &&
            t.TransactionType == BookingTransactionType.CouponPayment &&
            t.IsJournalPosted) != null;
    }

    private async Task<CouponPayment> ProcessSingleCouponPayment(
        SecurityBooking booking,
        CouponSchedule coupon,
        DateOnly processingDate,
        EocRequestModel model,
        LoginResponse loginToken)
    {
        var product = await _productRepository.GetByIdAsync(booking.ProductId);
        if (product == null)
        {
            _logger.LogError("Product not found for booking {BookingId}", booking.Id);
            throw new Exception($"Product not found for booking {booking.Id}");
        }
        var transactionId = GenerateTransactionReference(booking.SecurityCode, processingDate);
        var portfolioCategory = await GetPortfolioCategory(booking, coupon, product);

        // Calculate coupon amount
        var couponAmount = CalculateCouponAmount(
            booking.FaceValue,
            coupon.CouponRate,
            GetDaysInPeriod(coupon.CouponFrequency),
            GetDayCountDenominator(coupon.DayCountBasis, processingDate));

        var payment = new CouponPayment
        {
            Id = Guid.NewGuid(),
            SecurityCode = booking.SecurityCode,
            PaymentDate = processingDate,
            FaceValueHeld = booking.FaceValue,
            CouponRate = coupon.CouponRate,
            CouponAmount = couponAmount,
            //BeneficiaryAccountId = booking.SubAccountId.Value,
            TransactionReference = transactionId,
            ProcessingDateTime = DateTime.UtcNow,
            Currency = booking.Currency,
            IsProcessed = true,
            ProcessingStatus = "Processed",
            PortfolioType = booking.Portfolio_Type_Category,
        };

        // Post to GL
        var journalResponse = await PostToLedger(
            payment,
            booking,
            portfolioCategory,
            loginToken,
            processingDate,
            model // Pass model for logging
        );

        if (!journalResponse.IsSuccess)
        {
            throw new Exception($"Failed to post journal: {journalResponse.ErrorMessage}");
        }

        // Record transaction
        await SaveCouponTransaction(
            booking,
            payment,
            journalResponse,
            portfolioCategory);

        // Update booking's interest
        booking.AccruedInterest = 0; // Reset accrued interest after coupon payment
        await _securityBookings.UpdateAsync(booking);
      
        var logmessage = $"Successfully processed coupon payment for {booking.SecurityCode} with amount {payment.CouponAmount:N2} {booking.Currency}";

        await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
        {
            RequestModel = model,
            ActivityStatus = ActivityStatus.Successful.ToString(),
            LogMessage = logmessage,
            LogLevel = LogLevel.Information.ToString(),
            AuditLogToken = "Null",
            ImpactedDatabaseTables = ["CouponPayment", "SecurityTransaction"],
            HasActivityRunEnded = false,
            TotalSuccessful = 1,
            TotalFailed = 0,
            IsSuccess = true,
            LogObjects =
            [
                new LogObject
                    {
                        accountNumber =  portfolioCategory.CouponRecievableAccount,
                        amountToAccrue = payment.CouponAmount,
                    }
            ]
        });
        return payment;
    }

    private async Task<PortfolioCategory> GetPortfolioCategory(SecurityBooking booking, CouponSchedule coupon, Product product)
    {
        var portfolioCategory = await _portfolioCategories.GetBy(p =>
            p.Category == booking.Portfolio_Type_Category &&
            p.Sub_Category == product.InterestBearingInstrumentType &&
            !p.Deleted);

        if (portfolioCategory == null)
            throw new Exception($"Portfolio category not found for {booking.Portfolio_Type_Category}");

        return portfolioCategory;
    }

    private decimal CalculateCouponAmount(
        decimal faceValue,
        decimal couponRate,
        int daysInPeriod,
        decimal dayCountDenominator)
    {
        return Math.Round(
            faceValue * (couponRate / 100m) * daysInPeriod / dayCountDenominator,
            2);
    }

    private async Task<JournalPostResponse> PostToLedger(
        CouponPayment payment,
        SecurityBooking booking,
        PortfolioCategory portfolioCategory,
        LoginResponse token,
        DateOnly processingDate,
        EocRequestModel model) // Added model for logging
    {
        var transactionId = payment.TransactionReference;
        var retryCount = 0;
        (bool status, string message, JournalPostResponse data) result;

        // Create base journal model
        var journalModel = new JournalPostModel
        {
            requestId = transactionId,
            currencyCode = booking.Currency ?? "NG",//TODO: Remove before prod , just for test
            reconciliationRemarks = $"Coupon payment for {booking.SecurityCode} - {booking.Portfolio_Type_Category}",
            transactionCategory = TransactionCategory.SI,
            // Use PURCHASEOFSECURITIES as fallback if COUPONPAYMENT does not exist
            transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
            valueDate = processingDate,
            ChannelId = "EOC_001"
        };

        AddCouponPaymentJournalEntries(journalModel, payment, booking, portfolioCategory);

        SetJournalDefaults(journalModel, booking);

        do
        {
            if (retryCount > 0)
            {
                await Task.Delay(RETRY_DELAY_MS * retryCount);
                _logger.LogInformation("Retry attempt {RetryCount} for booking {BookingId}, TransactionId: {TransactionId}",
                    retryCount, booking.Id, transactionId);
            }

            var baseUrl = Environment.GetEnvironmentVariable(EnvNames.journalPostingUrl);
            var url = $"{baseUrl}/postjournal";

            _logger.LogInformation(
                "Posting coupon payment journal - Booking: {BookingId}, Amount: {Amount}, TransactionId: {TransactionId}",
                booking.Id, payment.CouponAmount, transactionId);

            result = await _httpClient.PostDatawithkey<JournalPostResponse>(
                journalModel,
                url,
                token.access,
                EnvNames.ServiceKey,
                true);

            if (!result.status && result.message?.Contains("ERROR401", StringComparison.OrdinalIgnoreCase) == true)
            {
                _logger.LogWarning("Token expired, attempting to refresh - TransactionId: {TransactionId}", transactionId);
                token = await _loginService.SystemUserLogin();
                continue;
            }

            retryCount++;

        } while (!result.status && retryCount < MAX_RETRY_ATTEMPTS);

        if (!result.status || result.data == null || !result.data.IsSuccess)
        {
            var errorMessage = result.message ?? result.data?.ErrorMessage ?? "Unknown error";
            _logger.LogError(
                "Journal posting failed after {RetryCount} attempts - Booking: {BookingId}, Error: {Error}, TransactionId: {TransactionId}",
                retryCount, booking.Id, errorMessage, transactionId);

            await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
            {
                RequestModel = model,
                ActivityStatus = ActivityStatus.Failed.ToString(),
                LogMessage = $"Journal posting failed for booking {booking.Id} after {retryCount} attempts: {errorMessage}",
                LogLevel = LogLevel.Error.ToString(),
                AuditLogToken = "Null",
                ImpactedDatabaseTables = ["SecurityTransaction"],
                HasActivityRunEnded = false,
                TotalSuccessful = 0,
                TotalFailed = 1,
                IsSuccess = false,
                LogObjects =
                [
                    new LogObject
                    {
                        accountNumber = booking.SecurityCode,
                        amountToAccrue = payment.CouponAmount,
                        reasonForFailure = errorMessage
                    }
                ]
            });
        }

        return result.data;
    }

    private static void AddCouponPaymentJournalEntries(
        JournalPostModel journal,
        CouponPayment payment,
        SecurityBooking booking,
        PortfolioCategory portfolioCategory)
    {
        // Coupon settlement entry:
        //   Dr Settlement Account (CBN_NostroAccount) — cash received from issuer
        //   Cr Coupon Receivable  (CouponRecievableAccount) — clear the receivable built up by Interest Engine
        journal.AddDebitEntry(new()
        {
            debitAmount = payment.CouponAmount,
            debitAccountNumber = portfolioCategory.CBN_NostroAccount,
            debitNarration = $"Coupon received for {booking.SecurityCode} - {payment.TransactionReference}"
        });

        journal.AddCreditEntry(new()
        {
            creditAmount = payment.CouponAmount,
            creditAccountNumber = portfolioCategory.CouponRecievableAccount,
            creditNarration = $"Clear coupon receivable for {booking.SecurityCode} - {payment.TransactionReference}"
        });
    }

    private static void SetJournalDefaults(JournalPostModel journal, SecurityBooking booking)
    {
        journal.approvedBy = Environment.GetEnvironmentVariable(EnvNames.EodUser);
        journal.postedBy = Environment.GetEnvironmentVariable(EnvNames.EodUser);
        journal.InitiatedBy = Environment.GetEnvironmentVariable(EnvNames.EodUser);

        journal.InitiatedByBranchCode = booking.Created_By_Branch ?? Guid.Empty.ToString();
        journal.PostedByBranchCode = journal.InitiatedByBranchCode;
        journal.ApprovedByBranchCode = booking.Approved_By_BranchName ?? Guid.Empty.ToString();

        var processingTime = DateTime.UtcNow.Date.Add(new TimeSpan(2, 0, 0));
        journal.approvedDate = processingTime;
        journal.postedDate = processingTime;
        journal.InitiatedDate = processingTime;
    }

    private async Task SaveCouponTransaction(
        SecurityBooking booking,
        CouponPayment payment,
        JournalPostResponse journalResponse,
        PortfolioCategory portfolioCategory)
    {
        var transaction = new SecurityTransaction
        {
            Id = Guid.NewGuid(),
            SecurityBookingId = booking.Id,
            SecurityCode = booking.SecurityCode,
            SecurityName = booking.SecurityName,
            BookingTransactionType = BookingTransactionType.CouponPayment,
            TransactionType = BookingTransactionType.CouponPayment,
            CustomerTransactionType = BookingTransactionType.CouponPayment,
            AccruedInterest = payment.CouponAmount,
            CouponRate = payment.CouponRate,
            ValueDate = payment.PaymentDate,
            TradeDate = payment.PaymentDate,
            Currency = booking.Currency,
            JournalPostingReference = journalResponse.value.transactionId,
            TransactionId = payment.TransactionReference,
            IsJournalPosted = true,
            IsCompleted = true,
            CustomerPortfolioId = booking.CustomerPortfolioId?.ToString(),
            SubAccountId = booking.SubAccountId?.ToString(),
            FaceValue = booking.FaceValue,
            Price = booking.Price,
            Consideration = payment.CouponAmount,
            DirtyPrice = booking.DirtyPrice,
            Position = booking.Position,
            DestinationCasaAccount = portfolioCategory.CouponRecievableAccount,
            Created_By = Environment.GetEnvironmentVariable(EnvNames.EodUser),
            Approved_By = Environment.GetEnvironmentVariable(EnvNames.EodUser),
            Created_By_Branch = booking.Created_By_Branch,
            Approved_By_BranchName = booking.Approved_By_BranchName,
            BuyPrice = booking.BuyPrice ?? booking.Price, // Use BuyPrice if available, fallback to Price
            SellPrice = null, // Not applicable for coupon payments
                              // Additional Fields
            Discount_Premium = booking.Discount_Premium,
            Mtm_Adjustment_Amount = booking?.Mtm_Adjustment_Amount ?? 0,
            Commission = 0, // No commission for accruals
            TradeDirection = null, // Not applicable for accruals,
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
        transaction.SetSettlementNarration();
        await _securityTransactions.AddAsync(transaction);
    }

    private void LogError(CouponPaymentSummary summary, string error)
    {
        summary.ErrorCount++;
        summary.ProcessingErrors.Add(error);
        _logger.LogError(error);
    }

    private string GenerateTransactionReference(string securityCode, DateOnly processingDate)
    {
        return $"CPN_{securityCode}_{processingDate:yyyyMMdd}_{Guid.NewGuid().ToString("N").Substring(0, 8)}";
    }

    private static int GetDaysInPeriod(SecurityPurchaseIntervals couponFrequency) => couponFrequency switch
    {
        SecurityPurchaseIntervals.Annually => 365, // Annual
        SecurityPurchaseIntervals.SemiAnnually => 180, // Semi-annual
        SecurityPurchaseIntervals.Quaterly => 90,  // Quarterly
        SecurityPurchaseIntervals.Monthly => 30, // Monthly
        _ => throw new ArgumentException($"Unsupported coupon frequency: {couponFrequency}")
    };

    private static decimal GetDayCountDenominator(CountBasis dayCountBasis, DateOnly processingDate) => dayCountBasis switch
    {
        CountBasis.Actual_Actual => DateTime.IsLeapYear(processingDate.Year) ? 366m : 365m,
        CountBasis.Actual_360 => 360m,
        CountBasis.Actual_365 => 365m,
        CountBasis.Thirty_360 => 360m,
        _ => throw new ArgumentException($"Unsupported day count basis: {dayCountBasis}")
    };

    private async Task<(bool success, string? error)> ProcessScheduleWithPositions(
        CouponSchedule schedule,
        DateOnly processingDate,
        LoginResponse loginToken,
        CouponPaymentSummary summary,
        EocRequestModel model,
        CancellationToken cancellationToken)
    {
        var successCount = 0;
        var failureCount = 0;
        var errors = new List<string>();
        decimal totalProcessedAmount = 0;

        // Get settled positions for this security
        var positionsQuery = await _securityBookings.GetAllQueryable(
            booking =>
                booking.SecurityCode == schedule.SecurityCode &&
                booking.ValueDate <= processingDate &&
                !booking.Deleted &&
                booking.Position > 0 &&
                // Boundary 1: strict greater-than intentionally excludes positions maturing today.
                // The Maturity Engine owns the final coupon for maturing instruments.
                booking.MaturityDate > processingDate);

        var positions = await positionsQuery.ToListAsync(cancellationToken);

        if (!positions.Any())
        {
            return (true, null); // No positions to process is considered success
        }

        foreach (var position in positions)
        {
            await using var positionTransaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
            try
            {
                // Check for duplicate payment
                if (await HasExistingPayment(position.Id, processingDate))
                {
                    successCount++; // Count as success since already processed
                    continue;
                }

                var payment = await ProcessSingleCouponPayment(
                    position,
                    schedule,
                    processingDate,
                    model,
                    loginToken);

                if (payment != null)
                {
                    await _couponPayments.AddAsync(payment);

                    if (position.BookingType == BookingType.Customer)
                        summary.TotalCustomerPayments += payment.CouponAmount;
                    else
                        summary.TotalProprietaryIncome += payment.CouponAmount;

                    totalProcessedAmount += payment.CouponAmount;
                    successCount++;
                    summary.ProcessedPaymentsCount++;

                    await positionTransaction.CommitAsync(cancellationToken);
                }
            }
            catch (Exception ex)
            {
                await positionTransaction.RollbackAsync(cancellationToken);
                failureCount++;
                errors.Add($"Error processing position {position.Id}: {ex.Message}");
                LogError(summary, errors.Last());

                await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                {
                    RequestModel = model,
                    ActivityStatus = ActivityStatus.Failed.ToString(),
                    LogMessage = $"Failed to process position for {position.SecurityCode}: {ex.Message}",
                    LogLevel = LogLevel.Error.ToString(),
                    AuditLogToken = "Null",
                    ImpactedDatabaseTables = ["CouponPayment", "SecurityTransaction"],
                    HasActivityRunEnded = false,
                    TotalSuccessful = successCount,
                    TotalFailed = failureCount,
                    IsSuccess = false,
                    LogObjects =
                    [
                        new LogObject
                        {
                            accountNumber = position.SecurityCode,
                            amountToAccrue = 0,
                            reasonForFailure = ex.Message
                        }
                    ]
                });
                // ...existing code...
            }
        }

        // Update schedule with processing results
        schedule.SuccessfulPayments = successCount;
        schedule.FailedPayments = failureCount;
        schedule.ProcessedAmount = totalProcessedAmount;

        if (failureCount == 0)
            return (true, null);

        if (successCount == 0)
            return (false, string.Join(Environment.NewLine, errors));

        return (true, $"Partially processed. Successes: {successCount}, Failures: {failureCount}");
    }

    private CouponPayment CreateFailedPaymentRecord(
        SecurityBooking booking,
        CouponSchedule schedule,
        DateOnly processingDate,
        string errorMessage)
    {
        return new CouponPayment
        {
            Id = Guid.NewGuid(),
            SecurityCode = booking.SecurityCode,
            PaymentDate = processingDate,
            FaceValueHeld = booking.FaceValue,
            CouponRate = schedule.CouponRate,
            CouponAmount = CalculateCouponAmount(
                booking.FaceValue,
                schedule.CouponRate,
                GetDaysInPeriod(schedule.CouponFrequency),
                GetDayCountDenominator(schedule.DayCountBasis, processingDate)),
            TransactionReference = GenerateTransactionReference(booking.SecurityCode, processingDate),
            ProcessingDateTime = DateTime.UtcNow,
            Currency = booking.Currency,
            IsProcessed = false,
            ProcessingStatus = "Failed",
            ErrorMessage = errorMessage,
            PortfolioType = booking.Portfolio_Type_Category,
            ProcessedBy = Environment.GetEnvironmentVariable(EnvNames.EodUser)
        };
    }
}