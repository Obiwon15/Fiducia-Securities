using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.CustomerTradeGLMappingFeature.Models;
using RetailCore_Securities_Management.Service.Util;
using System.ComponentModel.DataAnnotations;

namespace RetailCore_Securities_Management.Service.Features.CustomerTradeGLMappingFeature
{
    public partial class CustomerTradeGLMappingRequestService
    {
        public async Task<PagedResponse<IReadOnlyList<CustomerTradeGLMappingRequest>>> GetAll(GetCustomerTradeGLMappingFilters filter, AppUser user)
        {
            var records = await _repo.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            records = GenericFilters<CustomerTradeGLMappingRequest>.ApplyOwnerFilter(filter.Filter_by, user, records);

            if (filter.Status_In is not null)
                records = records.Where(c => filter.Status_In.Contains(c.RequestStatus));

            if (filter.SubPortfolioId is not null)
                records = records.Where(c => c.SubPortfolioId == filter.SubPortfolioId.Value);

            if (filter.SecurityCategory is not null)
                records = records.Where(c => c.SecurityCategory == filter.SecurityCategory.Value);

            if (filter.Start_Date is not null)
                records = records.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

            if (filter.End_Date is not null)
                records = records.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());

            if (!string.IsNullOrEmpty(filter.Search))
                records = records.Where(c => c.SubPortfolio != null && c.SubPortfolio.SubPortfolioName.ToLower().Contains(filter.Search.ToLower()));

            var count = records.Count();
            var pagedResult = records.Paginate(filter.Page, filter.Page_Size);

            return new PagedResponse<IReadOnlyList<CustomerTradeGLMappingRequest>>("Success", pagedResult.ToList(), count, filter.Page, filter.Page_Size);
        }

        public async Task<AppResponse<object>> GetStats(string filterBy, AppUser user)
        {
            var records = await _repo.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();
            records = GenericFilters<CustomerTradeGLMappingRequest>.ApplyOwnerFilter(filterBy, user, records);

            var analytics = new Dictionary<string, int>
            {
                { "All", records.Count() },
                { "P", records.Count(c => c.RequestStatus == RequestStatus.InReview) },
                { "D", records.Count(c => c.RequestStatus == RequestStatus.Draft) },
                { "A", records.Count(c => c.RequestStatus == RequestStatus.Approved) },
                { "R", records.Count(c => c.RequestStatus == RequestStatus.InIssue) }
            };

            return new AppResponse<object>(analytics, "Stats");
        }

        public async Task<AppResponse<CustomerTradeGLMappingRequest>> GetDetails(Guid id)
        {
            var record = await _repo.GetBy(c => c.Id == id || c.CustomerTradeGLMappingId == id);
            if (record is null)
                throw new ValidationException("Record not found");

            return new AppResponse<CustomerTradeGLMappingRequest>(record, "Customer Trade GL Mapping request details", null);
        }
    }
}
