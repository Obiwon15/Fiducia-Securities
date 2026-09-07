using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Util;

namespace RetailCore_Securities_Management.Service.Features.EocLogFeature
{
    public class EocLogService : IEocLogService
    {

        private readonly IEodAuditLogService _eodAuditLogService;
        private readonly ILogger<AuditLogService> _logger;
        private readonly IHttpHelper _client;
        public EocLogService(IEodAuditLogService eodAuditLogService, ILogger<AuditLogService> logger, IHttpHelper httpHelper)
        {
            _eodAuditLogService = eodAuditLogService;
            _client = httpHelper;
            _logger = logger;
        }


        //To publish the first EOC log when the activity is initiated, this is used to track the count of activities and stages
        public async Task PublishFirstEocLog(EocRequestModel requestModel, int total, string auditLogToken, string logMessage)
        {
            var savedTables = new List<string> {
                    "InvestmentBookings", "InvestmentBookingActitvityLog"
                };

            var eocLogModel = new PublishActivityLogModel();

            LogData log = new();
            log.eocRunId = requestModel.eocRunId;
            log.eocRunName = requestModel.eocRunName;
            log.stageId = requestModel.stageId;
            log.stageName = requestModel.stageName;
            log.activityId = requestModel.activityId;
            log.activityName = requestModel.activityName;
            log.module = requestModel.module;
            log.branchCode = requestModel.branchCode;
            log.branchName = requestModel.branchName;
            log.impactedDatabaseTables = savedTables;
            log.logLevel = "Info";
            log.logMessage = logMessage;
            log.timeStamp = DateTime.UtcNow.ToString();
            log.totalNumberOfStages = requestModel.totalNumberOfStages;
            log.totalNumberOfActivities = requestModel.totalNumberOfActivities;

            log.sortCode = requestModel.sortCode;
            log.totalCount = total;
            log.activityStatus = "Initiated";
            log.isRetry = requestModel.isRetry;

            eocLogModel.logData.Add(log);

            await _eodAuditLogService.AuditLogEODValues(log.eocRunId.ToString() ?? "", log, "", auditLogToken);

            await PublishEocLog(eocLogModel);
        }

        //To publish the EOC log when the activity is completed for failed or successful activities
        public async Task PublishEocLogSecurityAmortization(EocRequestModel requestModel, SecurityAmortization booking, decimal? dailyInterest, bool isSuccess, bool isLastActivity, string message, string auditLogToken, string interestAccrualLedgerCode, string interestExpenseLedgerCode)
        {
            isLastActivity = false;
            try
            {
                var savedTables = new List<string> {
                    "SecurityAmortizations", "SecuityAmortizationActitvityLog"
                };
                var logObjects = new List<LogObject>();
                var errors = "";
                var securityName = string.Empty;
                if (booking != null)
                    securityName = booking.SecurityName;
                else securityName = "";

                var logObj = new LogObject
                {
                    accountNumber = securityName,
                    calculatedInterest = dailyInterest != null ? dailyInterest.Value : null,
                    amountToAccrue = dailyInterest != null ? dailyInterest.Value : null,
                    interestAccrualLedgerCode = interestAccrualLedgerCode,
                    reasonForFailure = errors,
                    interestExpenseLedgerCode = interestExpenseLedgerCode

                };
                logObjects.Add(logObj);
                var eocLogModel = new PublishActivityLogModel();

                LogData log = new();
                log.eocRunId = requestModel.eocRunId;
                log.eocRunName = requestModel.eocRunName;
                log.stageId = requestModel.stageId;
                log.stageName = requestModel.stageName;
                log.activityId = requestModel.activityId;
                log.activityName = requestModel.activityName;
                log.activityStatus = "Successful";
                log.module = requestModel.module;
                log.branchCode = requestModel.branchCode;
                log.branchName = requestModel.branchName;
                log.impactedDatabaseTables = savedTables;
                log.logLevel = "Info";
                log.logMessage = message;
                log.logObjects = logObjects;
                log.timeStamp = DateTime.UtcNow.ToString();
                log.totalNumberOfStages = requestModel.totalNumberOfStages;
                log.totalNumberOfActivities = requestModel.totalNumberOfActivities;
                log.sortCode = requestModel.sortCode;
                log.totalSuccessful = isSuccess == true ? 1 : 0;
                log.totalFailed = isSuccess == true ? 0 : 1;
                log.hasActivityRunEnded = isLastActivity;
                log.isRetry = requestModel.isRetry;

                if (isSuccess)
                {
                    log.activityStatus = "Successful";
                }
                else
                {
                    log.activityStatus = "Failed";
                }

                eocLogModel.logData.Add(log);

                await _eodAuditLogService.AuditLogEODValues(log.eocRunId.ToString() ?? "", log, errors, auditLogToken);

                await PublishEocLog(eocLogModel);
            }
            catch (Exception ex)
            {

                _logger.LogError($"PublishEocLogInterest Error:  {ex}");
            }
        }

