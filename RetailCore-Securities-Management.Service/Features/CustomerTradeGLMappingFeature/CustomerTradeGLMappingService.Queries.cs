using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.CustomerTradeGLMappingFeature.Models;
using RetailCore_Securities_Management.Service.Util;
using System.ComponentModel.DataAnnotations;

namespace RetailCore_Securities_Management.Service.Features.CustomerTradeGLMappingFeature
{
    public partial class CustomerTradeGLMappingService
    {
        private IQueryable<CustomerTradeGLMapping> ApplyListFilters(GetCustomerTradeGLMappingFilters filter, AppUser user, IQueryable<CustomerTradeGLMapping> records)
        {
            records = GenericFilters<CustomerTradeGLMapping>.ApplyOwnerFilter(filter.Filter_by, user, records);

            if (filter.SecurityCategory is not null)
                records = records.Where(c => c.SecurityCategory == filter.SecurityCategory.Value);

            if (filter.Start_Date is not null)
                records = records.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

            if (filter.End_Date is not null)
                records = records.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());

            if (!string.IsNullOrEmpty(filter.Search))
                records = records.Where(c => c.SecurityCategory.ToString().ToLower().Contains(filter.Search.ToLower()));

            return records;
        }

        public async Task<PagedResponse<IReadOnlyList<CustomerTradeGLMapping>>> GetAll(GetCustomerTradeGLMappingFilters filter, AppUser user)
        {
            var records = await _repo.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            records = ApplyListFilters(filter, user, records);

            var count = records.Count();
            var pagedResult = records.Paginate(filter.Page, filter.Page_Size);

            return new PagedResponse<IReadOnlyList<CustomerTradeGLMapping>>("Success", pagedResult.ToList(), count, filter.Page, filter.Page_Size);
        }

        public async Task<AppResponse<object>> GetStats(GetCustomerTradeGLMappingFilters filter, AppUser user)
        {
            var records = await _repo.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();
            records = ApplyListFilters(filter, user, records);

            var analytics = new Dictionary<string, int>
            {
                { "All", records.Count() },
                { "Active", records.Count(c => c.State == Domain.Common.ProductState.Active) },
                { "Inactive", records.Count(c => c.State == Domain.Common.ProductState.Inactive) },
                { "Pending", records.Count(c => c.State == Domain.Common.ProductState.Pending) }
            };

            return new AppResponse<object>(analytics, "Stats");
        }

        public async Task<AppResponse<CustomerTradeGLMappingDetailsModel>> GetDetails(Guid id)
        {
            var record = await _repo.GetBy(c => c.Id == id || c.CustomerTradeGLMappingRequestId == id);
            if (record is null)
                throw new ValidationException("Record not found");

            var model = new CustomerTradeGLMappingDetailsModel
            {
                Id = record.Id,
                CustomerTradeGLMappingRequestId = record.CustomerTradeGLMappingRequestId,
                SecurityCategory = record.SecurityCategory,
                State = record.State,
                CustomerSecuritiesAssetAccount = record.CustomerSecuritiesAssetAccount,
                CustomerSecuritiesAssetAccountName = record.CustomerSecuritiesAssetAccountName,
                CustomerAccruedInterestAccount = record.CustomerAccruedInterestAccount,
                CustomerAccruedInterestAccountName = record.CustomerAccruedInterestAccountName,
                CustomerSettlementControlAccount = record.CustomerSettlementControlAccount,
                CustomerSettlementControlAccountName = record.CustomerSettlementControlAccountName,
                PendingSettlementAccount = record.PendingSettlementAccount,
                PendingSettlementAccountName = record.PendingSettlementAccountName,
                FailedSettlementAccount = record.FailedSettlementAccount,
                FailedSettlementAccountName = record.FailedSettlementAccountName,
                SuspenseAccount = record.SuspenseAccount,
                SuspenseAccountName = record.SuspenseAccountName,
                ReversalAccount = record.ReversalAccount,
                ReversalAccountName = record.ReversalAccountName,
                TradeReceivableAccount = record.TradeReceivableAccount,
                TradeReceivableAccountName = record.TradeReceivableAccountName,
                TradePayableAccount = record.TradePayableAccount,
                TradePayableAccountName = record.TradePayableAccountName,
                ExternalSettlementAccount = record.ExternalSettlementAccount,
                ExternalSettlementAccountName = record.ExternalSettlementAccountName
            };

            return new AppResponse<CustomerTradeGLMappingDetailsModel>(model, "Customer Trade GL Mapping details", null);
        }
    }
}
