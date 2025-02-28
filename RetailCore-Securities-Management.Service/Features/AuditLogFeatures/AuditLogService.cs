using Microsoft.Extensions.Logging;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.AuditLogFeatures.Models;
using RetailCore_Securities_Management.Service.Util;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.AuditLogFeatures
{
    public class AuditLogService
    {
        private readonly IHttpHelper _client;
        private readonly ILogger<AuditLogService> _logger;
        private readonly IClientInfoService _clientInfoService;
        private readonly JsonSerializerOptions _jsonOptions;
        private readonly string _auditLogUrl;
        private static readonly Dictionary<string, string> _actionMap = new()
        {
            { AuditActivityType.DATA_ADDED.ToString(), "Create" },
            { AuditActivityType.DATA_CHANGED.ToString(), "Edit" },
            { AuditActivityType.DATA_REMOVED.ToString(), "Delete" },
            { AuditActivityType.DATA_VIEWED.ToString(), "View" },
            { AuditActivityType.CREATE.ToString(), "Create" },
            { AuditActivityType.DRAFT.ToString(), "Draft" },
            { AuditActivityType.MODIFY.ToString(), "Modify" },
            { AuditActivityType.BOOK.ToString(), "Book" },
            { AuditActivityType.DEACTIVATE.ToString(), "Deactivate" },
            { AuditActivityType.REACTIVATE.ToString(), "Reactivate" },
            { AuditActivityType.APPROVE.ToString(), "Approve" },
            { AuditActivityType.VIEW.ToString(), "View" },
            { AuditActivityType.REJECT.ToString(), "Reject" },
            { AuditActivityType.EOD.ToString(), "Eod" },
            { AuditActivityType.LIQUIDATE.ToString(), "Liquidate" }
        };

        public AuditLogService(
            IHttpHelper client,
            IClientInfoService clientInfoService,
            ILogger<AuditLogService> logger)
        {
            _client = client;
            _clientInfoService = clientInfoService;
            _logger = logger;
            _jsonOptions = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            _auditLogUrl = Environment.GetEnvironmentVariable(EnvNames.AuditLogUrl);
        }

        public async Task Add(
            AppUser user,
            string token,
            string actionStatus,
            string reason,
            string endPointName,
            string newValuesJson,
            string oldValuesJson,
            string userActivityType,
            string microserviceName,
            string moduleId,
            bool? isSecurity = false)
        {
            try
            {
                // Determine the action from activity type using dictionary lookup
                _actionMap.TryGetValue(userActivityType, out string action);
                action ??= string.Empty;

                // Populate module information
                var auditValues = newValuesJson != null
                    ? PopulateModuleInfo(newValuesJson, moduleId, isSecurity)
                    : new AuditLogRequestModel();

                // Determine old and new values JSON
                var (oldAuditValuesJSON, newAuditValuesJSON) = action != "View"
                    ? (auditValues.oldValuesJson, auditValues.newValuesJson)
                    : (string.Empty, string.Empty);

                // Create audit log request
                var log = CreateAuditLogRequest(
                    user,
                    action,
                    userActivityType,
                    microserviceName,
                    endPointName,
                    oldAuditValuesJSON,
                    newAuditValuesJSON,
                    actionStatus,
                    moduleId,
                    auditValues);

                // Send log asynchronously
                var url = $"{_auditLogUrl}/api/v1/auditlog/create-audit-request";
                _ = SendAuditLogAsync(log, url, token);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to create audit log: {ErrorMessage}", ex.Message ?? ex.InnerException?.Message);
            }
        }

        private async Task SendAuditLogAsync(AuditLogRequestModel log, string url, string token)
        {
            try
            {
                await _client.PostData<AuditLogResponse>(log, url, token);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send audit log: {ErrorMessage}", ex.Message ?? ex.InnerException?.Message);
            }
        }

        private AuditLogRequestModel CreateAuditLogRequest(
            AppUser user,
            string action,
            string userActivityType,
            string microserviceName,
            string endPointName,
            string oldAuditValuesJSON,
            string newAuditValuesJSON,
            string actionStatus,
            string moduleId,
            AuditLogRequestModel auditValues)
        {
            var now = DateTime.UtcNow;
            DateTime? lastLogin = null;

            if (!string.IsNullOrEmpty(user?.LoginTime) && DateTime.TryParse(user.LoginTime, out var loginTime))
            {
                lastLogin = loginTime;
            }

            return new AuditLogRequestModel
            {
                auditID = 12345678, // Consider generating a unique ID
                action = action,
                sourceIP = _clientInfoService.IpAddress,
                roleId = user?.TenantId,
                fullName = user?.FullName,
                userActivityType = userActivityType,
                microserviceName = microserviceName,
                endpointName = endPointName,
                oldValuesJson = oldAuditValuesJSON,
                payloadCreatedDate = now,
                newValuesJson = newAuditValuesJSON,
                affectedColumns = string.Empty,
                role = user?.UserRoles,
                userName = user?.FullName,
                userID = user?.UserId,
                createdDate = now,
                ipAddress = _clientInfoService.IpAddress,
                branchCode = user?.BranchCode,
                location = user?.BranchName,
                branchName = user?.BranchName,
                clientInfo = _clientInfoService.UserAgent,
                actionStatus = actionStatus,
                lastLogin = lastLogin,
                sessionID = user?.SessionId,
                module = microserviceName,
                moduleID = moduleId,
                timestamp = now,
                productId = auditValues.productId,
                productName = auditValues.productName,
                productType = auditValues.productType,
                investmentEntryInformation = auditValues.investmentEntryInformation,
                investmentProduct = auditValues.investmentProduct,
                investmentAmount = auditValues.investmentAmount,
                debitAccountLedger = auditValues.debitAccountLedger,
                creditAccountLedger = auditValues.creditAccountLedger,
                eocRunInformation = auditValues.eocRunInformation,
                eocRunLog = auditValues.eocRunLog,
                loanAmount = "0",
                reasonForFailure = auditValues.reasonForFailure
            };
        }

        private AuditLogRequestModel PopulateModuleInfo(string auditValues, string module, bool? isSecurity)
        {
            try
            {
                var dersAuditValues = JsonSerializer.Deserialize<AuditLogDTO>(auditValues, _jsonOptions);

                return module switch
                {
                    "product-factory" => HandleProductFactory(dersAuditValues),
                    "investment-mgt" => HandleInvestmentManagement(dersAuditValues, isSecurity),
                    "eoc-processing" => HandleEocProcessing(dersAuditValues),
                    _ => new AuditLogRequestModel()
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error populating module info: {ErrorMessage}", ex.Message);
                return new AuditLogRequestModel();
            }
        }

        private AuditLogRequestModel HandleProductFactory(AuditLogDTO dersAuditValues)
        {
            var productInfo = new AuditLogRequestModel
            {
                productId = dersAuditValues.productId,
                productName = dersAuditValues.productName,
                productType = dersAuditValues.productType
            };

            if (dersAuditValues.oldInvestmentProduct == null && dersAuditValues.newInvestmentProduct == null)
            {
                var productRequestModel = AddProductRequestModel(dersAuditValues);
                productInfo.oldValuesJson = JsonSerializer.Serialize(productRequestModel.prevProductRequestModel, _jsonOptions);
                productInfo.newValuesJson = JsonSerializer.Serialize(productRequestModel.productRequestModel, _jsonOptions);
            }
            else
            {
                productInfo.oldValuesJson = dersAuditValues.oldInvestmentProduct != null
                    ? JsonSerializer.Serialize(dersAuditValues.oldInvestmentProduct, _jsonOptions)
                    : null;

                productInfo.newValuesJson = dersAuditValues.newInvestmentProduct != null
                    ? JsonSerializer.Serialize(dersAuditValues.newInvestmentProduct, _jsonOptions)
                    : null;
            }

            return productInfo;
        }

        private AuditLogRequestModel HandleInvestmentManagement(AuditLogDTO dersAuditValues, bool? isSecurity)
        {
            var productInfo = new AuditLogRequestModel
            {
                investmentEntryInformation = dersAuditValues.investmentEntryInformation,
                investmentAmount = dersAuditValues.investmentAmount,
                investmentProduct = dersAuditValues.investmentProduct,
                debitAccountLedger = dersAuditValues.debitAccountLedger,
                creditAccountLedger = dersAuditValues.creditAccountLedger,
            };

            if (isSecurity == true)
            {
                HandleSecurityPurchase(dersAuditValues, productInfo);
            }
            else
            {
                HandleInvestmentBooking(dersAuditValues, productInfo);
            }

            return productInfo;
        }

        private void HandleSecurityPurchase(AuditLogDTO dersAuditValues, AuditLogRequestModel productInfo)
        {
            if (dersAuditValues.oldSecurityPurchase == null && dersAuditValues.newSecurityPurchase == null)
            {
                var securityRequestModel = AddSecurityPurchaseRequestModel(dersAuditValues);
                productInfo.oldValuesJson = JsonSerializer.Serialize(securityRequestModel.prevSecurityRequestModel, _jsonOptions);
                productInfo.newValuesJson = JsonSerializer.Serialize(securityRequestModel.securityRequestModel, _jsonOptions);
            }
            else
            {
                productInfo.oldValuesJson = dersAuditValues.oldSecurityPurchase != null
                    ? JsonSerializer.Serialize(dersAuditValues.oldSecurityPurchase, _jsonOptions)
                    : null;

                productInfo.newValuesJson = dersAuditValues.newSecurityPurchase != null
                    ? JsonSerializer.Serialize(dersAuditValues.newSecurityPurchase, _jsonOptions)
                    : null;
            }
        }

        private void HandleInvestmentBooking(AuditLogDTO dersAuditValues, AuditLogRequestModel productInfo)
        {
            if (dersAuditValues.oldInvestmentBooking == null && dersAuditValues.newInvestmentBooking == null)
            {
                var bookingRequestModel = AddBookingRequestModel(dersAuditValues);
                productInfo.oldValuesJson = JsonSerializer.Serialize(bookingRequestModel.prevBookingRequestModel, _jsonOptions);
                productInfo.newValuesJson = JsonSerializer.Serialize(bookingRequestModel.bookingRequestModel, _jsonOptions);
            }
            else
            {
                productInfo.oldValuesJson = dersAuditValues.oldInvestmentBooking != null
                    ? JsonSerializer.Serialize(dersAuditValues.oldInvestmentBooking, _jsonOptions)
                    : null;

                productInfo.newValuesJson = dersAuditValues.newInvestmentBooking != null
                    ? JsonSerializer.Serialize(dersAuditValues.newInvestmentBooking, _jsonOptions)
                    : null;
            }
        }

        private AuditLogRequestModel HandleEocProcessing(AuditLogDTO dersAuditValues)
        {
            return new AuditLogRequestModel
            {
                eocRunInformation = dersAuditValues.eocRunInformation,
                eocRunLog = JsonSerializer.Serialize(dersAuditValues.eodLog, _jsonOptions),
                reasonForFailure = dersAuditValues.reasonForFailure,
            };
        }

        private (InvestmentBookingRequestModel prevBookingRequestModel, InvestmentBookingRequestModel bookingRequestModel)
            AddBookingRequestModel(AuditLogDTO dersAuditValues)
        {
            InvestmentBookingRequestModel prevBookingRequestModel = null;
            InvestmentBookingRequestModel bookingRequestModel = null;

            if (dersAuditValues.prevInvestmentBookingRequest != null)
            {
                var prevMetaInfo = JsonSerializer.Deserialize<object>(dersAuditValues.prevInvestmentBookingRequest.MetaInfo, _jsonOptions);
                prevBookingRequestModel = CreateBookingRequestModel(dersAuditValues.prevInvestmentBookingRequest, prevMetaInfo);
            }

            if (dersAuditValues.investmentBookingRequest != null)
            {
                var metaInfo = JsonSerializer.Deserialize<object>(dersAuditValues.investmentBookingRequest.MetaInfo, _jsonOptions);
                bookingRequestModel = CreateBookingRequestModel(dersAuditValues.investmentBookingRequest, metaInfo);
            }

            return (prevBookingRequestModel, bookingRequestModel);
        }

        private InvestmentBookingRequestModel CreateBookingRequestModel(dynamic request, object metaInfo)
        {
            return new InvestmentBookingRequestModel
            {
                Request = request.Request,
                RequestType = request.RequestType,
                ActionType = request.ActionType,
                InitiatorId = request.InitiatorId,
                InitiatorName = request.InitiatorName,
                RequestStatus = request.RequestStatus,
                MetaInfo = metaInfo,
                InvestmentBookingId = request.InvestmentBookingId,
                LastComment = request.LastComment,
                Reason = request.Reason,
                BookingType = request.BookingType,
            };
        }

        private (SecurityPurchaseRequestModel prevSecurityRequestModel, SecurityPurchaseRequestModel securityRequestModel)
            AddSecurityPurchaseRequestModel(AuditLogDTO dersAuditValues)
        {
            SecurityPurchaseRequestModel prevSecurityRequestModel = null;
            SecurityPurchaseRequestModel securityRequestModel = null;

            if (dersAuditValues.prevSecurityPurchaseRequest != null)
            {
                var prevMetaInfo = JsonSerializer.Deserialize<object>(dersAuditValues.prevSecurityPurchaseRequest.MetaInfo, _jsonOptions);
                prevSecurityRequestModel = CreateSecurityRequestModel(dersAuditValues.prevSecurityPurchaseRequest, prevMetaInfo);
            }

            if (dersAuditValues.securityPurchaseRequest != null)
            {
                var metaInfo = JsonSerializer.Deserialize<object>(dersAuditValues.securityPurchaseRequest.MetaInfo, _jsonOptions);
                securityRequestModel = CreateSecurityRequestModel(dersAuditValues.securityPurchaseRequest, metaInfo);
            }

            return (prevSecurityRequestModel, securityRequestModel);
        }

        private SecurityPurchaseRequestModel CreateSecurityRequestModel(dynamic request, object metaInfo)
        {
            return new SecurityPurchaseRequestModel
            {
                Request = request.Request,
                RequestType = request.RequestType,
                ActionType = request.ActionType,
                InitiatorId = request.InitiatorId,
                InitiatorName = request.InitiatorName,
                RequestStatus = request.RequestStatus,
                MetaInfo = metaInfo,
                SecurityPurchaseId = request.SecurityPurchaseId,
                LastComment = request.LastComment,
                Reason = request.Reason,
                RecentUpdated = request.RecentUpdated,
                RecentlyUpdatedMeta = request.RecentlyUpdatedMeta,
            };
        }

        private (InvestmentProductRequestModel prevProductRequestModel, InvestmentProductRequestModel productRequestModel)
            AddProductRequestModel(AuditLogDTO dersAuditValues)
        {
            InvestmentProductRequestModel prevProductRequestModel = null;
            InvestmentProductRequestModel productRequestModel = null;

            if (dersAuditValues.prevInvestmentProductRequest != null)
            {
                var prevMetaInfo = JsonSerializer.Deserialize<object>(dersAuditValues.prevInvestmentProductRequest.MetaInfo, _jsonOptions);
                prevProductRequestModel = CreateProductRequestModel(dersAuditValues.prevInvestmentProductRequest, prevMetaInfo);
            }

            if (dersAuditValues.investmentProductRequest != null)
            {
                var metaInfo = JsonSerializer.Deserialize<object>(dersAuditValues.investmentProductRequest.MetaInfo, _jsonOptions);
                productRequestModel = CreateProductRequestModel(dersAuditValues.investmentProductRequest, metaInfo);
            }

            return (prevProductRequestModel, productRequestModel);
        }

        private InvestmentProductRequestModel CreateProductRequestModel(dynamic request, object metaInfo)
        {
            return new InvestmentProductRequestModel
            {
                Request = request.Request,
                RequestType = request.RequestType,
                InitiatorId = request.InitiatorId,
                InitiatorName = request.InitiatorName,
                RequestStatus = request.RequestStatus,
                MetaInfo = metaInfo,
                InvestementProductId = request.InvestementProductId,
                LastComment = request.LastComment,
                Reason = request.Reason,
                ProductType = request.ProductType,
                RecentUpdated = request.RecentUpdated,
                RecentlyUpdatedMeta = request.RecentlyUpdatedMeta,
            };
        }
    }
}
