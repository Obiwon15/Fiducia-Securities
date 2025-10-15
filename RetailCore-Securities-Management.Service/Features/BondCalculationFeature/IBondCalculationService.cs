using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model;

namespace RetailCore_Securities_Management.Service.Features.BondCalculationFeature
{
    public interface IBondCalculationService
    {
        AppResponse<CalcInvestmentBondResponse> AllBondCalc(CalcInvestmentBondModel model, bool isSystem = false);

        Task<AppResponse<bool>> TestJournalEntries(AppUser user, decimal faceValue, decimal consideration, decimal price, decimal mtmAdjustment,
            decimal couponRate, decimal position, decimal currentDsPrAmt,
            DateOnly valueDate, DateOnly maturityDate, string token);

        Task<AppResponse<int>> CalculateTenor(CalTenorRequest model);
    }
}
