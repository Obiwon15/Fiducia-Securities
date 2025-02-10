using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models
{
    public class DeactivationRequestModel
    {
        public Guid ProductId { get; set; }
        public string Reason { get; set; }
        public string Url { get; set; }
        public string RecentlyUpdatedMeta { get; set; }
    }
}
