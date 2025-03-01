using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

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
            category.CouponRecievableAccount = model.CouponRecievableAccount;
            category.Discount_PremiumAccount = model.Discount_PremiumAccount;
            category.PorLAccount= model.PorLAccount;
            category.NewInvestmentAccount = model.NewInvestmentAccount;
            category.Mtm_Adjustment_Account = model.Mtm_Adjustment_Account;
            category.CBN_NostroAccount = model.CBN_NostroAccount;

            category.ReserveAccount = model.ReserveAccount;
           
            
            return category;
        }

        public static void RequestMapping(NewPortfolioCategoryModel model, RequestType requestType, string actiontype, AppUser user, JsonSerializerOptions options, PortfolioCategoryRequest request)
        {
            request.InitiatorId = Guid.Parse(user.UserId);
            request.InitiatorName = user.FullName;
            request.Created_By = user.FullName;
            request.Created_By_Id = user.UserId;
            request.Created_By_Branch = user.Branch;
            request.Created_By_BranchName = user.BranchName;
            request.RequestType = requestType;
            request.MetaInfo = JsonSerializer.Serialize<NewPortfolioCategoryModel>(model, options);
            request.RequestStatus = RequestStatus.Draft;
            request.Request = $"{actiontype} of {model.Category.ToString()}";
            request.Department = user.Department;
            request.Portfolio_Type_Category = model.Category;

        }

        public static void RequestApprovalMapping(AppUser user, PortfolioCategoryRequest request)
        {
            request.RequestStatus = RequestStatus.Approved;
            request.Approved_By = user.FullName;
            request.Approved_By_Id = user.UserId;
            request.Approved_By_BranchName = user.BranchName;
            request.Created_By_Branch = user.Branch;
            request.ApprovedOn = DateTime.UtcNow;


            //TODO: Change comment based on request type or pass it as parameter
            request.LastComment = "Creation of portfolio Approved";
        }
    }
}
