using RetailCore_Securities_Management.Domain.Common;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices.Models
{
    public class VerifyPortfolioCategoryModel
    {
        public Portfolio_Type_Category Category { get; set; }
        public Portfolio_Type_Sub_Category Sub_Category { get; set; }
        public Guid? Id { get; set; }

    }
}
