using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.DiscountCalculationFeature.cs.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.ThirdPartySettlementFeature
{
    public interface IDealSlipService
    {
        AppResponse<DealSlipResponse> DealSlipCalculation(DealSlipModel model);
    }
}
