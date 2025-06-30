using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices.Marshalling;
using System.Text;
using System.Threading.Tasks;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;

namespace RetailCore_Securities_Management.Service.Features.EocLogFeature
{
    public interface IEocLogService
    {
        Task PublishEocLog(PublishActivityLogModel model);
        Task PublishFirstEocLog(EocRequestModel requestModel, int total, string auditLogToken, string logMessage);
        Task PublishEocLogNoRecord(EocRequestModel requestModel, SecurityAmortization booking, decimal? dailyInterest, bool isSuccess, bool isLastActivity, string message, string auditLogToken);
        Task PublishFirstEocLogSecuritySell(EocRequestModel requestModel, int total, string auditLogToken);
        Task PublishEocLogSecuritySell(EocRequestModel requestModel, bool isSuccess, bool isLastActivity, string errors, string message, string auditLogToken);
        Task PublishEocLogSecurityAmortization(EocRequestModel requestModel, SecurityAmortization booking, decimal? dailyInterest,
            bool isSuccess, bool isLastActivity, string message, string auditLogToken, string interestAccrualLedgerCode, string interestExpenseLedgerCode);
        Task PublishNoRecordEocLog(EocRequestModel requestModel, int total);

        //Task EocRunAccrualNotifier(UpdateActivityRunStatus model);

    }
}
