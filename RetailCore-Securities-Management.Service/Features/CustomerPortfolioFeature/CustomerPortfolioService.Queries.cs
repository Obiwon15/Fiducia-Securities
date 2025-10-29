using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature.Model;
using RetailCore_Securities_Management.Service.Util;
using System.ComponentModel.DataAnnotations;

namespace RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature
{
    public partial class CustomerPortfolioService
    {
        public async Task<PagedResponse<IReadOnlyList<CustomerPortfolio>>> GetAll(GetCustomerPortfolioFilter filter, AppUser user)
        {
            var records = await _customerRepo.GetAllQueryable(null, null, null);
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
                                c => c.FirstName.ToLower().Contains(filter.Search.ToLower()) ||
                                     c.LastName.ToLower().Contains(filter.Search.ToLower())

                            ).AsQueryable();
                            break;

                        case CustomerPortfolioFilterParam.PortfolioId:
                            records = records.Where(c => c.PortfolioCode.ToLower() == filter.Search.ToLower()).AsQueryable();

                            break;
                    }
                }
                else
                {
                    records = records.Where(
                        c => c.FirstName.ToLower().Contains(filter.Search.ToLower()) ||
                             c.LastName.ToLower().Contains(filter.Search.ToLower()) ||
                             c.PortfolioCode.ToLower() == filter.Search.ToLower()
                    ).AsQueryable();
                }

            }

            records = GenericFilters<CustomerPortfolio>
                     .ApplyOwnerFilter(filter.Filter_by, user, records);


            //if (filter.Status_In is not null)
            //    records = records.Where(c => filter.Status_In.Contains(c.State));
            //else
            //    records = records.Where(c => c.State != ProductState.Pending);

            //if (filter.Category is not null)
            //    records = records.Where(c => filter.Category == filter.Category.Value);

            if (filter.Start_Date is not null)
                records = records.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

            if (filter.End_Date is not null)
                records = records.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());


            var count = records.Count();

            var pagedResult = records.Paginate(filter.Page, filter.Page_Size);




            return new PagedResponse<IReadOnlyList<CustomerPortfolio>>("Success", pagedResult.ToList(), count, filter.Page, filter.Page_Size);
        }


        public async Task<AppResponse<object>> GetStats(string filterBy, AppUser user)
        {
            var records = await _customerRepo.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();



            //     records = records.Where(c => c.State == ProductState.Active | c.State == ProductState.Inactive);

            records = GenericFilters<CustomerPortfolio>
                   .ApplyOwnerFilter(filterBy, user, records);

            //var active = records.Where(c => c.Status == Status.Active);
            //var inactive = records.Where(c => c.Status == Status.Inactive);

            var anaytics = new Dictionary<string, int>();
            anaytics.Add("All", records.Count());
            //anaytics.Add("A", active.Count());
            //anaytics.Add("I", inactive.Count());

            return new AppResponse<object>(anaytics, "Stats");
        }


        public async Task<AppResponse<CustomerPortfolio>> GetDetails(Guid id)
        {
            var record = await _customerRepo.GetBy(c => c.Id == id);
           
            if (record is null)
                throw new ValidationException("Record not found");

            return new AppResponse<CustomerPortfolio>(record, "customer portfolio request details", null);
        }

        public async Task<AppResponse<List<SubAccount>>> GetSubAccounts(Guid id)
        {
            var record = await _repoSubAccount.GetAllQueryable(c => c.CustomerPortfolioId == id, null, null);
           
            if (record is null)
                throw new ValidationException("No Sub Account found");

            return new AppResponse<List<SubAccount>>(record.ToList(), "customer portfolio request details", null);
        }

        public async Task<AppResponse<SubAccount>> GetSubAccountDetail(Guid id)
        {
            var record = await _repoSubAccount.GetBy(c => c.Id == id);
            
            if (record is null)
                throw new ValidationException("Record not found");

            return new AppResponse<SubAccount>(record, "Sub Account details", null);
        }

        public async Task<AppResponse<SubAccount>> GetSubAccountByName(string name, AppUser user)
        {
            if (!string.IsNullOrWhiteSpace(name))
            {
                var subAccount = await _repoSubAccount.GetAllQueryable(null, null, null);
                var newsub = subAccount.Where(c => c.Name.ToLower().Trim() == name.ToLower().Trim())
                .OrderByDescending(c => c.Updated_At).FirstOrDefault();

                if (subAccount == null)
                {
                    return new AppResponse<SubAccount>(newsub, "Sub Account not found");
                }

                return new AppResponse<SubAccount>(newsub, "Sub Account returned successfully");
            }
            return new AppResponse<SubAccount>(null, "Sub Account name should be provided");
        }

    }
}
