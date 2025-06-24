using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using RetailCore_Securities_Management.Service.Features.NotificationFeature.Model;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices.Marshalling;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Securities_Maturity_Processing
{
    public class MaturityProcessingService
    {
        private readonly ILogger _logger;
        private readonly IInvestmentRepository _investmentRepo;
        private readonly IJournalService _journalService;
        private readonly INotificationService _notificationService;
        private readonly IAuditLogService _auditLogService;
        private readonly ISubAccountService _subAccountService;

        public async Task ProcessMaturingSecurities(DateOnly systemDate, string token)
        {
            var maturingSecurities = await _investmentRepo.GetBookingsMaturingOn(systemDate);

            foreach (var booking in maturingSecurities)
            {
                var product = await _investmentRepo.GetProductById(booking.ProductId);
                var eod = new EOD { coreBankingDate = systemDate, Steps = new List<ProcessSteps>() };

                try
                {
                    var postResult = await ProcessMaturityRedemption(booking, product, token, eod);
                    if (postResult.IsSuccess)
                    {
                        await CloseOrUpdateSubAccounts(booking);
                        await PostNotificationMaturity(booking, product, token);
                        await PublishEocLogMaturity(/*params*/);
                    }
                    else
                    {
                        await SaveFailedMaturityTransaction(booking, product, null, eod, booking.Principal, postResult.ErrorMessage);
                    }
                }
                catch (Exception ex)
                {
                    _logger.Error(ex, $"Failed processing maturity for {booking.InvestmentId}: {ex.Message}");
                    await SaveFailedMaturityTransaction(booking, product, null, eod, booking.Principal, ex.Message);
                }
            }
        }

        private async Task<JournalPostResponse> ProcessMaturityRedemption(InvestmentBooking booking, InvestmentProduct product, string token, EOD eod)
        {
            return await _journalService.PostToLedgerforTermDepositMaturityLiquidation(booking, product, token, eod);
        }

        private async Task SaveFailedMaturityTransaction(InvestmentBooking booking, InvestmentProduct product, JournalPostModel journalPost, EOD eod, decimal amountPaid, string error)
        {
            var transaction = new InvestmentTransaction
            {
                TransactionType = TransactionType.Maturity,
                Amount = amountPaid,
                CustomerId = booking.CustomerId,
                InvestmentBookingId = booking.Id,
                Narration = journalPost != null ?
                            $"{journalPost.reconciliationRemarks} : Error -{error}" :
                            error,
                SourceCasaAccount = journalPost != null ?
                                    string.Join(", ", journalPost.debitEntries.Select(c => c.debitAccountNumber)) :
                                    booking.CustomerInvestmentAccount,
                DestinationCasaAccount = booking.CustomerAccount,
                JournalPostingPayLoad = journalPost != null ?
                                        JsonSerializer.Serialize(journalPost) :
                                        eod.JournalPostPayload,
                Created_By = booking.Created_By,
                Approved_By = booking.Approved_By,
                JournalPostingStatus = false,
                Completed = false
            };

            await _investmentRepo.SaveTransactionDetails(transaction);
        }

        private async Task PostNotificationMaturity(InvestmentBooking booking, InvestmentProduct product, string token)
        {
            if (string.IsNullOrEmpty(booking.CustomerEmailAddress)) return;

            var data = new MaturityData
            {
                InvestorName = booking.InvestmentId,
                FirstName = booking.CustomerName,
                Principal = booking.Principal,
                Tenor = booking.Tenor,
                MaturityDate = DateOnly.FromDateTime((DateTime)booking.MaturityDate),
                ValueDate = DateOnly.FromDateTime((DateTime)booking.ValueDate),
                Rate = booking.DiscountRate
            };

            var personalizations = new List<Personalization>
        {
            new Personalization { address = booking.CustomerEmailAddress, name = booking.CustomerName }
        };

            var notificationModel = new MaturityNotificationModel
            {
                medium = "EMAIL",
                recipient = booking.CustomerEmailAddress,
                templateCode = "investment-maturity",
                subject = $"Your investment has matured after {booking.Tenor} {booking.TenorUnit}",
                service = "backend-service-11",
                data = data,
                meta = new Meta { personalizations = personalizations }
            };

            await _notificationService.SendNoficationMaturity(notificationModel, token);
        }

        private async Task CloseOrUpdateSubAccounts(InvestmentBooking booking)
        {
            var balance = await _investmentRepo.GetCustomerAccountBalance(booking.CustomerInvestmentAccount);

            if (balance?.value != null && balance.value.clearedBalance <= 0)
            {
                await _subAccountService.CloseInvestmentAccount(new CLoseAccountRequestModel
                {
                    accountNo = booking.CustomerInvestmentAccount,
                    lastModifiedBy = "EOD"
                });
            }
        }

        private async Task PublishEocLogMaturity()
        {
            // Placeholder: You can inject EocLogService and use the full PublishEocLogMaturity method here
        }
    }
}

