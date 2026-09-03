using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.DiscountCalculationFeature.cs.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.DiscountCalculationFeature.cs
{
    public interface IDiscountCalculatorService
    {
        AppResponse<DiscountCalcPNResponse> All_PN_Calculation(DiscountCalcPNModel model, bool isSysytem = false);
        AppResponse<DiscountCalcNTBResponse> All_NTB_Calculation(DiscountCalcNTBModel model, bool isSystem = false);
        AppResponse<DiscountCalcResponse> AllTreasuryBillCalculation(DiscountCalcModel model, bool isSystem = false);
    }
}
