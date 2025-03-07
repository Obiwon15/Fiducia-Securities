using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature.Model
{
    public class ApproveSubAccountModel
    {
        public Guid CustomerPortfolioId { get; set; }
        public Guid SubAccountId { get; set;}
    }
}