// Refactored maturity processing flow tailored to the user story requirements

//    public async Task ProcessMaturingSecurities(DateOnly systemDate, string token)
//    {
//        var maturingBookings = await _bookingRepo.GetBookingsMaturingOnDate(systemDate);

//        foreach (var booking in maturingBookings)
//        {
//            var product = await _productRepo.GetProductByIdAsync(booking.ProductId);
//            var eod = await _eodRepo.GetEodForBooking(booking.Id);

//            // Triggered only on maturity date
//            if (booking.MaturityDate?.Date != systemDate.ToDateTime(TimeOnly.MinValue).Date)
//                continue;

//            var postResult = await ProcessMaturityRedemption(booking, product, token, eod);

//            if (!postResult.IsSuccess)
//            {
//                await SaveFailedMaturityTransaction(booking, product, postResult.journalPost, eod, booking.Principal, postResult.ErrorMessage);

//                eod.Steps.Find(x => x.ProcessAction == ProcessAction.PosttoLedger).ProcessStatus = ProcessStatus.Faled;
//                eod.ErrorDesction = postResult.ErrorMessage;

//                await _eodRepo.UpdateAsync(eod);
//                continue;
//            }

//            // Post notification
//            await PostNotificationMaturity(booking, product, token);

//            // Close or update associated accounts
//            await CloseOrUpdateSubAccounts(booking);

//            // Log audit trail
//            await PublishEocLogMaturity(new EocRequestModel
//            {
//                activityId = Guid.NewGuid(),
//                eocRunId = Guid.NewGuid(),
//                stageId = Guid.NewGuid(),
//                activityName = "Maturity Processing",
//                module = "Fixed Income",
//                branchCode = booking.BranchCode,
//                branchName = booking.BranchName
//            }, booking, product, booking.InterestOnInvestment, true, true, "", "Maturity Processed", token);
//        }
//    }

//    private async Task<JournalPostResponse> ProcessMaturityRedemption(InvestmentBooking booking, InvestmentProduct product, string token, EOD eod)
//    {
//        if (string.IsNullOrWhiteSpace(booking.CustomerInvestmentAccount))
//            return JournalPostResponse.Fail("Customer investment account is missing");

//        var principalPost = await PostToLedgerforTermDepositMaturityLiquidation(booking, product, token, eod);

//        if (!principalPost.IsSuccess)
//            return principalPost;

//        await _eodRepository.UpdateBooking(booking.Id, 0, booking.NumberofAccruals, 0, (int)InvestmentBookingStatus.Liquidated);

//        await RemoveSecurityFromPortfolio(booking);

//        return principalPost;
//    }

//    private async Task RemoveSecurityFromPortfolio(InvestmentBooking booking)
//    {
//        await _portfolioService.RemoveSecurityFromPortfolio(booking.InvestmentId);
//    }

//    private async Task CloseOrUpdateSubAccounts(InvestmentBooking booking)
//    {
//        var balance = await _investmentTransactions.GetCustomerAccountBalance(booking.CustomerInvestmentAccount);

//        if (balance?.value?.clearedBalance <= 0)
//        {
//            await _customerService.CloseInvestmentAccount(new CLoseAccountRequestModel
//            {
//                accountNo = booking.CustomerInvestmentAccount,
//                lastModifiedBy = "EODJob"
//            });
//        }
//    }

