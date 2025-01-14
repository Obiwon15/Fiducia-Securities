using RetailCore_Securities_Management.Domain.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.PermissionFeature
{
    public interface IPermissionService
    {
        Task<List<PermissionModel>> GetUsersPermissions(string token, string userId, bool isSuperAdmin = false);
        Task<bool> HasPermission(string permission, string token, string userId, bool isSuperAdmin = false);
    }
}
