using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.EocLogFeature;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using RetailCore_Securities_Management.Service.Features.LoginFeature;
using RetailCore_Securities_Management.Service.Util;
using Securities.Functions.Features.Discounts;
using System.ComponentModel.DataAnnotations;
using System.Data;

namespace Securities_Revaluation_Job.Services
{
    public class MarkToMarketProcessor : IMarkToMarketProcessor
    {
        private readonly ILogger<MarkToMarketProcessor> _logger;
        private readonly IGenericRepository<MarkToMarketInstrument> _instrumentRepo;
        private readonly IGenericRepository<MarketDataSnapshot> _snapshotRepo;
        private readonly IGenericRepository<SecurityBooking> _bookingRepo;
        private readonly IGenericRepository<Product> _productRepo;
        private readonly IGenericRepository<PortfolioCategory> _portfolioCategoryRepo;
        private readonly IJournalPostService _journalPostService;
        private readonly IEocLogService _eocLogService;
        private readonly ILoginService _loginService;
        private readonly IHttpHelper _httpHelper;

        public MarkToMarketProcessor(ILogger<MarkToMarketProcessor> logger, IGenericRepository<MarkToMarketInstrument> repo, IGenericRepository<MarketDataSnapshot> snapshotRepo,
            IGenericRepository<SecurityBooking> bookingRepo, IGenericRepository<Product> productRepo, IGenericRepository<PortfolioCategory> portfolioCategoryRepo,
            IJournalPostService journalPostService, IEocLogService eocLogService, ILoginService loginService, IHttpHelper httpHelper)
        {
            _logger = logger;
            _instrumentRepo = repo;
            _snapshotRepo = snapshotRepo;
            _bookingRepo = bookingRepo;
            _productRepo = productRepo;
            _portfolioCategoryRepo = portfolioCategoryRepo;
            _journalPostService = journalPostService;
            _eocLogService = eocLogService;
            _loginService = loginService;
            _httpHelper = httpHelper;
        }

        public async Task ProcessAsync(EocRequestModel model)
        {
            _logger.LogInformation(
                "Mark-to-Market Processing started - RunId: {RunId}, Stage: {Stage}/{TotalStages}, Activity: {Activity}/{TotalActivities}, Date: {Date}",
                model.eocRunId,
                model.stageName,
                model.totalNumberOfStages,
                model.activityName,
                model.totalNumberOfActivities,
                model.coreBankingDate);

            // EOC audit log for process start
            await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
            {
                RequestModel = model,
                ActivityStatus = "Initiated",
                LogMessage = $"Mark-to-Market EOC process has started for date {model.coreBankingDate}",
                LogLevel = LogLevel.Information.ToString(),
                AuditLogToken = "Null",
                ImpactedDatabaseTables = new List<string> { "MarkToMarketInstrument", "MarketDataSnapshot" },
                HasActivityRunEnded = false,
                TotalSuccessful = 0,
                TotalFailed = 0,
                IsSuccess = true,
                LogObjects = new List<LogObject>()
            });

            try
            {
                var instruments = await _instrumentRepo.GetAsync(x =>
                    x.IsActive &&
                    ((x.NewPrice != null && x.NewPrice != x.PreviousPrice) ||
                    (x.NewYield != null && x.NewYield != x.PreviousYield))
                );

                if (!instruments.Any())
                {
                    _logger.LogInformation(
                        "No instruments found requiring revaluation - RunId: {RunId}, Branch: {Branch}, Date: {Date}",
                        model.eocRunId, model.branchName, model.coreBankingDate);
                    // EOC log for no record found
                    await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                    {
                        RequestModel = model,
                        ActivityStatus = "NoRecord",
                        LogMessage = "No instruments found requiring revaluation.",
                        LogLevel = LogLevel.Information.ToString(),
                        AuditLogToken = "Null",
                        ImpactedDatabaseTables = new List<string> { "MarkToMarketInstrument" },
                        HasActivityRunEnded = true,
                        TotalSuccessful = 0,
                        TotalFailed = 0,
                        IsSuccess = true,
                        LogObjects = new List<LogObject>()
                    });
                    return;
                }

                var instrumentIds = instruments.Select(x => x.Id).ToList();
                var existingSnapshots = await _snapshotRepo.GetAsync(s =>
                    instrumentIds.Contains(s.InstrumentId)
                );

                var snapshotsToInsert = new List<MarketDataSnapshot>();
                var snapshotsToUpdate = new List<MarketDataSnapshot>();

