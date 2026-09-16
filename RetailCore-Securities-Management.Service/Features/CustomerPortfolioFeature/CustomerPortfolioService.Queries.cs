using DocumentFormat.OpenXml.Spreadsheet;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature.Model;
using RetailCore_Securities_Management.Service.Util;
using System.ComponentModel.DataAnnotations;

namespace RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature
{
    public partial class CustomerPortfolioService
    {
        private IQueryable<CustomerPortfolio> ApplyListFilters(GetCustomerPortfolioFilter filter, AppUser user, IQueryable<CustomerPortfolio> records)
        {
            if (!string.IsNullOrEmpty(filter.Search))
            {
                if (filter.FilterParam is not null)

                {
                    switch (filter.FilterParam)
                    {
                        case CustomerPortfolioFilterParam.CustomerName:
                            records = records.Where(
                                c => c.FirstName.ToLower().Contains(filter.Search.ToLower()) ||
                                     c.LastName.ToLower().Contains(filter.Search.ToLower()) ||
                                     c.AccountName.ToLower().Contains(filter.Search.ToLower())

                            ).AsQueryable();
                            break;

                        case CustomerPortfolioFilterParam.PortfolioId:
                            records = records.Where(c => c.PortfolioCode.ToLower() == filter.Search.ToLower()).AsQueryable();

                            break;

                        case CustomerPortfolioFilterParam.CustomerId:
                            records = records.Where(c => (c.CustomerId != null && c.CustomerId.ToLower() == filter.Search.ToLower()) || (c.CustomerNumber != null && c.CustomerNumber.ToLower().Contains(filter.Search.ToLower()))).AsQueryable();

                            break;
                    }
                }
                else
                {
                    records = records.Where(
                        c => c.FirstName.ToLower().Contains(filter.Search.ToLower()) ||
                             c.LastName.ToLower().Contains(filter.Search.ToLower()) ||
                             c.AccountName.ToLower().Contains(filter.Search.ToLower()) ||
                             c.PortfolioCode.ToLower() == filter.Search.ToLower()
                    ).AsQueryable();
                }

            }

            records = GenericFilters<CustomerPortfolio>
                     .ApplyOwnerFilter(filter.Filter_by, user, records);

            if (filter.Start_Date is not null)
                records = records.Where(c => c.Updated_At >= filter.Start_Date.Value.StartofDay());

            if (filter.End_Date is not null)
                records = records.Where(c => c.Updated_At <= filter.End_Date.Value.EndofDay());

            return records;
        }

        public async Task<PagedResponse<IReadOnlyList<CustomerPortfolio>>> GetAll(GetCustomerPortfolioFilter filter, AppUser user)
        {
            var records = await _customerRepo.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            records = ApplyListFilters(filter, user, records);

            var count = records.Count();

            var pagedResult = records.Paginate(filter.Page, filter.Page_Size);




            return new PagedResponse<IReadOnlyList<CustomerPortfolio>>("Success", pagedResult.ToList(), count, filter.Page, filter.Page_Size);
        }


        public async Task<AppResponse<object>> GetStats(GetCustomerPortfolioFilter filter, AppUser user)
        {
            var records = await _customerRepo.GetAllQueryable(null, null, null);
            records = records.OrderByDescending(c => c.Updated_At).AsQueryable();

            records = ApplyListFilters(filter, user, records);

            var anaytics = new Dictionary<string, int>();
            anaytics.Add("All", records.Count());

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

        public async Task<AppResponse<SubAccountStatistics>> GetSubAccountStatistics(Guid id)
        {
            var records = await _repoSubAccountRequest.GetAllQueryable(c => c.CustomerPortfolioId == id, null, null);

            var subacctReqIds = records.Where(x => x.RequestStatus == RequestStatus.Approved).Select(y => y.RequestId).ToList();

            var subaccounts = await _repoSubAccount.GetAllQueryable(x => subacctReqIds.Contains(x.RequestId), null, null);

            var anaytics = new SubAccountStatistics();
            anaytics.TotalPortfolioHolding = subaccounts.Sum(x => x.Amount);
            anaytics.InReview = records.Count(c => c.RequestStatus == RequestStatus.InReview);
            anaytics.Approved = records.Count(c => c.RequestStatus == RequestStatus.Approved);
            anaytics.InIssue = records.Count(c => c.RequestStatus == RequestStatus.InIssue);

            return new AppResponse<SubAccountStatistics>(anaytics, "Stats");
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

        public async Task<PagedResponse<List<CustomerPortfolioTradeHistoryRow>>> GetTradeHistory(Guid portfolioId, CustomerPortfolioTradeHistoryFilter filter)
        {
            var portfolio = await _customerRepo.GetByIdAsync(portfolioId);
            if (portfolio is null)
                throw new ValidationException("Customer portfolio not found");

            var records = await _repoSecurityTransaction.GetAllQueryable(t => t.CustomerPortfolioId == portfolioId.ToString(), null, null);
            records = records.OrderByDescending(t => t.TradeDate).AsQueryable();

            if (!string.IsNullOrWhiteSpace(filter.Search))
                records = records.Where(t =>
                    (t.TransactionId ?? "").ToLower().Contains(filter.Search.ToLower()) ||
                    (t.JournalPostingReference ?? "").ToLower().Contains(filter.Search.ToLower()));

            var startDate = filter.Start_Date is not null ? DateOnly.FromDateTime(filter.Start_Date.Value) : (DateOnly?)null;
            var endDate = filter.End_Date is not null ? DateOnly.FromDateTime(filter.End_Date.Value) : (DateOnly?)null;

            if (startDate is not null && startDate == endDate)
                records = records.Where(t => t.TradeDate == startDate.Value);
            else
            {
                if (startDate is not null)
                    records = records.Where(t => t.TradeDate >= startDate.Value);

                if (endDate is not null)
                    records = records.Where(t => t.TradeDate <= endDate.Value);
            }

            var count = records.Count();
            var pagedResult = records.Paginate(filter.Page, filter.Page_Size).ToList();

            var rows = pagedResult.Select(t => new CustomerPortfolioTradeHistoryRow
            {
                TradeType = (t.BookingTransactionType == BookingTransactionType.Sell || t.TradeDirection == TradeDirection.Sell)
                    ? "Sell" : t.BookingTransactionType.ToString(),
                TransactionId = t.TransactionId,
                SecurityName = t.SecurityName,
                Holdings = Math.Abs(t.FaceValue),
                TransactionDate = t.TradeDate,
            }).ToList();

            return new PagedResponse<List<CustomerPortfolioTradeHistoryRow>>("Success", rows, count, filter.Page, filter.Page_Size);
        }
    }
}
