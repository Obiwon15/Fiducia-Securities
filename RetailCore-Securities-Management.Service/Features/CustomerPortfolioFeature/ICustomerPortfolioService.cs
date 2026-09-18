using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature.Model;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.CustomerPortfolioFeature
{
    public interface ICustomerPortfolioService
    {
        Task<AppResponse<Guid>> AddCustomerPortfolio(CustomerPortfolioModel model, AppUser user);
        Task<AppResponse<Guid>> AddSubAccount(AddSubAccountModel model, AppUser user);
        Task<AppResponse<Guid>> EditSubAccount(AddSubAccountModel model, Guid id, AppUser user);
        Task<AppResponse<Guid>> EditCustomerPortfolio(Guid custprotId, CustomerPortfolioModel model, AppUser user);
        Task<PagedResponse<IReadOnlyList<CustomerPortfolio>>> GetAll(GetCustomerPortfolioFilter filter, AppUser user);
        Task<AppResponse<CustomerPortfolio>> GetDetails(Guid id);
        Task<AppResponse<bool>> VerifyCustomerName(VerifyCustomerPortfolioModel model);
        Task<AppResponse<object>> GetStats(GetCustomerPortfolioFilter filter, AppUser user);
        Task<AppResponse<List<SubAccount>>> GetSubAccounts(Guid id);
        Task<AppResponse<SubAccount>> GetSubAccountDetail(Guid id);
        Task<AppResponse<SubAccount>> GetSubAccountByName(string name, AppUser user);
        Task<PagedResponse<List<CustomerPortfolioTradeHistoryRow>>> GetTradeHistory(Guid portfolioId, CustomerPortfolioTradeHistoryFilter filter);
        Task<AppResponse<SubAccountStatistics>> GetSubAccountStatistics(Guid id);
        Task<PagedResponse<List<SubAccountInstrumentTradeHistoryRow>>> GetSubAccountInstrumentTradeHistory(Guid subAccountId, string instrumentCode, SubAccountInstrumentTradeHistoryFilter filter);
        Task<AppResponse<CustomerPortfolioOverviewResponse>> GetPortfolioOverview(Guid id, int page, int pageSize, string? search);
    }
}