//    public async Task<JournalPostResponse> ProcessMaturityRedemption(InvestmentBooking booking, InvestmentProduct product, string token, EOD eod)
//    {
//        var result = await PostToLedgerforTermDepositMaturityLiquidation(booking, product, token, eod);

//        if (!result.IsSuccess)
//        {
//            await SaveFailedMaturityTransaction(booking, product, result.journalPost, eod, booking.MaturityValue, result.ErrorMessage);
//            return result;
//        }

//        await CloseOrUpdateSubAccounts(booking);
//        await PostNotificationMaturity(booking, product, token);
//        await PublishEocLogMaturity(CreateEocRequest(eod), booking, product, booking.InterestOnInvestment, true, true, "", "Maturity redemption completed", token);

//        return result;
//    }

//    public async Task SaveFailedMaturityTransaction(InvestmentBooking booking, InvestmentProduct product, JournalPostModel journalPost, EOD eod, decimal amountPaid, string error)
//    {
//        var transaction = new InvestmentTransaction
//        {
//            TransactionType = TransactionType.Maturity,
//            Amount = amountPaid,
//            CustomerId = booking.CustomerId,
//            InvestmentBookingId = booking.Id,
//            Narration = journalPost != null ? $"{journalPost.reconciliationRemarks} : Error -{error}" : error,
//            SourceCasaAccount = journalPost?.debitEntries.Select(c => c.debitAccountNumber).FirstOrDefault(),
//            DestinationCasaAccount = booking.CustomerAccount,
//            JournalPostingStatus = false,
//            Completed = false,
//            Created_By = booking.Created_By,
//            Approved_By = booking.Approved_By,
//            JournalPostingPayLoad = JsonSerializer.Serialize(journalPost ?? new JournalPostModel())
//        };

//        await _investmentTransactions.SaveTransactionDetails(transaction);
//    }

//    public async Task PostNotificationMaturity(InvestmentBooking booking, InvestmentProduct product, string token)
//    {
//        if (string.IsNullOrWhiteSpace(booking.CustomerEmailAddress)) return;

//        var data = new MaturityData
//        {
//            InvestorName = booking.InvestmentId,
//            FirstName = booking.CustomerName,
//            Principal = booking.Principal,
//            Tenor = booking.Tenor,
//            MaturityDate = DateOnly.FromDateTime((DateTime)booking.MaturityDate),
//            ValueDate = DateOnly.FromDateTime((DateTime)booking.ValueDate),
//            Rate = booking.DiscountRate
//        };

//        var meta = new Meta
//        {
//            personalizations = new List<Personalization>
//            {
//                new Personalization
//                {
//                    address = booking.CustomerEmailAddress,
//                    name = booking.CustomerName
//                }
//            }
//        };

//        var notificationModel = new MaturityNotificationModel
//        {
//            medium = "EMAIL",
//            recipient = booking.CustomerEmailAddress,
//            templateCode = "investment-maturity",
//            subject = $"Your investment has matured after {booking.Tenor} {booking.TenorUnit}",
//            service = "backend-service",
//            data = data,
//            meta = meta
//        };

//        await _notificationService.SendNoficationMaturity(notificationModel, token);
//    }

//    public async Task CloseOrUpdateSubAccounts(InvestmentBooking booking)
//    {
//        var balance = await _investmentTransactions.GetCustomerAccountBalance(booking.CustomerInvestmentAccount);

//        if (balance?.value?.clearedBalance <= 0)
//        {
//            var closeRequest = new CLoseAccountRequestModel
//            {
//                accountNo = booking.CustomerInvestmentAccount,
//                lastModifiedBy = "System-Auto"
//            };

//            await _customerService.CloseInvestmentAccount(closeRequest);
//        }
//    }

