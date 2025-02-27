using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.CustomerPortfolioRequestFeature.Model
{
    public class DeactivationCustomerPortfolioRequestModel
    {
        public Guid CustomerPortfolioId { get; set; }
        public string Reason { get; set; }
        public string Url { get; set; }
        public string RecentlyUpdatedMeta { get; set; }
    }
}
