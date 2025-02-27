using RetailCore_Securities_Management.Domain.Common;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature.Model
{
    public class VerifyCustomerPortfolioModel
    {
        public string FirstName { get; set; }
        public string LastName { get; set; }
        public Guid? Id { get; set; }
    }
}
