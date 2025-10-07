using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model;
using RetailCore_Securities_Management.Service.Features.DiscountCalculationFeature.cs.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.BondCalculationFeature
{
    public interface IBondCalculationService
    {
        AppResponse<CalcInvestmentBondResponse> AllBondCalc(CalcInvestmentBondModel model, bool isSystem = false);

        Task<AppResponse<bool>> TestJournalEntries(AppUser user, decimal faceValue, decimal consideration, decimal price, decimal mtmAdjustment,
            decimal couponRate, decimal position, decimal currentDsPrAmt,
            DateOnly valueDate, DateOnly maturityDate, string token);
    }
}