//    public async Task PublishEocLogMaturity(EocRequestModel requestModel, InvestmentBooking booking, InvestmentProduct? product, decimal? interest, bool isSuccess, bool isLastActivity, string errors, string message, string token)
//    {
//        var log = new LogData
//        {
//            eocRunId = requestModel.eocRunId,
//            eocRunName = requestModel.eocRunName,
//            stageId = requestModel.stageId,
//            stageName = requestModel.stageName,
//            activityId = requestModel.activityId,
//            activityName = requestModel.activityName,
//            module = requestModel.module,
//            branchCode = requestModel.branchCode,
//            branchName = requestModel.branchName,
//            impactedDatabaseTables = new List<string> { "InvestmentBookings", "InvestmentBookingActitvityLog" },
//            logLevel = "Info",
//            logMessage = $"{booking.InvestmentId}, {message}",
//            logObjects = new List<LogObject>
//            {
//                new LogObject
//                {
//                    accountNumber = booking.AccountforLiquidation,
//                    calculatedInterest = interest,
//                    amountToAccrue = interest,
//                    interestAccrualLedgerCode = product?.InterestAccount,
//                    interestExpenseLedgerCode = product?.ExpenseAccount,
//                    reasonForFailure = errors
//                }
//            },
//            activityStatus = isSuccess ? "Successful" : "Failed",
//            timeStamp = DateTime.UtcNow.ToString(),
//            totalNumberOfStages = requestModel.totalNumberOfStages,
//            totalNumberOfActivities = requestModel.totalNumberOfActivities,
//            sortCode = requestModel.sortCode,
//            totalSuccessful = isSuccess ? 1 : 0,
//            totalFailed = isSuccess ? 0 : 1,
//            isRetry = requestModel.isRetry,
//            hasActivityRunEnded = isLastActivity
//        };

//        var auditLogDTO = new AuditLogDTO
//        {
//            eocRunInformation = log.eocRunId,
//            eodLog = log,
//            reasonForFailure = errors
//        };

//        await _eodAuditLogService.AuditLogEODValues(log.eocRunId.ToString(), log, errors, token);
//        await _eocLogService.PublishEocLog(new PublishActivityLogModel { logData = new List<LogData> { log } });

//        if (log.hasActivityRunEnded)
//        {
//            await PostEocAccruralNotifier(log);
//        }
//    }

//    private EocRequestModel CreateEocRequest(EOD eod)
//    {
//        // Generate and map EOD fields to EocRequestModel as needed
//        return new EocRequestModel
//        {
//            eocRunId = eod.Id,
//            eocRunName = "Investment Maturity",
//            activityId = Guid.NewGuid(),
//            activityName = "Maturity Redemption",
//            stageId = Guid.NewGuid(),
//            stageName = "Redemption Stage",
//            module = "INVESTMENT",
//            branchCode = eod.BranchCode,
//            branchName = eod.BranchName,
//            totalNumberOfStages = 1,
//            totalNumberOfActivities = 1,
//            sortCode = "EOD",
//            isRetry = false
//        };
//    }