        public async Task PublishEocLogNoRecord(EocRequestModel requestModel, SecurityAmortization booking, decimal? dailyInterest, bool isSuccess, bool isLastActivity, string message, string auditLogToken)
        {
            isLastActivity = false;
            try
            {
                var savedTables = new List<string> {
                    "SecurityBookings", "SecurityActitvityLog"
                };
                var logObjects = new List<LogObject>();
                var errors = "";

                var logObj = new LogObject
                {
                    accountNumber = "",
                    calculatedInterest = dailyInterest != null ? dailyInterest.Value : 0.00m,
                    amountToAccrue = dailyInterest != null ? dailyInterest.Value : 0.00m,
                    interestAccrualLedgerCode = "",
                    reasonForFailure = "",
                    interestExpenseLedgerCode = ""
                };
                logObjects.Add(logObj);
                var eocLogModel = new PublishActivityLogModel();

                LogData log = new();
                log.eocRunId = requestModel.eocRunId;
                log.eocRunName = requestModel.eocRunName;
                log.stageId = requestModel.stageId;
                log.stageName = requestModel.stageName;
                log.activityId = requestModel.activityId;
                log.activityName = requestModel.activityName;
                log.activityStatus = "No record Found";
                log.module = requestModel.module;
                log.branchCode = requestModel.branchCode;
                log.branchName = requestModel.branchName;
                log.impactedDatabaseTables = savedTables;
                log.logLevel = "Info";
                log.logMessage = message;
                log.logObjects = logObjects;
                log.timeStamp = DateTime.UtcNow.ToString();
                log.totalNumberOfStages = requestModel.totalNumberOfStages;
                log.totalNumberOfActivities = requestModel.totalNumberOfActivities;
                log.sortCode = requestModel.sortCode;
                log.totalSuccessful = isSuccess == true ? 1 : 0;
                log.totalFailed = isSuccess == true ? 0 : 1;
                log.hasActivityRunEnded = isLastActivity;
                log.isRetry = requestModel.isRetry;

                if (isSuccess)
                {
                    log.activityStatus = "Successful";
                }
                else
                {
                    log.activityStatus = "Failed";
                }

                eocLogModel.logData.Add(log);

                await _eodAuditLogService.AuditLogEODValues(log.eocRunId.ToString() ?? "", log, errors, auditLogToken);

                await PublishEocLog(eocLogModel);
            }
            catch (Exception ex)
            {

                _logger.LogError($"PublishEocLogInterest Error:  {ex}");
            }
        }

        public async Task PublishFirstEocLogSecuritySell(EocRequestModel requestModel, int total, string auditLogToken)
        {
            var savedTables = new List<string> {
                    "SecurityPurchase", "SecurityPurchaseActivityLog", "SecurityPurchaseTransaction"
            };
            var eocLogModel = new PublishActivityLogModel();
            LogData log = new();
            log.eocRunId = requestModel.eocRunId;
            log.eocRunName = requestModel.eocRunName;
            log.stageId = requestModel.stageId;
            log.stageName = requestModel.stageName;
            log.activityId = requestModel.activityId;
            log.activityName = requestModel.activityName;
            log.module = requestModel.module;
            log.branchCode = requestModel.branchCode;
            log.branchName = requestModel.branchName;
            log.impactedDatabaseTables = savedTables;
            log.logLevel = "Info";
            log.logMessage = "Start Security Sell";
            log.timeStamp = DateTime.UtcNow.ToString();
            log.totalNumberOfStages = requestModel.totalNumberOfStages;
            log.totalNumberOfActivities = requestModel.totalNumberOfActivities;
            log.sortCode = requestModel.sortCode;
            log.totalCount = total;
            log.activityStatus = "Initiated";
            log.isRetry = requestModel.isRetry;

            eocLogModel.logData.Add(log);

            await _eodAuditLogService.AuditLogEODValues(log.eocRunId.ToString() ?? "", log, "", auditLogToken);

            await PublishEocLog(eocLogModel);
        }

