using Excel.FinancialFunctions;
using Securities.Functions.Features.Bonds;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Securities.Functions.Features.ThirdPartySettlement
{
    public class DealSlipCalculator
    {
        public static decimal IncomeorLossAmount(decimal totalPurchase, decimal totalSale)
        {
            var incomeOrLoss = totalSale - totalPurchase;
            return Math.Round(incomeOrLoss, 2);
        }

        public static decimal CommissionAmount(decimal totalSale, decimal rate = 0.02m)
        {
            var commissionAmount = (rate/100) * totalSale;
            return Math.Round(commissionAmount, 2);
        }

        public static decimal FmdqorSecCharge(decimal totalSale, decimal rate = 0.05375m)
        {
            var fmdqorSec = (rate / 100) * totalSale;
            return Math.Round(fmdqorSec, 2);
        }
    }
}
