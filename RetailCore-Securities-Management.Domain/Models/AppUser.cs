using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Models
{
    public class AppUser : ClaimsPrincipal
    {
        public AppUser(ClaimsPrincipal principal) : base(principal)
        {

        }

        public string UserId
        {
            get
            {
                if (!(Identity is ClaimsIdentity identity))
                    return null;
                var claim = Claims.FirstOrDefault(c => c.Type == ClaimTypes.NameIdentifier);
                return claim?.Value;
            }

        }

        public string FullName
        {
            get
            {
                if (!(Identity is ClaimsIdentity identity))
                    return null;
                var claim = Claims.FirstOrDefault(c => c.Type == ClaimTypes.Name);
                return claim?.Value;
            }

        }

        public string Is_Super
        {
            get
            {
                if (!(Identity is ClaimsIdentity identity))
                    return null;

                if (FullName.ToLower() == "Admin AppQuest".ToLower())
                {
                    return "False";
                }
                var claim = Claims.FirstOrDefault(c => c.Type == "is_super");
                return claim?.Value;
            }

        }



        public string Branch
        {
            get
            {
                if (!(Identity is ClaimsIdentity identity))
                    return null;
                var claim = Claims.FirstOrDefault(c => c.Type == "branch");
                return claim?.Value;
            }

        }

        public string LoginTime
        {
            get
            {
                if (!(Identity is ClaimsIdentity identity))
                    return null;
                var claim = Claims.FirstOrDefault(c => c.Type == "login_time");
                return claim?.Value;
            }
        }

        public string TenantId
        {
            get
            {
                if (!(Identity is ClaimsIdentity identity))
                    return null;
                var claim = Claims.FirstOrDefault(c => c.Type == "tenant_id");
                return claim?.Value;
            }
        }

        public string UserRoles
        {
            get
            {
                if (!(Identity is ClaimsIdentity identity))
                    return null;
                var claim = Claims.FirstOrDefault(c => c.Type == "roles");
                return claim?.Value;
            }
        }

        public string SessionId
        {
            get
            {
                if (!(Identity is ClaimsIdentity identity))
                    return null;
                var claim = Claims.FirstOrDefault(c => c.Type == "session_id");
                return claim?.Value;
            }
        }

        public string BranchName
        {
            get
            {
                if (!(Identity is ClaimsIdentity identity))
                    return null;
                var claim = Claims.FirstOrDefault(c => c.Type == "branch_name");
                return claim?.Value;
            }
        }

        public string BranchCode
        {
            get
            {
                if (!(Identity is ClaimsIdentity identity))
                    return null;
                var claim = Claims.FirstOrDefault(c => c.Type == "branch_code");
                return claim?.Value;
            }
        }

        public string Department
        {
            get
            {
                if (!(Identity is ClaimsIdentity identity))
                    return null;
                var claim = Claims.FirstOrDefault(c => c.Type == "department");
                return claim?.Value;
            }
        }


    }
}