        public async Task PublishEocLogSecuritySell(EocRequestModel requestModel, bool isSuccess, bool isLastActivity, string errors, string message, string auditLogToken)
        {
            var savedTables = new List<string> {
                "SecurityPurchase", "SecurityPurchaseActivityLog", "SecurityPurchaseTransaction"
            };

            var eocLogModel = new PublishActivityLogModel();

            LogData log = new();
            log.eocRunId = requestModel.eocRunId;
            log.eocRunName = requestModel.eocRunName;
            log.stageId = requestModel.stageId;
            log.stageName = requestModel.stageName;
            log.activityId = requestModel.activityId;
            log.activityName = requestModel.activityName;
            log.module = requestModel.module;
            log.branchCode = requestModel.branchCode;
            log.branchName = requestModel.branchName;
            log.impactedDatabaseTables = savedTables;
            log.logLevel = "Info";
            log.logMessage = message;
            log.timeStamp = DateTime.UtcNow.ToString();
            log.totalNumberOfStages = requestModel.totalNumberOfStages;
            log.totalNumberOfActivities = requestModel.totalNumberOfActivities;
            log.sortCode = requestModel.sortCode;
            log.totalSuccessful = isSuccess == true ? 1 : 0;
            log.totalFailed = isSuccess == true ? 0 : 1;
            log.hasActivityRunEnded = isLastActivity;
            log.isRetry = requestModel.isRetry;
            if (isSuccess)
            {
                log.activityStatus = "Successful";
            }
            else
            {
                log.activityStatus = "Failed";
            }
            eocLogModel.logData.Add(log);

            await _eodAuditLogService.AuditLogEODValues(log.eocRunId.ToString() ?? "", log, errors, auditLogToken);

            await PublishEocLog(eocLogModel);

            //if (log.hasActivityRunEnded == true)
            //{
            //    await PostEocAccruralNotifier(log);
            //}
        }

        //To publish the EOC log when no record is found for the activity
        public async Task PublishNoRecordEocLog(EocRequestModel requestModel, int total)
        {
            var savedTables = new List<string> {
                    "SecurityBookings", "SecurityActivityActitvityLog", "Securities"
            };
            var eocLogModel = new PublishActivityLogModel();
            LogData log = new();
            log.eocRunId = requestModel.eocRunId;
            log.eocRunName = requestModel.eocRunName;
            log.stageId = requestModel.stageId;
            log.stageName = requestModel.stageName;
            log.activityId = requestModel.activityId;
            log.activityName = requestModel.activityName;
            log.module = requestModel.module;
            log.branchCode = requestModel.branchCode;
            log.branchName = requestModel.branchName;
            log.impactedDatabaseTables = savedTables;
            log.logLevel = "Info";
            log.logMessage = "No Record found";
            log.timeStamp = DateTime.UtcNow.ToString();
            log.totalNumberOfStages = requestModel.totalNumberOfStages;
            log.totalNumberOfActivities = requestModel.totalNumberOfActivities;
            log.sortCode = requestModel.sortCode;
            log.totalCount = 1;
            log.totalFailed = 0;
            log.totalSuccessful = 1;
            log.hasActivityRunEnded = true;
            log.isRetry = requestModel.isRetry;
            eocLogModel.logData.Add(log);

            await PublishEocLog(eocLogModel);
        }

        public async Task PublishNoRecordEocLogSecuritySell(EocRequestModel requestModel, int total)
        {
            var savedTables = new List<string> {
                    "SecurityPurchase"
            };
            var eocLogModel = new PublishActivityLogModel();
            LogData log = new();
            log.eocRunId = requestModel.eocRunId;
            log.eocRunName = requestModel.eocRunName;
            log.stageId = requestModel.stageId;
            log.stageName = requestModel.stageName;
            log.activityId = requestModel.activityId;
            log.activityName = requestModel.activityName;
            log.module = requestModel.module;
            log.branchCode = requestModel.branchCode;
            log.branchName = requestModel.branchName;
            log.impactedDatabaseTables = savedTables;
            log.logLevel = "Info";
            log.logMessage = "No Security has matured with left overs";
            log.timeStamp = DateTime.UtcNow.ToString();
            log.totalNumberOfStages = requestModel.totalNumberOfStages;
            log.totalNumberOfActivities = requestModel.totalNumberOfActivities;
            log.sortCode = requestModel.sortCode;
            log.totalCount = 1;
            log.totalFailed = 0;
            log.totalSuccessful = 1;
            log.hasActivityRunEnded = true;
            log.activityStatus = "Successful";
            log.isRetry = requestModel.isRetry;
            eocLogModel.logData.Add(log);

            await PublishEocLog(eocLogModel);
        }