                foreach (var instrument in instruments)
                {
                    var snapshot = existingSnapshots.FirstOrDefault(s => s.InstrumentId == instrument.Id);

                    if (snapshot != null)
                    {
                        snapshot.LatestPrice = instrument.NewPrice;
                        snapshot.Yield = instrument.NewYield;
                        snapshot.IsValidated = true;
                        snapshot.ReadyForEodProcessing = false;
                        snapshot.Status = MarketDataSnapshot.ProcessedStatus;
                        snapshot.CreatedAt = DateTime.UtcNow;

                        snapshotsToUpdate.Add(snapshot);
                        _logger.LogInformation(
                            "Updated price snapshot - Instrument: {Instrument}, NewPrice: {Price}, NewYield: {Yield}, RunId: {RunId}",
                            instrument.InstrumentName,
                            instrument.NewPrice,
                            instrument.NewYield,
                            model.eocRunId);
                    }
                    else
                    {
                        snapshotsToInsert.Add(new MarketDataSnapshot
                        {
                            InstrumentId = instrument.Id,
                            InstrumentName = instrument.InstrumentName,
                            EffectiveDate = DateOnly.FromDateTime(DateTime.UtcNow),
                            LatestPrice = instrument.NewPrice,
                            Yield = instrument.NewYield,
                            ReadyForEodProcessing = false,
                            Status = MarketDataSnapshot.ProcessedStatus,
                            IsValidated = true,
                            CreatedAt = DateTime.UtcNow
                        });

                        _logger.LogInformation(
                            "Created new price snapshot - Instrument: {Instrument}, Price: {Price}, Yield: {Yield}, RunId: {RunId}",
                            instrument.InstrumentName,
                            instrument.NewPrice,
                            instrument.NewYield,
                            model.eocRunId);
                    }
                }

                if (snapshotsToInsert.Any())
                {
                    await _snapshotRepo.AddManyAsync(snapshotsToInsert);
                    _logger.LogInformation(
                        "Inserted {Count} new price snapshots - RunId: {RunId}, Branch: {Branch}",
                        snapshotsToInsert.Count,
                        model.eocRunId,
                        model.branchName);
                }

                if (snapshotsToUpdate.Any())
                {
                    await _snapshotRepo.UpdateRangeAsync(snapshotsToUpdate);
                    _logger.LogInformation(
                        "Updated {Count} existing price snapshots - RunId: {RunId}, Branch: {Branch}",
                        snapshotsToUpdate.Count,
                        model.eocRunId,
                        model.branchName);
                }

                // Step 2: Process MTM adjustments for FVPL portfolios
                await ProcessMtmAdjustments(model);

                _logger.LogInformation(
                    "Mark-to-Market Processing completed - RunId: {RunId}, Stage: {Stage}, Activity: {Activity}, " +
                    "Total Instruments: {Count}, Updates: {Updates}, Inserts: {Inserts}, Date: {Date}",
                    model.eocRunId,
                    model.stageName,
                    model.activityName,
                    instruments.Count,
                    snapshotsToUpdate.Count,
                    snapshotsToInsert.Count,
                    model.coreBankingDate);

