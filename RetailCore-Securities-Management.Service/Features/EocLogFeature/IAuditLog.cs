using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using RetailCore_Securities_Management.Domain.Models;

namespace RetailCore_Securities_Management.Service.Features.EocLogFeature
{
    public interface IAuditLog
    {
        Task Add(AppUser user, string token, string ActionStatus, string Reason, string endPointName, string newValuesJson, string oldValuesJson, string userActivityType, string MicroserviceName, string ModuleId, bool? isSecurity = false);
    }
}