        public async Task PublishEocLog(PublishActivityLogModel model)
        {
            try
            {
                var baseUrl = Environment.GetEnvironmentVariable(EnvNames.EocUrl);
                var url = $"{baseUrl}/api/v1/eoc-activity-log/publish";

                var payload = JsonSerializer.Serialize(model);
                _logger.LogInformation($"Publish EOC Payload: {payload}");

                var result = await _client.PostData<PublishAcivityLogResponse>(model, url, null);
                var respone = JsonSerializer.Serialize(result);
                _logger.LogInformation($"Publish EOC Payload: {respone}");

                if (result.status == false)
                    _logger.LogWarning("EOC not published: ," + result.message);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, ex.Message, ex.Message ?? ex.InnerException?.Message, "An internal error occurred, Eoc failed to publish");
            }
        }

        /// <summary>
        /// To publish the EOC log when 
        /// =>the activity is completed for failed or successful activities
        /// =>no record is found for the activity
        /// =>the activity is initiated, this is used to track the count of activities and stages
        /// =>PublishFirstEocLogSecuritySell
        /// </summary>
        public async Task PublishEocActivityLog(EocActivityLogModel model)
        {
            try
            {
                var totalSuccessful = model.TotalSuccessful;
                var totalFailed = model.TotalFailed;
                if (model.HasActivityRunEnded && model.IsSuccess && totalSuccessful == 0 && totalFailed == 0)
                {
                    totalSuccessful = 1;
                }

                var log = new LogData
                {
                    eocRunId = model.RequestModel.eocRunId,
                    eocRunName = model.RequestModel.eocRunName,
                    stageId = model.RequestModel.stageId,
                    stageName = model.RequestModel.stageName,
                    activityId = model.RequestModel.activityId,
                    activityName = model.RequestModel.activityName,
                    activityStatus = model.IsSuccess ? "Successful" : "Failed",
                    module = model.RequestModel.module,
                    branchCode = model.RequestModel.branchCode,
                    branchName = model.RequestModel.branchName,
                    impactedDatabaseTables = model.ImpactedDatabaseTables,
                    logLevel = model.LogLevel == "Information" ? "Info" : model.LogLevel,
                    logMessage = model.LogMessage,
                    logObjects = model.LogObjects,
                    timeStamp = DateTime.UtcNow.ToString(),
                    totalNumberOfStages = model.RequestModel.totalNumberOfStages,
                    totalNumberOfActivities = model.RequestModel.totalNumberOfActivities,
                    sortCode = model.RequestModel.sortCode,
                    //totalSuccessful = model.TotalSuccessful,
                    //totalFailed = model.TotalFailed,
                    //totalCount = model.TotalSuccessful + model.TotalFailed,
                    totalSuccessful = totalSuccessful,
                    totalFailed = totalFailed,
                    totalCount = totalSuccessful + totalFailed,
                    hasActivityRunEnded = model.HasActivityRunEnded,
                    isRetry = model.RequestModel.isRetry,
                };

                var eocLogModel = new PublishActivityLogModel();

                eocLogModel.logData.Add(log);

                await _eodAuditLogService.AuditLogEODValues(log.eocRunId.ToString() ?? "", log, model.Errors, model.AuditLogToken);
                await PublishEocLog(eocLogModel);
            }
            catch (Exception ex)
            {
                _logger.LogError($"PublishEocLogInterest Error:  {ex}");
            }
        }

    }
}



//public async Task PublishEocLogCouponPayment(EocRequestModel requestModel, InvestmentBooking booking, InvestmentProduct? product, decimal? couponAmount, bool isSuccess, bool isLastActivity, string errors, string message, string auditLogToken)
//{
//    var savedTables = new List<string> {
//            "InvestmentBookings", "InvestmentBookingActitvityLog", "SecurityPurchase"
//        };
//    var logObjects = new List<LogObject>();
//    //if (product == null)
//    //{
//    //    _logger.Warning("EOC Logging - activity failed: product not attached to this booking");
//    //    errors += "activity failed: product not attached to this booking; ";
//    //}
//    var accountMapping = product
//           .MoneyMarketProductGlMapping.Find(c => c.MoneyMarketGlType == MoneyMarketGlType.UponCouponPayment);
//    var couponaccount = accountMapping.LedgerEntryMappings.FirstOrDefault().LedgerEntries.FirstOrDefault();
//    var logObj = new LogObject
//    {
//        accountNumber = booking.CustomerAccount,
//        calculatedInterest = couponAmount != null ? couponAmount.Value : null,
//        amountToAccrue = couponAmount != null ? couponAmount.Value : null,
//        interestAccrualLedgerCode = couponaccount?.LedgerCode ?? null,
//        reasonForFailure = errors,
//        interestExpenseLedgerCode = couponaccount?.LedgerCode ?? null
//    };
//    logObjects.Add(logObj);
//    var eocLogModel = new PublishActivityLogModel();

