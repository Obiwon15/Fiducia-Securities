using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices.Models;
using RetailCore_Securities_Management.Service.Util;
using System.ComponentModel.DataAnnotations;

namespace RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices
{
    public partial class PortfolioCategoryService
    {

        private IQueryable<PortfolioCategory> ApplyListFilters(GetPortfolioFilters filter, AppUser user, IQueryable<PortfolioCategory> records)
        {
            records = GenericFilters<PortfolioCategory>
                     .ApplyOwnerFilter(filter.Filter_by, user, records);

            if (filter.Category is not null)
            {
                if (filter.Category.Value == Portfolio_Type_Category.ThirdPartySoloTrade || filter.Category.Value == Portfolio_Type_Category.ThirdPartySettlement)
                    records = records.Where(c => c.Category == Portfolio_Type_Category.ThirdPartySoloTrade || c.Category == Portfolio_Type_Category.ThirdPartySettlement);
                else
                    records = records.Where(c => c.Category == filter.Category.Value);
            }

            if (filter.Start_Date is not null)
                records = records.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

            if (filter.End_Date is not null)
                records = records.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());

            return records;
        }

        public async Task<PagedResponse<IReadOnlyList<PortfolioCategory>>> GetAll(GetPortfolioFilters filter, AppUser user)
        {
            var records = await _repo.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            records = ApplyListFilters(filter, user, records);

            var count = records.Count();

            var pagedResult = records.Paginate(filter.Page, filter.Page_Size);




            return new PagedResponse<IReadOnlyList<PortfolioCategory>>("Success", pagedResult.ToList(), count, filter.Page, filter.Page_Size);
        }


        public async Task<AppResponse<object>> GetStats(GetPortfolioFilters filter, AppUser user)
        {
            var records = await _repo.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            records = ApplyListFilters(filter, user, records);

            var anaytics = new Dictionary<string, int>();
            anaytics.Add("All", records.Count());

            return new AppResponse<object>(anaytics, "Stats");
        }


        public async Task<AppResponse<PortfolioCategoryDetailsModel>> GetDetails(Guid id)
        {
            var record = await _repo.GetBy(c => c.Id == id || c.PortfolioRequestId == id);
            if (record is null)
                throw new ValidationException("Record not found");

            PortfolioCategoryDetailsModel model = new()
            {
                Id = record.Id,
                PortfolioRequestId = record.PortfolioRequestId,
                Category = record.Category,
                Sub_Category = record.Sub_Category,
                FaceValueAccount = record.FaceValueAccount,
                FaceValueAccountName = record.FaceValueAccountName,
                CouponRecievableAccount = record.CouponRecievableAccount,
                CouponRecievableAccountName = record.CouponRecievableAccountName,
                Discount_PremiumAccount = record.Discount_PremiumAccount,
                Discount_PremiumAccountName = record.Discount_PremiumAccountName,
                PorLAccount = record.PorLAccount,
                PorLAccountName = record.PorLAccountName,
                NewInvestmentAccount = record.NewInvestmentAccount,
                NewInvestmentAccountName = record.NewInvestmentAccountName,
                Mtm_Adjustment_Account = record.Mtm_Adjustment_Account,
                Mtm_Adjustment_AccountName = record.Mtm_Adjustment_AccountName,
                CBN_NostroAccount = record.CBN_NostroAccount,
                CBN_NostroAccountName = record.CBN_NostroAccountName,
                ReserveAccount = record.ReserveAccount,
                ReserveAccountName = record.ReserveAccountName,
                State = record.State,
                // Third Party Settlement GL Mapping
                InterestBearingNetSettlementAccount = record.InterestBearingNetSettlementAccount,
                InterestBearingNetSettlementAccountName = record.InterestBearingNetSettlementAccountName,
                DiscountNetSettlementAccount = record.DiscountNetSettlementAccount,
                DiscountNetSettlementAccountName = record.DiscountNetSettlementAccountName,
                // Third Party Solo Trade GL Mapping
                InterestBearingConsiderationAccount = record.InterestBearingConsiderationAccount,
                InterestBearingConsiderationAccountName = record.InterestBearingConsiderationAccountName,
                DiscountConsiderationAccount = record.DiscountConsiderationAccount,
                DiscountConsiderationAccountName = record.DiscountConsiderationAccountName,
                ShortSaleHoldingAccount = record.ShortSaleHoldingAccount,
                ShortSaleHoldingAccountName = record.ShortSaleHoldingAccountName,
                ShortSaleFaceValueAccount = record.ShortSaleFaceValueAccount,
                ShortSaleFaceValueAccountName = record.ShortSaleFaceValueAccountName,
                InterestExpenseAccount = record.InterestExpenseAccount,
                InterestExpenseAccountName = record.InterestExpenseAccountName,
                AccruedInterestPayableAccount = record.AccruedInterestPayableAccount,
                AccruedInterestPayableAccountName = record.AccruedInterestPayableAccountName,
                PremiumAccount = record.PremiumAccount,
                PremiumAccountName = record.PremiumAccountName
    };

            return new AppResponse<PortfolioCategoryDetailsModel>(model, "portfolio details", null);

        }
  
    }
}
