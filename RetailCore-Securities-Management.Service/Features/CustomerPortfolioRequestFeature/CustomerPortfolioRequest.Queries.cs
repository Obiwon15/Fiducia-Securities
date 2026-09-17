using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature.Model;
using RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices.Models;
using RetailCore_Securities_Management.Service.Util;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.CustomerPortfolioRequestFeature
{
    public partial class CustomerPortfolioRequestService
    {
        // Status_In/RequestStatus are excluded here — the stats breakdown counts per status, so
        // applying them before computing that breakdown would collapse the other statuses' counts to zero.
        private IQueryable<CustomerPortfolioRequest> ApplyNonStatusFilters(GetCustomerPortfolioFilter filter, AppUser user, IQueryable<CustomerPortfolioRequest> records)
        {
            if (!string.IsNullOrEmpty(filter.Search))
            {
                if (filter.FilterParam is not null)

                {
                    switch (filter.FilterParam)
                    {
                        case CustomerPortfolioFilterParam.CustomerName:
                            records = records.Where(
                               c => (c.Request != null && c.Request.ToLower().Contains(filter.Search.ToLower())) ||
                               (c.InitiatorName != null && c.InitiatorName.ToLower().Contains(filter.Search.ToLower())) ||
                               (c.CustomerName != null && c.CustomerName.ToLower().Contains(filter.Search.ToLower())) 
                               ).AsQueryable();
                            break;

                        case CustomerPortfolioFilterParam.PortfolioId:
                            if (Guid.TryParse(filter.Search, out Guid portfolioId))
                            {
                                records = records.Where(c => c.CustomerPortfolioId == portfolioId).AsQueryable();
                            }
                            break;

                        case CustomerPortfolioFilterParam.CustomerId:
                            records = records.Where(c => (c.CustomerPortfolioId != null && c.CustomerPortfolioId.ToString().ToLower() == filter.Search.ToLower()) || (c.CustomerNumber != null && c.CustomerNumber.ToLower().Contains(filter.Search.ToLower())) || (c.CustomerId != null && c.CustomerId.ToLower().Contains(filter.Search.ToLower()))).AsQueryable();
                            break;

                        case CustomerPortfolioFilterParam.RequestNumber:
                            records = records.Where(c => (c.CustomerRequestNumber != null && c.CustomerRequestNumber.ToString().ToLower() == filter.Search.ToLower()) || (c.CustomerNumber != null && c.CustomerNumber.ToLower().Contains(filter.Search.ToLower()))).AsQueryable();
                            break;
                    }
                }
                else { 
                    records = records.Where(
                        c => (c.Request != null && c.Request.ToLower().Contains(filter.Search.ToLower())) ||
                             (c.InitiatorName != null && c.InitiatorName.ToLower().Contains(filter.Search.ToLower())) ||
                             (c.ReviewerName != null && c.ReviewerName.ToLower().Contains(filter.Search.ToLower())) ||
                             (c.CustomerPortfolioId.HasValue && c.CustomerPortfolioId.ToString().ToLower() == filter.Search.ToLower()) ||
                             (c.CustomerRequestNumber != null && c.CustomerRequestNumber.ToString().ToLower() == filter.Search.ToLower()) ||
                             c.RequestId.ToString().ToLower().Contains(filter.Search.ToLower())
                    ).AsQueryable();
                }
            }

            records = GenericFilters<CustomerPortfolioRequest>
                     .ApplyOwnerFilter(filter.Filter_by, user, records);

            if (filter.Start_Date is not null)
                records = records.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

            if (filter.End_Date is not null)
                records = records.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());

            return records;
        }

        private IQueryable<CustomerPortfolioRequest> ApplyListFilters(GetCustomerPortfolioFilter filter, AppUser user, IQueryable<CustomerPortfolioRequest> records)
        {
            records = ApplyNonStatusFilters(filter, user, records);

            if (filter.Status_In is not null)
                records = records.Where(c => filter.Status_In.Contains(c.RequestStatus));

            if (filter.RequestStatus is not null)
                records = records.Where(c => c.RequestStatus == filter.RequestStatus);

            return records;
        }

        public async Task<PagedResponse<IReadOnlyList<CustomerPortfolioRequest>>> GetAll(GetCustomerPortfolioFilter filter, AppUser user)
        {
            var records = await _requestRepo.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            records = ApplyListFilters(filter, user, records);

            var count = records.Count();

            var pagedResult = records.Paginate(filter.Page, filter.Page_Size);




            return new PagedResponse<IReadOnlyList<CustomerPortfolioRequest>>("Success", pagedResult.ToList(), count, filter.Page, filter.Page_Size);
        }


        public async Task<AppResponse<object>> GetStats(GetCustomerPortfolioFilter filter, AppUser user)
        {
            var records = await _requestRepo.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            records = ApplyNonStatusFilters(filter, user, records);

            var anaytics = new Dictionary<string, int>();
            anaytics.Add("All", records.Count());
            anaytics.Add("P", records.Count(c => c.RequestStatus == RequestStatus.InReview));
            anaytics.Add("D", records.Count(c => c.RequestStatus == RequestStatus.Draft));
            anaytics.Add("A", records.Count(c => c.RequestStatus == RequestStatus.Approved));
            anaytics.Add("R", records.Count(c => c.RequestStatus == RequestStatus.InIssue));

            return new AppResponse<object>(anaytics, "Stats");
        }


        public async Task<AppResponse<CustomerPortfolioRequest>> GetDetails(Guid id)
        {
            var record = await _requestRepo.GetBy(c => c.Id == id || c.CustomerPortfolioId == id);
            if (record is null)
                throw new ValidationException("Record not found");



            return new AppResponse<CustomerPortfolioRequest>(record, "portfolio request details", null);

        }
    }
}
