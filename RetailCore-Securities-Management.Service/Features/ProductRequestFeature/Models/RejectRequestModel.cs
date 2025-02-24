using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models
{
    public class RejectRequestModel
    {
        public RejectRequestModel(string reason)
        {
            Reason = reason;
        }
        public string Reason { get; set; }
        public BasicUserInfo RouteTo { get; set; }
        public string RecentlyUpdatedMeta { get; set; }
    }

    public class BasicUserInfo
    {
        public Guid? UserId { get; set; }
        public string FullName { get; set; }
        public string Email { get; set; }
    }
}
