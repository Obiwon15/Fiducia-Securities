using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Util;

namespace RetailCore_Securities_Management.Service.Features.EocLogFeature
{
    public class AuditLogService : IAuditLog
    {
        private readonly IHttpContextAccessor _httpContextAccessor;

        private readonly IHttpHelper _client;

        private readonly Serilog.ILogger _logger;

        private readonly IClientInfoService _clientInfoService;

        public AuditLogService(IHttpHelper client, IHttpContextAccessor httpContextAccessor, Serilog.ILogger logger, IClientInfoService clientInfoService)
        {
            _client = client;
            _httpContextAccessor = httpContextAccessor;
            _logger = logger;
            _clientInfoService = clientInfoService;
        }
        public async Task Add(AppUser user, string token, string ActionStatus, string Reason,
                                                string endPointName, string newValuesJson, string oldValuesJson,
                                                string userActivityType, string MicroserviceName, string ModuleId, bool? isSecurity = false)
        {
            try
            {
                var action = userActivityType == AuditActivityType.DATA_ADDED.ToString() ? "Create" :
                    userActivityType == AuditActivityType.DATA_CHANGED.ToString() ? "Edit" :
                    userActivityType == AuditActivityType.DATA_REMOVED.ToString() ? "Delete" :
                    userActivityType == AuditActivityType.DATA_VIEWED.ToString() ? "View" :
                    userActivityType == AuditActivityType.CREATE.ToString() ? "Create" :
                    userActivityType == AuditActivityType.DRAFT.ToString() ? "Draft" :
                    userActivityType == AuditActivityType.MODIFY.ToString() ? "Modify" :
                    userActivityType == AuditActivityType.BOOK.ToString() ? "Book" :
                    userActivityType == AuditActivityType.DEACTIVATE.ToString() ? "Deactivate" :
                    userActivityType == AuditActivityType.REACTIVATE.ToString() ? "Reactivate" :
                    userActivityType == AuditActivityType.APPROVE.ToString() ? "Approve" :
                    userActivityType == AuditActivityType.VIEW.ToString() ? "View" :
                    userActivityType == AuditActivityType.REJECT.ToString() ? "Reject" :
                    userActivityType == AuditActivityType.EOD.ToString() ? "Eod" :
                    userActivityType == AuditActivityType.LIQUIDATE.ToString() ? "Liquidate" : "";

                var auditValues = new AuditLogRequestModel();

                if (newValuesJson != null)
                {
                    auditValues = PopulateModuleInfo(newValuesJson, ModuleId, isSecurity);
                }

                var oldAuditValuesJSON = "";
                var newAuditValuesJSON = "";
                if (action != "View")
                {
                    oldAuditValuesJSON = auditValues.oldValuesJson;
                    newAuditValuesJSON = auditValues.newValuesJson;
                }

                AuditLogRequestModel log = new AuditLogRequestModel();
                log.auditID = 12345678;
                log.action = action;
                log.sourceIP = _clientInfoService.IpAddress;
                log.roleId = user?.TenantId;
                log.fullName = user?.FullName;
                log.userActivityType = userActivityType;
                log.microserviceName = MicroserviceName;
                log.endpointName = endPointName;
                log.oldValuesJson = oldAuditValuesJSON;
                log.payloadCreatedDate = DateTime.UtcNow;
                log.newValuesJson = newAuditValuesJSON;
                log.affectedColumns = "";
                log.role = user?.UserRoles;
                log.userName = user?.FullName;
                log.userID = user?.UserId;
                log.createdDate = DateTime.UtcNow;
                log.ipAddress = _clientInfoService.IpAddress;

                log.branchCode = user?.BranchCode;
                log.location = user?.BranchName;
                log.branchName = user?.BranchName;
                log.clientInfo = _clientInfoService.UserAgent;
                log.actionStatus = ActionStatus;
                if (!string.IsNullOrEmpty(user?.LoginTime))
                {
                    log.lastLogin = DateTime.Parse(user?.LoginTime);
                }
                log.sessionID = user?.SessionId;
                log.module = MicroserviceName;
                log.moduleID = ModuleId;
                log.timestamp = DateTime.UtcNow;
                log.productId = auditValues.productId;
                log.productName = auditValues.productName;
                log.productType = auditValues.productType;
                log.investmentEntryInformation = auditValues.investmentEntryInformation;
                log.investmentProduct = auditValues.investmentProduct;
                log.investmentAmount = auditValues.investmentAmount;
                log.debitAccountLedger = auditValues.debitAccountLedger;
                log.creditAccountLedger = auditValues.creditAccountLedger;
                log.eocRunInformation = auditValues.eocRunInformation;
                log.eocRunLog = auditValues.eocRunLog;
                log.loanAmount = "0";
                log.reasonForFailure = auditValues.reasonForFailure;

                var baseUrl = Environment.GetEnvironmentVariable(EnvNames.AuditLogUrl);
                var url = $"{baseUrl}/api/v1/auditlog/create-audit-request";
                Task.Run(() =>
                {
                    _client.PostData<AuditLogResponse>(log, url, token);
                });

            }
            catch (Exception error)
            {
                _logger.Error(error, error.Message ?? error.InnerException?.Message, "An internal error occurred, audit log failed to create");
            }
        }
        private AuditLogRequestModel PopulateModuleInfo(string auditValues, string module, bool? isSecurity)
        {
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            var dersAuditValues = new AuditLogDTO();
            var productInfo = new AuditLogRequestModel();

            switch (module)
            {
                           
                case "eoc-processing":
                    dersAuditValues = JsonSerializer.Deserialize<AuditLogDTO>(auditValues, options);
                    productInfo = new AuditLogRequestModel
                    {
                        eocRunInformation = dersAuditValues.eocRunInformation,
                        eocRunLog = JsonSerializer.Serialize<LogData>(dersAuditValues.eodLog, options),
                        reasonForFailure = dersAuditValues.reasonForFailure,
                    };
                    return productInfo;

            }
            return new AuditLogRequestModel();
        }
    }
}
