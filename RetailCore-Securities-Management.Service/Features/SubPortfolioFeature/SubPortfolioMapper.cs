using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.SubPortfolioFeature.Models;
using System.Text.Json;

namespace RetailCore_Securities_Management.Service.Features.SubPortfolioFeature
{
    public static class SubPortfolioMapper
    {
        public static void RequestMapping(CreateSubPortfolioModel model, RequestType requestType, string actiontype, AppUser user, JsonSerializerOptions options, SubPortfolioRequest request)
        {
            request.InitiatorId = Guid.Parse(user.UserId);
            request.InitiatorName = user.FullName;
            request.Created_By = user.FullName;
            request.Created_By_Id = user.UserId;
            request.Created_By_Branch = user.BranchCode;
            request.Created_By_BranchName = user.BranchName;
            request.RequestType = requestType;
            request.MetaInfo = JsonSerializer.Serialize<CreateSubPortfolioModel>(model, options);
            request.Request = $"Sub-Portfolio {actiontype} - {model.SubPortfolioName} ({model.SubPortfolioCode})";
            request.Department = user.Department;
        }

        public static void RequestApprovalMapping(AppUser user, SubPortfolioRequest request)
        {
            request.RequestStatus = RequestStatus.Approved;
            request.Approved_By = user.FullName;
            request.Approved_By_Id = user.UserId;
            request.Approved_By_BranchName = user.BranchName;
            request.Approved_By_Branch_Id = user.BranchCode;
            request.ApprovedOn = DateTime.UtcNow;
            request.LastComment = request.RequestType switch
            {
                RequestType.Create => "Sub-Portfolio creation Approved",
                RequestType.Modify => "Sub-Portfolio modification Approved",
                RequestType.Deactivation => "Sub-Portfolio deactivation Approved",
                _ => "Sub-Portfolio request Approved"
            };
        }

        public static void RequestMapping(UpdateSubPortfolioModel model, Guid subPortfolioId, RequestType requestType, string actiontype, AppUser user, JsonSerializerOptions options, SubPortfolioRequest request)
        {
            request.InitiatorId = Guid.Parse(user.UserId);
            request.InitiatorName = user.FullName;
            request.Created_By = user.FullName;
            request.Created_By_Id = user.UserId;
            request.Created_By_Branch = user.BranchCode;
            request.Created_By_BranchName = user.BranchName;
            request.RequestType = requestType;
            request.MetaInfo = JsonSerializer.Serialize<UpdateSubPortfolioModel>(model, options);
            request.Request = $"Sub-Portfolio {actiontype} - {model.SubPortfolioName} ({model.SubPortfolioCode})";
            request.Department = user.Department;
            request.SubPortfolioId = subPortfolioId;
        }

        public static SubPortfolio MapToSubPortfolio(CreateSubPortfolioModel model, AppUser user)
        {
            return new SubPortfolio
            {
                SubPortfolioName = model.SubPortfolioName.Trim(),
                SubPortfolioCode = model.SubPortfolioCode.Trim().ToUpper(),
                PortfolioCategory = model.PortfolioCategory,
                SubPortfolioCurrency = model.SubPortfolioCurrency.Trim().ToUpper(),
                Status = model.Status,
                Description = model.Description?.Trim(),
                Created_By = user.FullName,
                Created_By_Id = user.UserId,
                Created_By_Branch = user.BranchCode,
                Created_By_BranchName = user.BranchName
            };
        }

        public static void MapToSubPortfolio(UpdateSubPortfolioModel model, SubPortfolio subPortfolio, AppUser user)
        {
            subPortfolio.SubPortfolioName = model.SubPortfolioName.Trim();
            subPortfolio.SubPortfolioCode = model.SubPortfolioCode.Trim().ToUpper();
            subPortfolio.PortfolioCategory = model.PortfolioCategory;
            subPortfolio.Status = model.Status;
            subPortfolio.Description = model.Description?.Trim();
            subPortfolio.Updated_At = DateTime.UtcNow;
        }

        public static void RequestMapping(DeactivateSubPortfolioModel model, Guid subPortfolioId, RequestType requestType, string actiontype, AppUser user, JsonSerializerOptions options, SubPortfolioRequest request)
        {
            request.InitiatorId = Guid.Parse(user.UserId);
            request.InitiatorName = user.FullName;
            request.Created_By = user.FullName;
            request.Created_By_Id = user.UserId;
            request.Created_By_Branch = user.BranchCode;
            request.Created_By_BranchName = user.BranchName;
            request.RequestType = requestType;
            request.MetaInfo = JsonSerializer.Serialize<DeactivateSubPortfolioModel>(model, options);
            request.Request = $"Sub-Portfolio {actiontype}";
            request.Department = user.Department;
            request.SubPortfolioId = subPortfolioId;
        }
    }
}

