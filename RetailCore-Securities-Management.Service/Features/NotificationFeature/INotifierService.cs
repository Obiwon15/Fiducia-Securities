using RetailCore_Securities_Management.Domain.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.NotificationFeature
{
    public interface INotifierService
    {
        Task<string> GetPendingRequestSummary(AppUser user, string token);
    }
}
