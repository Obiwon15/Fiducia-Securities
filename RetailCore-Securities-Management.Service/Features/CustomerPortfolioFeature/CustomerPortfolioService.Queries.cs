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

        public async Task<AppResponse<CustomerPortfolioOverviewResponse>> GetPortfolioOverview(Guid id, int page, int pageSize, string? search)
        {
            var customer = await _customerRepo.GetBy(c => c.Id == id);
            if (customer is null)
                throw new ValidationException("Customer portfolio not found");

            // Aggregate total: same approved-only sum as GetSubAccountStatistics.
            var requests = await _repoSubAccountRequest.GetAllQueryable(c => c.CustomerPortfolioId == id, null, null);
            var approvedRequestIds = requests.Where(x => x.RequestStatus == RequestStatus.Approved).Select(y => y.RequestId).ToList();
            var approvedSubAccounts = await _repoSubAccount.GetAllQueryable(x => approvedRequestIds.Contains(x.RequestId), null, null);
            var totalHoldings = approvedSubAccounts.Sum(x => x.Amount);

            // Sub-account table: all sub-accounts under this customer portfolio, paginated/searchable by name.
            var subAccounts = await _repoSubAccount.GetAllQueryable(c => c.CustomerPortfolioId == id, null, null);
            subAccounts = subAccounts.OrderByDescending(c => c.Updated_At).AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
                subAccounts = subAccounts.Where(c => c.Name.ToLower().Contains(search.ToLower()));

            var count = subAccounts.Count();
            var pagedSubAccounts = subAccounts.Paginate(page, pageSize).ToList();

            var response = new CustomerPortfolioOverviewResponse
            {
                Id = customer.Id,
                CustomerName = !string.IsNullOrWhiteSpace(customer.AccountName)
                    ? customer.AccountName
                    : $"{customer.FirstName} {customer.LastName}".Trim(),
                CustomerId = customer.CustomerId,
                DefaultAccountNumber = customer.AccountNumber,
                TotalPortfolioHoldings = totalHoldings,
                SubAccounts = pagedSubAccounts.Select(sa => new CustomerSubAccountRow
                {
                    Id = sa.Id,
                    SubPortfolioName = sa.Name,
                    DefaultAccountNumber = sa.AccountNumber,
                    TotalHoldings = sa.Amount
                }).ToList(),
                TotalSubAccountCount = count,
                Page = page,
                PageSize = pageSize
            };

            return new AppResponse<CustomerPortfolioOverviewResponse>(response, "Customer Portfolio Overview");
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
                // CASA customer trades store the TREASURY's side on BookingTransactionType/TradeDirection
                // (an FE Buy is the treasury buying FROM the customer); this is a customer-facing trade
                // list, so it must show the customer's own side (CustomerTransactionType) — same fix as
                // MapSubAccountInstrumentTradeHistoryRow / GetTradeDetails / GetSubAccountInstruments.
                TradeType = t.IsCasaCustomerTrade && t.CustomerTransactionType.HasValue
                    ? (t.CustomerTransactionType == BookingTransactionType.Sell ? "Sell" : "Buy")
                    : ((t.BookingTransactionType == BookingTransactionType.Sell || t.TradeDirection == TradeDirection.Sell)
                        ? "Sell" : t.BookingTransactionType.ToString()),
                TransactionId = t.TransactionId,
                SecurityName = t.SecurityName,
                Holdings = Math.Abs(t.FaceValue),
                TransactionDate = t.TradeDate,
            }).ToList();

            return new PagedResponse<List<CustomerPortfolioTradeHistoryRow>>("Success", rows, count, filter.Page, filter.Page_Size);
        }

        public async Task<PagedResponse<List<SubAccountInstrumentTradeHistoryRow>>> GetSubAccountInstrumentTradeHistory(Guid subAccountId, string instrumentCode, SubAccountInstrumentTradeHistoryFilter filter)
        {
            var subAccount = await _repoSubAccount.GetBy(sa => sa.Id == subAccountId);
            if (subAccount is null)
                throw new ValidationException("Sub-account not found");

            var subAccountIdText = subAccountId.ToString();
            var records = await _repoSecurityTransaction.GetAllQueryable(
                t => t.SubAccountId == subAccountIdText && t.SecurityCode == instrumentCode, null, null);
            records = records.OrderByDescending(t => t.Created_At).AsQueryable();

            records = ApplySubAccountInstrumentTradeHistoryFilters(filter, records);

            var count = records.Count();
            var pagedResult = records.Paginate(filter.Page, filter.Page_Size).ToList();
            var rows = pagedResult.Select(MapSubAccountInstrumentTradeHistoryRow).ToList();

            return new PagedResponse<List<SubAccountInstrumentTradeHistoryRow>>("Success", rows, count, filter.Page, filter.Page_Size);
        }

        private static IQueryable<SecurityTransaction> ApplySubAccountInstrumentTradeHistoryFilters(
            SubAccountInstrumentTradeHistoryFilter filter, IQueryable<SecurityTransaction> records)
        {
            if (!string.IsNullOrWhiteSpace(filter.Search))
                records = records.Where(t =>
                    (t.TransactionId ?? "").ToLower().Contains(filter.Search.ToLower()) ||
                    (t.JournalPostingReference ?? "").ToLower().Contains(filter.Search.ToLower()));

            var startDate = filter.Start_Date is not null ? DateOnly.FromDateTime(filter.Start_Date.Value) : (DateOnly?)null;
            var endDate = filter.End_Date is not null ? DateOnly.FromDateTime(filter.End_Date.Value) : (DateOnly?)null;

            if (startDate is not null && startDate == endDate)
                return records.Where(t => t.TradeDate == startDate.Value);

            if (startDate is not null)
                records = records.Where(t => t.TradeDate >= startDate.Value);

            if (endDate is not null)
                records = records.Where(t => t.TradeDate <= endDate.Value);

            return records;
        }

        private static SubAccountInstrumentTradeHistoryRow MapSubAccountInstrumentTradeHistoryRow(SecurityTransaction t) => new()
        {
            TransactionId = t.Id,
            //TradeType = (t.BookingTransactionType == BookingTransactionType.Sell || t.TradeDirection == TradeDirection.Sell)
            //    ? "Sell" : "Buy",
            TradeType = t.IsCasaCustomerTrade && t.CustomerTransactionType.HasValue
                ? (t.CustomerTransactionType == BookingTransactionType.Sell ? "Sell" : "Buy")
                : ((t.BookingTransactionType == BookingTransactionType.Sell || t.TradeDirection == TradeDirection.Sell)
                    ? "Sell" : "Buy"),
            Reference = t.JournalPostingReference ?? t.TransactionId,
            SecurityName = t.SecurityName,
            TradeValue = Math.Abs(t.Consideration),
            TransactionDate = t.Created_At,
        };
    }
}
