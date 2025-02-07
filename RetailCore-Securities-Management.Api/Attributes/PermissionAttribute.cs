using Microsoft.AspNetCore.Authorization;

namespace RetailCore_Securities_Management.Api.Attributes
{
    public class PermissionAttribute : AuthorizeAttribute
    {
        public PermissionAttribute(string permission) : base(policy: permission)
        {

        }
    }
}
