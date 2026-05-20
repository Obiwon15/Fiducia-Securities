using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.CustomerTradeGLMappingFeature.Models;
using System.Text.Json;

namespace RetailCore_Securities_Management.Service.Features.CustomerTradeGLMappingFeature
{
    public static class CustomerTradeGLMappingMapper
    {
        public static CustomerTradeGLMapping MapToEntity(this CustomerTradeGLMapping entity, NewCustomerTradeGLMappingModel model)
        {
            if (entity is null)
                throw new ArgumentNullException(nameof(entity));

            entity.SubPortfolioId = model.SubPortfolioId;
            entity.SecurityCategory = model.SecurityCategory;

            entity.CustomerSecuritiesAssetAccount = model.CustomerSecuritiesAssetAccount;
            entity.CustomerSecuritiesAssetAccountName = model.CustomerSecuritiesAssetAccountName;

            entity.CustomerAccruedInterestAccount = model.CustomerAccruedInterestAccount;
            entity.CustomerAccruedInterestAccountName = model.CustomerAccruedInterestAccountName;

            entity.CustomerSettlementControlAccount = model.CustomerSettlementControlAccount;
            entity.CustomerSettlementControlAccountName = model.CustomerSettlementControlAccountName;

            entity.PendingSettlementAccount = model.PendingSettlementAccount;
            entity.PendingSettlementAccountName = model.PendingSettlementAccountName;

            entity.FailedSettlementAccount = model.FailedSettlementAccount;
            entity.FailedSettlementAccountName = model.FailedSettlementAccountName;

            entity.SuspenseAccount = model.SuspenseAccount;
            entity.SuspenseAccountName = model.SuspenseAccountName;

            entity.ReversalAccount = model.ReversalAccount;
            entity.ReversalAccountName = model.ReversalAccountName;

            entity.TradeReceivableAccount = model.TradeReceivableAccount;
            entity.TradeReceivableAccountName = model.TradeReceivableAccountName;

            entity.TradePayableAccount = model.TradePayableAccount;
            entity.TradePayableAccountName = model.TradePayableAccountName;

            entity.ExternalSettlementAccount = model.ExternalSettlementAccount;
            entity.ExternalSettlementAccountName = model.ExternalSettlementAccountName;

            return entity;
        }

        public static void RequestMapping(
            NewCustomerTradeGLMappingModel model,
            RequestType requestType,
            string actionType,
            AppUser user,
            JsonSerializerOptions options,
            CustomerTradeGLMappingRequest request)
        {
            request.InitiatorId = Guid.Parse(user.UserId);
            request.InitiatorName = user.FullName;
            request.Created_By = user.FullName;
            request.Created_By_Id = user.UserId;
            request.Created_By_Branch = user.Branch;
            request.Created_By_BranchName = user.BranchName;
            request.RequestType = requestType;
            request.MetaInfo = JsonSerializer.Serialize(model, options);
            request.RequestStatus = RequestStatus.Draft;
            request.Request = $"{actionType} of Customer Trade GL Mapping";
            request.Department = user.Department;
            request.SubPortfolioId = model.SubPortfolioId;
            request.SecurityCategory = model.SecurityCategory;

            request.CustomerSecuritiesAssetAccount = model.CustomerSecuritiesAssetAccount;
            request.CustomerSecuritiesAssetAccountName = model.CustomerSecuritiesAssetAccountName;
            request.CustomerAccruedInterestAccount = model.CustomerAccruedInterestAccount;
            request.CustomerAccruedInterestAccountName = model.CustomerAccruedInterestAccountName;
            request.CustomerSettlementControlAccount = model.CustomerSettlementControlAccount;
            request.CustomerSettlementControlAccountName = model.CustomerSettlementControlAccountName;
            request.PendingSettlementAccount = model.PendingSettlementAccount;
            request.PendingSettlementAccountName = model.PendingSettlementAccountName;
            request.FailedSettlementAccount = model.FailedSettlementAccount;
            request.FailedSettlementAccountName = model.FailedSettlementAccountName;
            request.SuspenseAccount = model.SuspenseAccount;
            request.SuspenseAccountName = model.SuspenseAccountName;
            request.ReversalAccount = model.ReversalAccount;
            request.ReversalAccountName = model.ReversalAccountName;
            request.TradeReceivableAccount = model.TradeReceivableAccount;
            request.TradeReceivableAccountName = model.TradeReceivableAccountName;
            request.TradePayableAccount = model.TradePayableAccount;
            request.TradePayableAccountName = model.TradePayableAccountName;
            request.ExternalSettlementAccount = model.ExternalSettlementAccount;
            request.ExternalSettlementAccountName = model.ExternalSettlementAccountName;
        }

        public static void RequestApprovalMapping(AppUser user, CustomerTradeGLMappingRequest request)
        {
            request.RequestStatus = RequestStatus.Approved;
            request.Approved_By = user.FullName;
            request.Approved_By_Id = user.UserId;
            request.Approved_By_BranchName = user.BranchName;
            request.Created_By_Branch = user.Branch;
            request.ApprovedOn = DateTime.UtcNow;
            request.LastComment = $"Customer Trade GL Mapping {request.RequestType} approved";
        }
    }
}