/*
   public class MaturityProcessorService
   {
       private readonly IJournalService _journalService;
       private readonly ICustomerService _customerService;
       private readonly IInvestmentTransactionService _transactionService;
       private readonly IEodRepository _eodRepo;
       private readonly INotificationService _notificationService;
       private readonly IEocLogService _eocLogService;
       private readonly IEodAuditLogService _auditLogService;
       private readonly ILogger _logger;

       public MaturityProcessorService( IJournalService journalService,ICustomerService customerService,IInvestmentTransactionService transactionService,IEodRepository eodRepo,INotificationService notificationService,IEocLogService eocLogService,IEodAuditLogService auditLogService,ILogger logger)
       {
           _journalService = journalService;
           _customerService = customerService;
           _transactionService = transactionService;
           _eodRepo = eodRepo;
           _notificationService = notificationService;
           _eocLogService = eocLogService;
           _auditLogService = auditLogService;
           _logger = logger;
       }

       public async Task<JournalPostResponse> ProcessMaturityAsync(InvestmentBooking booking,InvestmentProduct product,string token,EOD eod)
       {
           if (!ValidateBooking(booking, product, out var validationError))
               return FailedResponse(validationError);

           var response = await PostPrincipalAsync(booking, product, token, eod);

           if (!response.IsSuccess) 
               return response;

           var interestResult = await PostInterestAsync(booking, product, token, eod);

           if (!interestResult.IsSuccess) 
               return interestResult;

           var taxResult = await PostTaxChargesAsync(booking, product, token, eod);

           if (!taxResult.IsSuccess) 
               return taxResult;

           await FinalizeBookingAsync(booking, product, response, eod);
           await SendNotificationAsync(booking, product, token);

           return SuccessResponse(response);
       }

       private bool ValidateBooking(InvestmentBooking booking, InvestmentProduct product, out string error)
       {
           if (string.IsNullOrWhiteSpace(booking.CustomerInvestmentAccount))
           {
               error = "Customer investment account is empty.";
               return false;
           }

           if (string.IsNullOrWhiteSpace(booking.AccountforLiquidation))
           {
               error = "Liquidation account not set.";
               return false;
           }

           if (string.IsNullOrWhiteSpace(product.LiabilityAccount))
           {
               error = "Liability account not set in product.";
               return false;
           }

           error = null;
           return true;
       }

       private async Task<JournalPostResponse> PostPrincipalAsync(InvestmentBooking booking, InvestmentProduct product, string token,EOD eod)
       {
           var result = await _journalService.PostPrincipalAsync(booking, product, token, eod);

           if (result.IsSuccess)
               await _transactionService.SaveJournalTransaction(booking, result.journalPost, TransactionType.Maturity, result.TransactionRef);

           return result;
       }

       private async Task<JournalPostResponse> PostInterestAsync( InvestmentBooking booking,InvestmentProduct product,string token, EOD eod)
       {
           if (booking.CapitalizationMethod == CapitalizationMethod.UponBooking) return SuccessResponse();

           var result = await _journalService.PostInterestAsync(booking, product, token, eod);

           if (result.IsSuccess)
               await _transactionService.SaveJournalTransaction(booking, result.journalPost, TransactionType.MaturityInterest, result.TransactionRef);

           return result;
       }

       private async Task<JournalPostResponse> PostTaxChargesAsync( InvestmentBooking booking,InvestmentProduct product,string token,EOD eod)
       {
           var result = await _journalService.PostTaxChargesAsync(booking, product, token, eod);

           if (result.IsSuccess)
               await _transactionService.SaveJournalTransaction(booking, result.journalPost, TransactionType.MaturityTaxandCharges, result.TransactionRef);

           return result;
       }

       private async Task FinalizeBookingAsync(InvestmentBooking booking, InvestmentProduct product,JournalPostResponse journalResponse,EOD eod)
       {
           booking.Principal = 0;
           booking.InvestmentBookingStatus = InvestmentBookingStatus.Liquidated;

           _eodRepo.UpdateBooking(booking.Id, booking.InterestOnInvestment, booking.NumberofAccruals, booking.Principal, (int)booking.InvestmentBookingStatus);

           var balance = await _transactionService.GetCustomerAccountBalance(booking.CustomerInvestmentAccount);

           if (balance?.value?.clearedBalance <= 0)
           {
               var closeRequest = new CLoseAccountRequestModel
               {
                   accountNo = booking.CustomerInvestmentAccount,
                   lastModifiedBy = "EODService"
               };

               await _customerService.CloseInvestmentAccount(closeRequest);
           }
       }

       private async Task SendNotificationAsync(InvestmentBooking booking, InvestmentProduct product, string token)
       {
           try
           {
               if (string.IsNullOrEmpty(booking.CustomerEmailAddress)) 
                   return;

               var data = NotificationHelper.BuildMaturityData(booking, product);
               var model = NotificationHelper.BuildEmailModel(booking.CustomerEmailAddress, booking.CustomerName, data);

               await _notificationService.SendNoficationMaturity(model, token);
           }
           catch (Exception ex)
           {
               _logger.Error(ex, "Notification failed");
           }
       }

       private static JournalPostResponse FailedResponse(string message) =>
           new() { IsSuccess = false, hasError = true, ErrorMessage = message };

       private static JournalPostResponse SuccessResponse(JournalPostResponse response = null) =>
           response ?? new JournalPostResponse { IsSuccess = true, hasError = false, ErrorMessage = "Completed" };
   }
   */