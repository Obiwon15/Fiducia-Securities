using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryServices.Models;
using RetailCore_Securities_Management.Service.Util;
using System.ComponentModel.DataAnnotations;

namespace RetailCore_Securities_Management.Service.Features.GLMappingFeature.PortfolioCategoryRequestServices
{
    public partial class PortfolioCategoryRequestService
    {

        public async Task<PagedResponse<IReadOnlyList<PortfolioCategoryRequest>>> GetAll(GetPortfolioFilters filter, AppUser user)
        {
            var records = await _repo.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            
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

            records = GenericFilters<PortfolioCategoryRequest>
                     .ApplyOwnerFilter(filter.Filter_by, user, records);


            if (filter.Status_In is not null)
                records = records.Where(c => filter.Status_In.Contains(c.RequestStatus));
            //else
            //    records = records.Where(c => c.State != ProductState.Pending);

            //if (filter.Category is not null)
            //    records = records.Where(c => c.Portfolio_Type_Category == filter.Category.Value);

            if (filter.Category is not null)
            {
                if (filter.Category.Value == Portfolio_Type_Category.ThirdPartySoloTrade || filter.Category.Value == Portfolio_Type_Category.ThirdPartySettlement)
                {
                    records = records.Where(c => c.Portfolio_Type_Category == Portfolio_Type_Category.ThirdPartySoloTrade || c.Portfolio_Type_Category == Portfolio_Type_Category.ThirdPartySettlement);
                }
                else
                {
                    records = records.Where(c => c.Portfolio_Type_Category == filter.Category.Value);
                }
            }

            if (filter.Start_Date is not null)
                records = records.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

            if (filter.End_Date is not null)
                records = records.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());


            var count = records.Count();

            var pagedResult = records.Paginate(filter.Page, filter.Page_Size);




            return new PagedResponse<IReadOnlyList<PortfolioCategoryRequest>>("Success", pagedResult.ToList(), count, filter.Page, filter.Page_Size);
        }


        public async Task<AppResponse<object>> GetStats(string filterBy, Portfolio_Type_Category? category, AppUser user)
        {
            var records = await _repo.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();
            records = GenericFilters<PortfolioCategoryRequest>
                .ApplyOwnerFilter(filterBy, user, records);

            //if(category is not null)
            //    records = records.Where(c=>c.Portfolio_Type_Category == category);
            if (category is not null)
            {
                if (category.Value == Portfolio_Type_Category.ThirdPartySoloTrade || category.Value == Portfolio_Type_Category.ThirdPartySettlement)
                {
                    records = records.Where(c => c.Portfolio_Type_Category == Portfolio_Type_Category.ThirdPartySoloTrade || c.Portfolio_Type_Category == Portfolio_Type_Category.ThirdPartySettlement);
                }
                else
                {
                    records = records.Where(c => c.Portfolio_Type_Category == category.Value);
                }
            }

            var anaytics = new Dictionary<string, int>();
            anaytics.Add("All", records.Count());
            anaytics.Add("P", records.Count(c => c.RequestStatus == RequestStatus.InReview));
            anaytics.Add("D", records.Count(c => c.RequestStatus == RequestStatus.Draft));
            anaytics.Add("A", records.Count(c => c.RequestStatus == RequestStatus.Approved));
            anaytics.Add("R", records.Count(c => c.RequestStatus == RequestStatus.InIssue));

            return new AppResponse<object>(anaytics, "Stats");
        }


        public async Task<AppResponse<PortfolioCategoryRequest>> GetDetails(Guid id)
        {
            var record = await _repo.GetBy(c => c.Id == id || c.PortfolioCategoryId == id);
            if (record is null)
                throw new ValidationException("Record not found");


            return new AppResponse<PortfolioCategoryRequest>(record, "portfolio request details", null);

        }

    }
}
