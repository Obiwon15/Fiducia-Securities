using Microsoft.AspNetCore.Authorization;
using RetailCore_Securities_Management.Api.Exceptions;
using RetailCore_Securities_Management.Service.Features.PermissionFeature;
using System.Security.Claims;

namespace RetailCore_Securities_Management.Api.Middlewares
{
    public class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
    {
        private readonly IPermissionService _permissionService;

        public PermissionAuthorizationHandler(IPermissionService permissionService)
        {
            _permissionService = permissionService;
        }

        protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
        {
            var userId = context?.User?.Claims?.FirstOrDefault(c => c.Type == ClaimTypes.NameIdentifier)?.Value;
            var token = context?.User?.Claims?.FirstOrDefault(c => c.Type == ClaimTypes.UserData)?.Value;
            bool isSuperAdmin = bool.Parse(context?.User?.Claims?.FirstOrDefault(c => c.Type == "is_super")?.Value ?? "False");
            if (string.IsNullOrEmpty(token))
            {
                throw new UnauthorizedAccessException("You must be logged in to perform this action");
            }
            var haspermisson = await _permissionService.HasPermission(requirement.Permission, token, userId, isSuperAdmin);
            if (haspermisson)
            {
                context?.Succeed(requirement);
            }
            else
            {
                throw new PermissionException("You are not authorized to perform this action");
            }

        }
    }
}
