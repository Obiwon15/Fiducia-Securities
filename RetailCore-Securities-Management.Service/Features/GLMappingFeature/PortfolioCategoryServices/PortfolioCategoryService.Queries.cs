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

        public async Task<PagedResponse<IReadOnlyList<PortfolioCategory>>> GetAll(GetPortfolioFilters filter, AppUser user)
        {
            var records = await _repo.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

           // records = records.Where(c => c.State == ProductState.Active || c.State == ProductState.Inactive);


            if (!string.IsNullOrEmpty(filter.Search))
            {
                if (filter.FilterParam is not null)

                {
                    //switch (filter.FilterParam)
                    //{
                    //    case  PortfolioFilterParam.Portfolio_Type_Category:
                    //        records = records.Where(
                    //           c => c.ProductName.ToLower().Contains(filter.Search.ToLower())
                    //           ).AsQueryable();
                    //        break;
                    //}
                }

            }

            records = GenericFilters<PortfolioCategory>
                     .ApplyOwnerFilter(filter.Filter_by, user, records);


            //if (filter.Status_In is not null)
            //    records = records.Where(c => filter.Status_In.Contains(c.State));
            //else
            //    records = records.Where(c => c.State != ProductState.Pending);

            //if (filter.Category is not null)
            //    records = records.Where(c => c.Category == filter.Category.Value);
            if (filter.Category is not null)
            {
                if (filter.Category.Value == Portfolio_Type_Category.ThirdPartySoloTrade || filter.Category.Value == Portfolio_Type_Category.ThirdPartySettlement)
                {
                    records = records.Where(c => c.Category == Portfolio_Type_Category.ThirdPartySoloTrade || c.Category == Portfolio_Type_Category.ThirdPartySettlement);
                }
                else
                {
                    records = records.Where(c => c.Category == filter.Category.Value);
                }
            }

            if (filter.Start_Date is not null)
                records = records.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

            if (filter.End_Date is not null)
                records = records.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());


            var count = records.Count();

            var pagedResult = records.Paginate(filter.Page, filter.Page_Size);




            return new PagedResponse<IReadOnlyList<PortfolioCategory>>("Success", pagedResult.ToList(), count, filter.Page, filter.Page_Size);
        }


        public async Task<AppResponse<object>> GetStats(string filterBy, Portfolio_Type_Category? category, AppUser user)
        {
            var records = await _repo.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            //if(category is not null)
            //    records = records.Where(c => c.Category == category);
            if (category is not null)
            {
                if (category.Value == Portfolio_Type_Category.ThirdPartySoloTrade || category.Value == Portfolio_Type_Category.ThirdPartySettlement)
                {
                    records = records.Where(c => c.Category == Portfolio_Type_Category.ThirdPartySoloTrade || c.Category == Portfolio_Type_Category.ThirdPartySettlement);
                }
                else
                {
                    records = records.Where(c => c.Category == category.Value);
                }
            }
            //  records = records.Where(c => c.State == ProductState.Active | c.State == ProductState.Inactive);

            records = GenericFilters<PortfolioCategory>
                   .ApplyOwnerFilter(filterBy, user, records);

       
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
            };

            record.RecentlyUpdated = false;
            record.RecentlyUpdatedMeta = null;
            await _repo.UpdateAsync(record);

            // Get product details for logging
            //var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            //string auditLogJson = JsonSerializer.Serialize<AuditLogDTO>(new AuditLogDTO
            //{
            //    productId = model.Id == null ? "" : model.Id.ToString(),
            //    productName = model.ProductInfo.ProductName == null ? "" : model.ProductInfo.ProductName.ToString(),
            //    productType = model.ProductType == null ? "" : model.ProductType.ToString(),
            //}, options);

            return new AppResponse<PortfolioCategoryDetailsModel>(model, "portfolio details", null);

        }
  
    }
}