                // EOC log for successful completion
                await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                {
                    RequestModel = model,
                    ActivityStatus = "Successful",
                    LogMessage = $"Mark-to-Market Processing completed. Total Instruments: {instruments.Count}, Updates: {snapshotsToUpdate.Count}, Inserts: {snapshotsToInsert.Count}",
                    LogLevel = LogLevel.Information.ToString(),
                    AuditLogToken = "Null",
                    ImpactedDatabaseTables = new List<string> { "MarkToMarketInstrument", "MarketDataSnapshot" },
                    HasActivityRunEnded = true,
                    TotalSuccessful = instruments.Count,
                    TotalFailed = 0,
                    IsSuccess = true,
                    LogObjects = new List<LogObject>()
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Mark-to-Market Processing failed - RunId: {RunId}, Stage: {Stage}, Activity: {Activity}, Branch: {Branch}, Date: {Date}",
                    model.eocRunId,
                    model.stageName,
                    model.activityName,
                    model.branchName,
                    model.coreBankingDate);
                // EOC log for failure
                await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
                {
                    RequestModel = model,
                    ActivityStatus = "Failed",
                    LogMessage = $"Mark-to-Market Processing failed: {ex.Message}",
                    LogLevel = LogLevel.Error.ToString(),
                    AuditLogToken = "Null",
                    ImpactedDatabaseTables = new List<string> { "MarkToMarketInstrument", "MarketDataSnapshot" },
                    HasActivityRunEnded = true,
                    TotalSuccessful = 0,
                    TotalFailed = 1,
                    IsSuccess = false,
                    LogObjects = new List<LogObject>()
                });
            }
        }

        private async Task ProcessMtmAdjustments(EocRequestModel model)
        {
            _logger.LogInformation("Starting MTM adjustments for FVPL portfolios - RunId: {RunId}", model.eocRunId);

            try
            {
                // Get all FVPL SecurityBooking records (one booking per SubPortfolioId)
                var fvplBookings = await _bookingRepo.GetAsync(b => 
                    b.Portfolio_Type_Category == Portfolio_Type_Category.FVPL && 
                    !b.Deleted &&
                    b.FaceValue > 0);

                if (!fvplBookings.Any())
                {
                    _logger.LogInformation("No FVPL bookings found for MTM processing - RunId: {RunId}", model.eocRunId);
                    return;
                }

                // Get all products referenced by bookings
                var productIds = fvplBookings.Select(b => b.ProductId).Distinct().ToList();
                var products = (await _productRepo.GetAsync(p => productIds.Contains(p.Id)))
                    .ToDictionary(p => p.Id, p => p);

                // Get all market data snapshots
                var allSnapshots = await _snapshotRepo.GetAsync(s => s.IsValidated && s.LatestPrice.HasValue);
                var snapshotsByInstrumentName = allSnapshots
                    .GroupBy(s => s.InstrumentName)
                    .ToDictionary(g => g.Key, g => g.OrderByDescending(s => s.CreatedAt).First());

                // Process each booking individually 
                int successCount = 0;
                int failedCount = 0;
                var bookingsToUpdate = new List<SecurityBooking>();

                foreach (var booking in fvplBookings)
                {
                    try
                    {
                        if (!products.ContainsKey(booking.ProductId))
                        {
                            _logger.LogWarning(
                                "Product not found for booking - BookingId: {BookingId}, ProductId: {ProductId}, RunId: {RunId}",
                                booking.Id, booking.ProductId, model.eocRunId);
                            failedCount++;
                            continue;
                        }

                        var product = products[booking.ProductId];
                        
                        // Find market data snapshot by instrument name
                        if (!snapshotsByInstrumentName.ContainsKey(product.SecurityName))
                        {
                            _logger.LogWarning(
                                "Market price not found for instrument - BookingId: {BookingId}, SecurityName: {SecurityName}, RunId: {RunId}",
                                booking.Id, product.SecurityName, model.eocRunId);
                            failedCount++;
                            continue;
                        }

                        var snapshot = snapshotsByInstrumentName[product.SecurityName];
                        if (!snapshot.LatestPrice.HasValue)
                        {
                            _logger.LogWarning(
                                "Market price is null for instrument - BookingId: {BookingId}, SecurityName: {SecurityName}, RunId: {RunId}",
                                booking.Id, product.SecurityName, model.eocRunId);
                            failedCount++;
                            continue;
                        }

                        var marketPrice = snapshot.LatestPrice.Value;

                        // Calculate Book Value = Face Value + Premium - Discount
                        // Discount_Premium: positive = premium, negative = discount
                        var bookValue = booking.FaceValue + booking.Premium - booking.Discount;

                        // Calculate Fair Value = Face Value × (Market Price / 100)
                        var fairValue = booking.FaceValue * (marketPrice / 100m);

                        // Calculate FV Difference = Fair Value - Book Value
                        var fvDifference = fairValue - bookValue;

                        // Get portfolio category mapping for GL accounts
                        var sanitizedValue = product.InstrumentName.Replace(" ", "_");
                        if (!Enum.TryParse<Security_Category>(sanitizedValue, out var securityCategory))
                        {
                            _logger.LogWarning(
                                "Could not parse Security_Category for instrument - BookingId: {BookingId}, InstrumentName: {InstrumentName}, RunId: {RunId}",
                                booking.Id, product.InstrumentName, model.eocRunId);
                            failedCount++;
                            continue;
                        }

                        var portfolioCategories = await _portfolioCategoryRepo.GetAsync(c =>
                            c.Category == Portfolio_Type_Category.FVPL &&
                            c.Sub_Category == securityCategory &&
                            !c.Deleted);

                        var portfolioCategory = portfolioCategories.FirstOrDefault();
                        if (portfolioCategory == null)
                        {
                            _logger.LogWarning(
                                "Portfolio category mapping not found - BookingId: {BookingId}, Category: {Category}, SubCategory: {SubCategory}, RunId: {RunId}",
                                booking.Id, Portfolio_Type_Category.FVPL, securityCategory, model.eocRunId);
                            failedCount++;
                            continue;
                        }

                        // Calculate previous MTM adjustment amount
                        var previousMtmAdjustment = booking.Mtm_Adjustment_Amount;
                        
                        // Old logic retained for traceability:
                        // var newMtmAdjustment = fvDifference;

                        // - Interest bearing uses FV difference
                        // - Non-interest bearing uses discount instrument MTM adjustment
                        var newMtmAdjustment = booking.ProductType == ProductType.InterestBearing
                            ? fvDifference
                            : DiscountsCalculator.CalculateMtmAdjustmentAmt_EOD(marketPrice, booking.Price, booking.Position);
                        
                        // Calculate the change in MTM adjustment
                        var mtmAdjustmentChange = newMtmAdjustment - previousMtmAdjustment;

                        // Only process if there's a significant change (avoid rounding issues)
                        if (Math.Abs(mtmAdjustmentChange) < 0.01m)
                        {
                            _logger.LogInformation(
                                "MTM adjustment change is negligible - BookingId: {BookingId}, Instrument: {Instrument}, Change: {Change}, RunId: {RunId}",
                                booking.Id, product.InstrumentName, mtmAdjustmentChange, model.eocRunId);
                            continue;
                        }

                        // Update MTM adjustment amount, Price, and WeightedAverage
                        booking.Mtm_Adjustment_Amount = newMtmAdjustment;
                        
                        // Update Price with market price from MTM table
                        booking.Price = marketPrice;
                        
                        // Update Weighted Average with market price
                        if (newMtmAdjustment != previousMtmAdjustment)
                        {
                            booking.WeightedAverage = marketPrice;
                        }
                        
                        bookingsToUpdate.Add(booking);
                        await PostMtmJournalEntries(portfolioCategory, product, booking, mtmAdjustmentChange, model);

                        successCount++;
                        _logger.LogInformation(
                            "MTM adjustment processed - BookingId: {BookingId}, Instrument: {Instrument}, FaceValue: {FaceValue}, BookValue: {BookValue}, FairValue: {FairValue}, FVDifference: {FVDifference}, RunId: {RunId}",
                            booking.Id, product.InstrumentName, booking.FaceValue, bookValue, fairValue, fvDifference, model.eocRunId);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex,
                            "Error processing MTM adjustment for booking - BookingId: {BookingId}, RunId: {RunId}",
                            booking.Id, model.eocRunId);
                        failedCount++;
                    }
                }

                // Update all bookings
                if (bookingsToUpdate.Any())
                {
                    await _bookingRepo.UpdateRangeAsync(bookingsToUpdate);
                    _logger.LogInformation(
                        "Updated {Count} bookings with MTM adjustments - RunId: {RunId}",
                        bookingsToUpdate.Count, model.eocRunId);
                }

                _logger.LogInformation(
                    "MTM adjustments completed - Success: {Success}, Failed: {Failed}, RunId: {RunId}",
                    successCount, failedCount, model.eocRunId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in ProcessMtmAdjustments - RunId: {RunId}", model.eocRunId);
                throw;
            }
        }

        private async Task PostMtmJournalEntries(PortfolioCategory portfolioCategory, Product product, SecurityBooking sampleBooking,
            decimal mtmAdjustmentChange, EocRequestModel model)
        {
            try
            {
                var journal = new JournalPostModel
                {
                    requestId = Guid.NewGuid().ToString(),
                    currencyCode = sampleBooking.Currency ?? "NGN",
                    reconciliationRemarks = $"MTM adjustment for {product.InstrumentName} - {sampleBooking.Portfolio_Type_Category}",
                    transactionCategory = TransactionCategory.SI,
                    // Old values retained for reference:
                    // transactionSubSource = TransactionSubSource.WithinBankTransfer,
                    // valueDate = DateOnly.FromDateTime(DateTime.Now),
                    // ChannelId = "EOC_001"
                    transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                    valueDate = DateOnly.FromDateTime(DateTime.UtcNow),
                    ChannelId = "MTM_001"
                };

                // According to documentation:
                // If FV Difference > 0 (unrealised gain):
                //   Dr Investment Securities – FV Adjustment
                //   Cr Fair Value Gain (P&L)
                // If FV Difference < 0 (unrealised loss):
                //   Dr Fair Value Loss (P&L)
                //   Cr Investment Securities – FV Adjustment

                var absAmount = Math.Abs(mtmAdjustmentChange);

                if (mtmAdjustmentChange > 0)
                {
                    // Unrealised gain
                    journal.AddDebitEntry(new Debitentry
                    {
                        debitAccountNumber = portfolioCategory.Mtm_Adjustment_Account,
                        debitAmount = absAmount,
                        debitNarration = $"Fair Value Adjustment - Gain for {product.InstrumentName}"
                    });

                    journal.AddCreditEntry(new Creditentry
                    {
                        creditAccountNumber = portfolioCategory.PorLAccount,
                        creditAmount = absAmount,
                        creditNarration = $"Fair Value Gain (P&L) for {product.InstrumentName}"
                    });
                }
                else
                {
                    // Unrealised loss
                    journal.AddDebitEntry(new Debitentry
                    {
                        debitAccountNumber = portfolioCategory.PorLAccount,
                        debitAmount = absAmount,
                        debitNarration = $"Fair Value Loss (P&L) for {product.InstrumentName}"
                    });

                    journal.AddCreditEntry(new Creditentry
                    {
                        creditAccountNumber = portfolioCategory.Mtm_Adjustment_Account,
                        creditAmount = absAmount,
                        creditNarration = $"Fair Value Adjustment - Loss for {product.InstrumentName}"
                    });
                }

                // Validate journal
                var totalCredits = journal.creditEntries.Sum(c => c.creditAmount);
                var totalDebits = journal.debitEntries.Sum(d => d.debitAmount);
                var tolerance = 0.000001m;

                if (Math.Abs(totalCredits - totalDebits) > tolerance)
                {
                    throw new ValidationException($"Journal entries do not balance. Credits: {totalCredits}, Debits: {totalDebits}");
                }

                var eodUser = Environment.GetEnvironmentVariable(EnvNames.EodUser) ?? "SYSTEM";
                journal.approvedBy = eodUser;
                journal.postedBy = eodUser;
                journal.InitiatedBy = eodUser;
                journal.InitiatedByBranchCode = model.branchName ?? Guid.Empty.ToString();
                journal.PostedByBranchCode = journal.InitiatedByBranchCode;
                journal.ApprovedByBranchCode = model.branchName ?? Guid.Empty.ToString();

                var token = await _loginService.SystemUserLogin(model);

                var postResult = await _journalPostService.PostJournal(journal, null, token.access);
                _logger.LogInformation(
                    "MTM journal posted successfully - Instrument: {Instrument}, RunId: {RunId}, JournalId: {JournalId}",
                    product.InstrumentName, model.eocRunId, postResult.value?.transactionId);

                // Old direct HTTP posting logic retained for traceability:
                // var baseUrl = Environment.GetEnvironmentVariable(EnvNames.journalPostingUrl);
                // var url = $"{baseUrl}/postjournal";
                //
                // var result = await _httpHelper.PostDatawithkey<JournalPostResponse>(journal, url, token.access, EnvNames.ServiceKey, true);
                // if (!result.status && result.message != null && result.message.Contains("ERROR401", StringComparison.OrdinalIgnoreCase))
                // {
                //     _logger.LogWarning(
                //         "Token expired or unauthorized. Retrying MTM journal posting with new system login - Instrument: {Instrument}, RunId: {RunId}",
                //         product.InstrumentName, model.eocRunId);
                //
                //     token = await _loginService.SystemUserLogin(model);
                //
                //     result = await _httpHelper.PostDatawithkey<JournalPostResponse>(journal, url, token.access, EnvNames.ServiceKey, true);
                // }
                //
                // if (!result.status)
                // {
                //     _logger.LogError(
                //         "MTM journal posting failed - Instrument: {Instrument}, RunId: {RunId}, Error: {Error}",
                //         product.InstrumentName, model.eocRunId, result.message);
                // }
                // else if (!result.data.IsSuccess)
                // {
                //     var errorText = string.Join(",",
                //         result.data.errors?.Values.SelectMany(e => e).Select(er => er) ?? Array.Empty<string>());
                //
                //     _logger.LogError(
                //         "MTM journal posting returned error - Instrument: {Instrument}, RunId: {RunId}, Error: {Error}",
                //         product.InstrumentName, model.eocRunId, errorText);
                // }
                // else
                // {
                //     _logger.LogInformation(
                //         "MTM journal posted successfully - Instrument: {Instrument}, RunId: {RunId}, JournalId: {JournalId}",
                //         product.InstrumentName, model.eocRunId, result.data.value?.transactionId);
                // }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Error posting MTM journal entries - Instrument: {Instrument}, RunId: {RunId}",
                    product.InstrumentName, model.eocRunId);
            }
        }
    }
}

