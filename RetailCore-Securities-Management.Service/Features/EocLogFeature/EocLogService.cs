using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;

namespace RetailCore_Securities_Management.Service.Features.EocLogFeature
{
    public class EocLogService : IEocLogService
    {

        private readonly IEodAuditLogService _eodAuditLogService;
        private readonly IEocLogService _eocLogService;
        private readonly ILogger<AuditLogService> _logger;

        public EocLogService(IEodAuditLogService eodAuditLogService, ILogger<AuditLogService> logger, IEocLogService eocLogService)
        {
            _eodAuditLogService = eodAuditLogService;
            _eocLogService = eocLogService;
            _logger = logger;
        }
        public async Task PublishFirstEocLog(EocRequestModel requestModel, int total, string auditLogToken)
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
            log.logMessage = "Start Daily Interest Accrural";
            log.timeStamp = DateTime.UtcNow.ToString();
            log.totalNumberOfStages = requestModel.totalNumberOfStages;
            log.totalNumberOfActivities = requestModel.totalNumberOfActivities;

            log.sortCode = requestModel.sortCode;
            log.totalCount = total;
            log.activityStatus = "Initiated";
            log.isRetry = requestModel.isRetry;

            eocLogModel.logData.Add(log);

            await _eodAuditLogService.AuditLogEODValues(log.eocRunId.ToString() ?? "", log, "", auditLogToken);

            await _eocLogService.PublishEocLog(eocLogModel);
        }

        //public async Task PublishEocLogInterest(EocRequestModel requestModel, InvestmentBooking booking, InvestmentProduct? product, decimal? dailyInterest, bool isSuccess, bool isLastActivity, string message, string auditLogToken)
        //{
        //    isLastActivity = false;
        //    try
        //    {
        //        var savedTables = new List<string> {
        //            "InvestmentBookings", "InvestmentBookingActitvityLog"
        //        };
        //        var logObjects = new List<LogObject>();
        //        var errors = "";
        //        if (product == null)
        //        {
        //            _logger.Warning("EOC Logging - activity failed: product not attached to this booking");
        //            errors += "activity failed: product not attached to this booking; ";
        //        }
        //        var logObj = new LogObject
        //        {
        //            accountNumber = booking.CustomerAccount ?? null,
        //            calculatedInterest = dailyInterest != null ? dailyInterest.Value : null,
        //            amountToAccrue = dailyInterest != null ? dailyInterest.Value : null,
        //            interestAccrualLedgerCode = product?.InterestAccount ?? null,
        //            reasonForFailure = errors,
        //            interestExpenseLedgerCode = product?.ExpenseAccount ?? null,

        //        };
        //        logObjects.Add(logObj);
        //        var eocLogModel = new PublishActivityLogModel();

        //        LogData log = new();
        //        log.eocRunId = requestModel.eocRunId;
        //        log.eocRunName = requestModel.eocRunName;
        //        log.stageId = requestModel.stageId;
        //        log.stageName = requestModel.stageName;
        //        log.activityId = requestModel.activityId;
        //        log.activityName = requestModel.activityName;
        //        log.activityStatus = "Successful";
        //        log.module = requestModel.module;
        //        log.branchCode = requestModel.branchCode;
        //        log.branchName = requestModel.branchName;
        //        log.impactedDatabaseTables = savedTables;
        //        log.logLevel = "Info";
        //        log.logMessage = message;
        //        log.logObjects = logObjects;
        //        log.timeStamp = DateTime.UtcNow.ToString();
        //        log.totalNumberOfStages = requestModel.totalNumberOfStages;
        //        log.totalNumberOfActivities = requestModel.totalNumberOfActivities;
        //        log.sortCode = requestModel.sortCode;
        //        log.totalSuccessful = isSuccess == true ? 1 : 0;
        //        log.totalFailed = isSuccess == true ? 0 : 1;
        //        log.hasActivityRunEnded = isLastActivity;
        //        log.isRetry = requestModel.isRetry;

        //        if (isSuccess)
        //        {
        //            log.activityStatus = "Successful";
        //        }
        //        else
        //        {
        //            log.activityStatus = "Failed";
        //        }

        //        eocLogModel.logData.Add(log);

        //        await _eodAuditLogService.AuditLogEODValues(log.eocRunId.ToString() ?? "", log, errors, auditLogToken);

        //        await _eocLogService.PublishEocLog(eocLogModel);
        //    }
        //    catch (Exception ex)
        //    {

        //        _logger.LogError($"PublishEocLogInterest Error:  {ex}");
        //    }
        //}
        public async Task PublishEocLogNoRecord(EocRequestModel requestModel, SecurityAmortization booking, decimal? dailyInterest, bool isSuccess, bool isLastActivity, string message, string auditLogToken)
        {
            isLastActivity = false;
            try
            {
                var savedTables = new List<string> {
                    "InvestmentBookings", "InvestmentBookingActitvityLog"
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

                await _eocLogService.PublishEocLog(eocLogModel);
            }
            catch (Exception ex)
            {

                _logger.LogError($"PublishEocLogInterest Error:  {ex}");
            }
        }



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

            await _eocLogService.PublishEocLog(eocLogModel);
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

            await _eocLogService.PublishEocLog(eocLogModel);

            //if (log.hasActivityRunEnded == true)
            //{
            //    await PostEocAccruralNotifier(log);
            //}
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

        public async Task PublishNoRecordEocLogCouponPayment(EocRequestModel requestModel, int total)
        {
            var savedTables = new List<string> {
                    "InvestmentBookings", "InvestmentBookingActitvityLog", "SecurityPurchase"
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
            log.logMessage = "No Coupons found";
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

            await _eocLogService.PublishEocLog(eocLogModel);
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

            await _eocLogService.PublishEocLog(eocLogModel);
        }

        public Task PublishEocLog(PublishActivityLogModel model)
        {
            throw new NotImplementedException();
        }
    }
}