//    LogData log = new();
//    log.eocRunId = requestModel.eocRunId;
//    log.eocRunName = requestModel.eocRunName;
//    log.stageId = requestModel.stageId;
//    log.stageName = requestModel.stageName;
//    log.activityId = requestModel.activityId;
//    log.activityName = requestModel.activityName;
//    log.module = requestModel.module;
//    log.branchCode = requestModel.branchCode;
//    log.branchName = requestModel.branchName;
//    log.impactedDatabaseTables = savedTables;
//    log.logLevel = "Info";
//    log.logMessage = message;
//    log.logObjects = logObjects;
//    log.timeStamp = DateTime.UtcNow.ToString();
//    log.totalNumberOfStages = requestModel.totalNumberOfStages;
//    log.totalNumberOfActivities = requestModel.totalNumberOfActivities;
//    log.sortCode = log.sortCode;
//    log.totalSuccessful = isSuccess == true ? 1 : 0;
//    log.totalFailed = isSuccess == true ? 0 : 1;
//    log.hasActivityRunEnded = isLastActivity;
//    log.isRetry = requestModel.isRetry;
//    if (isSuccess)
//    {
//        log.activityStatus = "Successful";
//    }
//    else
//    {
//        log.activityStatus = "Failed";
//    }
//    eocLogModel.logData.Add(log);

//    await _eodAuditLogService.AuditLogEODValues(log.eocRunId.ToString() ?? "", log, errors, auditLogToken);

//    await _eocLogService.PublishEocLog(eocLogModel);

//    //if (log.hasActivityRunEnded == true)
//    //{
//    //    await PostEocAccruralNotifier(log);
//    //}
//}


//public async Task PublishEocLogMaturity(EocRequestModel requestModel, InvestmentBooking booking, InvestmentProduct? product, decimal? interest, bool isSuccess, bool isLastActivity, string errors, string message, string auditLogToken)
//{
//    var savedTables = new List<string> {
//            "InvestmentBookings", "InvestmentBookingActitvityLog"
//        };
//    var logObjects = new List<LogObject>();
//    if (product == null)
//    {
//        _logger.Warning("EOC Logging - activity failed: product not attached to this booking");
//        errors += "activity failed: product not attached to this booking; ";
//    }
//    var logObj = new LogObject
//    {
//        accountNumber = booking?.AccountforLiquidation,
//        calculatedInterest = interest != null ? interest.Value : null,
//        amountToAccrue = interest != null ? interest.Value : null,
//        interestAccrualLedgerCode = product?.InterestAccount ?? null,
//        reasonForFailure = errors,
//        interestExpenseLedgerCode = product?.ExpenseAccount ?? null,
//    };
//    logObjects.Add(logObj);
//    var eocLogModel = new PublishActivityLogModel();

//    LogData log = new();
//    log.eocRunId = requestModel.eocRunId;
//    log.eocRunName = requestModel.eocRunName;
//    log.stageId = requestModel.stageId;
//    log.stageName = requestModel.stageName;
//    log.activityId = requestModel.activityId;
//    log.activityName = requestModel.activityName;
//    log.module = requestModel.module;
//    log.branchCode = requestModel.branchCode;
//    log.branchName = requestModel.branchName;
//    log.impactedDatabaseTables = savedTables;
//    log.logLevel = "Info";
//    log.logMessage = $"{booking?.InvestmentId},  {message}";
//    log.logObjects = logObjects;
//    log.activityStatus = "Successful";
//    log.timeStamp = DateTime.UtcNow.ToString();
//    log.totalNumberOfStages = requestModel.totalNumberOfStages;
//    log.totalNumberOfActivities = requestModel.totalNumberOfActivities;
//    log.sortCode = requestModel.sortCode;
//    log.totalSuccessful = isSuccess == true ? 1 : 0;
//    log.totalFailed = isSuccess == true ? 0 : 1;
//    log.isRetry = requestModel.isRetry;
//    if (isSuccess)
//    {
//        log.activityStatus = "Successful";
//    }
//    else
//    {
//        log.activityStatus = "Failed";
//    }
//    log.hasActivityRunEnded = isLastActivity;
//    eocLogModel.logData.Add(log);

//    await _eodAuditLogService.AuditLogEODValues(log.eocRunId.ToString() ?? "", log, errors, auditLogToken);

//    await _eocLogService.PublishEocLog(eocLogModel);

//    //if (log.hasActivityRunEnded == true)
//    //{
//    //    await PostEocAccruralNotifier(log);
//    //}
//}