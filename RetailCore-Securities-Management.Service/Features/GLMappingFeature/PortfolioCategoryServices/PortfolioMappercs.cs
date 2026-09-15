using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices.Models;
using System.Text.Json;

namespace RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices
{
    public static class PortfolioMappercs
    {
        public static PortfolioCategory MaptoCategory(this PortfolioCategory category, NewPortfolioCategoryModel model)
        {
            if (category == null)
            {
                throw new ArgumentNullException("category cannot be null");
            }

            category.Category = model.Category;
            category.Sub_Category = model.Sub_Category;

            category.FaceValueAccount = model.FaceValueAccount;
            category.FaceValueAccountName = model.FaceValueAccountName;
            category.CouponRecievableAccount = model.CouponRecievableAccount;
            category.CouponRecievableAccountName = model.CouponRecievableAccountName;
            category.Discount_PremiumAccount = model.Discount_PremiumAccount;
            category.Discount_PremiumAccountName = model.Discount_PremiumAccountName;
            category.PorLAccount = model.PorLAccount;
            category.PorLAccountName = model.PorLAccountName;
            category.NewInvestmentAccount = model.NewInvestmentAccount;
            category.NewInvestmentAccountName = model.NewInvestmentAccountName;
            category.Mtm_Adjustment_Account = model.Mtm_Adjustment_Account;
            category.Mtm_Adjustment_AccountName = model.Mtm_Adjustment_AccountName;
            category.CBN_NostroAccount = model.CBN_NostroAccount;
            category.CBN_NostroAccountName= model.CBN_NostroAccountName;

            category.ReserveAccount = model.ReserveAccount;
            category.ReserveAccountName = model.ReserveAccountName;

            // Third Party Settlement GL Mapping
            category.InterestBearingNetSettlementAccount = model.InterestBearingNetSettlementAccount;
            category.InterestBearingNetSettlementAccountName = model.InterestBearingNetSettlementAccountName;
            category.DiscountNetSettlementAccount = model.DiscountNetSettlementAccount;
            category.DiscountNetSettlementAccountName = model.DiscountNetSettlementAccountName;
            // Third Party Solo Trade GL Mapping
            category.InterestBearingConsiderationAccount = model.InterestBearingConsiderationAccount;
            category.InterestBearingConsiderationAccountName = model.InterestBearingConsiderationAccountName;
            category.DiscountConsiderationAccount = model.DiscountConsiderationAccount;
            category.DiscountConsiderationAccountName = model.DiscountConsiderationAccountName;

            category.ShortSaleHoldingAccount = model.ShortSaleHoldingAccount;
            category.ShortSaleHoldingAccountName = model.ShortSaleHoldingAccountName;
            category.ShortSaleFaceValueAccount = model.ShortSaleFaceValueAccount;
            category.ShortSaleFaceValueAccountName = model.ShortSaleFaceValueAccountName;
            category.InterestExpenseAccount = model.InterestExpenseAccount;
            category.InterestExpenseAccountName = model.InterestExpenseAccountName;
            category.AccruedInterestPayableAccount = model.AccruedInterestPayableAccount;
            category.AccruedInterestPayableAccountName = model.AccruedInterestPayableAccountName;
            category.PremiumAccount = model.PremiumAccount;
            category.PremiumAccountName = model.PremiumAccountName;
            category.TradingSecuritiesLiabilityAccount = model.TradingSecuritiesLiabilityAccount;
            category.TradingSecuritiesLiabilityAccountName = model.TradingSecuritiesLiabilityAccountName;

            return category;
        }

        public static void RequestMapping(NewPortfolioCategoryModel model, RequestType requestType, string actiontype, AppUser user, JsonSerializerOptions options, PortfolioCategoryRequest request)
        {
            bool isThirdParty = model.Category == Portfolio_Type_Category.ThirdPartySoloTrade
                    || model.Category == Portfolio_Type_Category.ThirdPartySettlement;

            string categoryText = isThirdParty
                ? $"{actiontype} of {model.Category}"
                : $"{actiontype} of {model.Category} {model.Sub_Category}";

            request.InitiatorId = Guid.Parse(user.UserId);
            request.InitiatorName = user.FullName;
            request.Created_By = user.FullName;
            request.Created_By_Id = user.UserId;
            request.Created_By_Branch = user.Branch;
            request.Created_By_BranchName = user.BranchName;
            request.RequestType = requestType;
            request.MetaInfo = JsonSerializer.Serialize<NewPortfolioCategoryModel>(model, options);
            request.RequestStatus = RequestStatus.Draft;
            request.Request = categoryText;
            request.Department = user.Department;
            request.Portfolio_Type_Category = model.Category;
            request.DiscountNetSettlementAccount = model.DiscountNetSettlementAccount;
            request.DiscountConsiderationAccount = model.DiscountConsiderationAccount;
            request.DiscountConsiderationAccountName = model.DiscountConsiderationAccountName;
            request.DiscountNetSettlementAccountName = model.DiscountNetSettlementAccountName;
            request.InterestBearingConsiderationAccount = model.InterestBearingConsiderationAccount;
            request.InterestBearingConsiderationAccountName = model.InterestBearingConsiderationAccountName;
            request.InterestBearingNetSettlementAccount = model.InterestBearingNetSettlementAccount;
            request.InterestBearingNetSettlementAccountName = model.InterestBearingNetSettlementAccountName;
        }

        public static void RequestApprovalMapping(AppUser user, PortfolioCategoryRequest request)
        {
            request.RequestStatus = RequestStatus.Approved;
            request.Approved_By = user.FullName;
            request.Approved_By_Id = user.UserId;
            request.Approved_By_BranchName = user.BranchName;
            request.Approved_By_Branch_Id = user.Branch;
            request.ApprovedOn = DateTime.UtcNow;


            //TODO: Change comment based on request type or pass it as parameter
            request.LastComment = "Creation of portfolio Approved";
        }
    }
}
