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
        public async Task<PagedResponse<IReadOnlyList<CustomerPortfolioRequest>>> GetAll(GetCustomerPortfolioFilter filter, AppUser user)
        {
            var records = await _requestRepo.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            //  records = records.Where(c => c.State == ProductState.Active || c.State == ProductState.Inactive);


            if (!string.IsNullOrEmpty(filter.Search))
            {
                if (filter.FilterParam is not null)

                {
                    switch (filter.FilterParam)
                    {
                        case CustomerPortfolioFilterParam.CustomerName:
                            records = records.Where(
                               c => c.CustomerName.ToLower().Contains(filter.Search.ToLower()) ||
                               c.InitiatorName.ToLower().Contains(filter.Search.ToLower()) ||
                               c.ReviewerName.ToLower().Contains(filter.Search.ToLower())
                               ).AsQueryable();
                            break;

                        case CustomerPortfolioFilterParam.PortfolioId:
                            if (Guid.TryParse(filter.Search, out Guid portfolioId))
                            {
                                records = records.Where(c => c.CustomerPortfolioId == portfolioId).AsQueryable();
                            }
                            break;

                        case CustomerPortfolioFilterParam.CustomerId:
                            if (Guid.TryParse(filter.Search, out Guid customerid))
                            {
                                records = records.Where(c => c.CustomerPortfolioId == customerid).AsQueryable();
                            }
                            break;
                    }
                }

            }

            records = GenericFilters<CustomerPortfolioRequest>
                     .ApplyOwnerFilter(filter.Filter_by, user, records);


            //if (filter.Status_In is not null)
            //    records = records.Where(c => filter.Status_In.Contains(c.State));
            //else
            //    records = records.Where(c => c.State != ProductState.Pending);

            //if (filter.Category is not null)
            //    records = records.Where(c => filter.Category == filter.Category.Value);

            if (filter.RequestStatus is not null)
                records = records.Where(c => filter.RequestStatus == filter.RequestStatus);

            if (filter.Start_Date is not null)
                records = records.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

            if (filter.End_Date is not null)
                records = records.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());


            var count = records.Count();

            var pagedResult = records.Paginate(filter.Page, filter.Page_Size);




            return new PagedResponse<IReadOnlyList<CustomerPortfolioRequest>>("Success", pagedResult.ToList(), count, filter.Page, filter.Page_Size);
        }


        public async Task<AppResponse<object>> GetStats(string filterBy, AppUser user)
        {
            var records = await _requestRepo.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();



            //     records = records.Where(c => c.State == ProductState.Active | c.State == ProductState.Inactive);

            records = GenericFilters<CustomerPortfolioRequest>
                   .ApplyOwnerFilter(filterBy, user, records);

            //var active = records.Where(c => c.State == ProductState.Active);
            //var inactive = records.Where(c => c.State == ProductState.Inactive);

            var anaytics = new Dictionary<string, int>();
            anaytics.Add("All", records.Count());
            // anaytics.Add("A", active.Count());
            // anaytics.Add("I", inactive.Count());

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
