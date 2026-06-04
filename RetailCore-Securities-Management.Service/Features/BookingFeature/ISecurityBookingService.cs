using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using Microsoft.AspNetCore.Mvc;
using RetailCore_Securities_Management.Domain.Entities;
using Microsoft.AspNetCore.Http;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;

namespace RetailCore_Securities_Management.Service.Features.BookingFeature
{
    public interface ISecurityBookingService
    {
        Task<AppResponse<Guid>> Add(NewBookingModel model, AppUser user,string token);
        Task DeleteAll();
        Task<AppResponse<Guid>> Edit(Guid bookingId, NewBookingModel model, AppUser user);
        Task<PagedResponse<IReadOnlyList<SecurityBooking>>> GetAll(GetSecurityBookingFilters filter, AppUser user);
        Task<PagedResponse<IReadOnlyList<IBISecurity>>> GetAllIBISecurities(GetSecurityBookingFilters filter, AppUser user);
        Task<PagedResponse<IReadOnlyList<MarkToMarketInstrument>>> GetInterestBearingMtmInstruments(GetSecurityBookingFilters filter, AppUser user);
        Task<PagedResponse<IReadOnlyList<DISecurity>>> GetAllDISecurities(GetSecurityBookingFilters filter, AppUser user);
        Task<AppResponse<SecurityBooking>> GetDetails(Guid id);
        Task<AppResponse<object>> GetStats(string filterBy, Portfolio_Type_Category? category, AppUser user);
        Task<PagedResponse<IReadOnlyList<SecurityTransaction>>> GetTransactions(SecurityTransactionFilter filter, AppUser user);
        Task<PagedResponse<IReadOnlyList<SecurityBooking>>> MaturedCustomerInvestment(GetSecurityMaturityBookingFilters filter, AppUser user);
        Task<AppResponse<object>> GetSecurityBookingStats(AppUser user);
        Task<AppResponse<object>> GetSecurityInstrumentStats(SecurityStatsFilter filter, AppUser user);
        Task<AppResponse<object>> GetTradingActivityStats(SecurityStatsFilter filter, AppUser user);
        Task<AppResponse<int>> MaturedCustomerInvestmentCount(string filterBy, AppUser user);
        MemoryStream GenerateTPSTradeTemplateClosedXmlAsync();
        List<TPSImportModel> ReadTPSImportModelsAsync(IFormFile file);
        Task<TPSTradeImportValidationSummary> ValidateTPSTradeImport(List<TPSImportModel> models, string token);
        Task<AppResponse<BulkUploadResponseModel>> AddTPSTradeBulk(List<TPSImportResponseModel> models, AppUser user, string token);
        List<SoloTradeTemplateModel> GetSoloTradeTemplateData();
        Task<SoloTradeImportValidationSummary> ValidateSoloTradeImport(List<SoloTradeImportModel> models, string token);
        Task<AppResponse<BulkUploadResponseModel>> AddSoloTradeBulk(List<SoloTradeImportModel> models, AppUser user, string token);
        Task<PagedResponse<IReadOnlyList<SecurityTransaction>>> GetTransactionReport(GetSecurityTransactionFilters filter, AppUser user);
        Task<AppResponse<SecuritiesPurchaseDto>> GetTransactionDetails(Guid id);
        Task<AppResponse<PortfolioOverviewResponse>> GetPortfolioOverview(SecurityStatsFilter filter, AppUser user);
    }
}