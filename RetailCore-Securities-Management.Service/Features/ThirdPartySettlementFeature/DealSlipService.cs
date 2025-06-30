using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.DiscountCalculationFeature.cs.Models;
using Securities.Functions.Features.ThirdPartySettlement;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.ThirdPartySettlementFeature
{
    public class DealSlipService : IDealSlipService 
    {
        public AppResponse<DealSlipResponse> DealSlipCalculation(DealSlipModel model) 
        {
            decimal incomeOrLoss = 0m;
            decimal commissionAmount = 0m;
            decimal fmdqorSec = 0m;

            if(model.TotalPurchase != null)
            {
                incomeOrLoss = DealSlipCalculator.IncomeorLossAmount(model.TotalPurchase.Value, model.TotalSale);
            }
            if (model.CommissionRate != null)
            {
                commissionAmount = DealSlipCalculator.CommissionAmount(model.TotalSale, model.CommissionRate.Value);
            }
            if (model.FmdqorSecRate != null)
            {
                fmdqorSec = DealSlipCalculator.FmdqorSecCharge(model.TotalSale, model.FmdqorSecRate.Value);
            }

            var result = new DealSlipResponse
            {
                IncomeOrLoss = Math.Round(incomeOrLoss, 2),
                CommissionAmount = Math.Round(commissionAmount, 2),
                FmdqorSecCharge = Math.Round(fmdqorSec, 2),
            };
            return new AppResponse<DealSlipResponse>(result, "Success");
        }

    }
}
