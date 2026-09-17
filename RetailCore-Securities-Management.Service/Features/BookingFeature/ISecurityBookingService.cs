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
        Task<AppResponse<object>> GetStats(GetSecurityBookingFilters filter, AppUser user);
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
        // ── Portfolio drill-down endpoints ──────────────────────────────────
        Task<AppResponse<PortfolioDetailResponse>> GetPortfolioDetail(string category, int page, int pageSize, string? search, DateOnly? chartStart, DateOnly? chartEnd, AppUser user);
        Task<AppResponse<SubPortfolioDetailResponse>> GetSubPortfolioDetail(Guid subPortfolioId, int page, int pageSize, string? search, DateOnly? startDate, DateOnly? endDate, AppUser user);
        Task<AppResponse<InstrumentDetailResponse>> GetInstrumentDetail(Guid bookingId, AppUser user);
        Task<AppResponse<PositionTabResponse>> GetInstrumentPosition(Guid bookingId, int page, int pageSize, DateOnly? purchaseStartDate, DateOnly? purchaseEndDate, AppUser user);
        Task<AppResponse<TradesTabResponse>> GetInstrumentTrades(Guid bookingId, int page, int pageSize, string? search, DateOnly? tradeStartDate, DateOnly? tradeEndDate, DateOnly? valueStartDate, DateOnly? valueEndDate, string? settlementStatus, AppUser user);
        Task<AppResponse<ValuationHistoryTabResponse>> GetInstrumentValuationHistory(Guid bookingId, int page, int pageSize, DateOnly? start, DateOnly? end, AppUser user);
        Task<AppResponse<CashflowsTabResponse>> GetInstrumentCashflows(Guid bookingId, int page, int pageSize, DateOnly? startDate, DateOnly? endDate, string? type, AppUser user);
        Task<AppResponse<GLEntriesTabResponse>> GetInstrumentGLEntries(Guid bookingId, int page, int pageSize, string? eventFilter, DateOnly? valueStartDate, DateOnly? valueEndDate, DateOnly? transactionStartDate, DateOnly? transactionEndDate, AppUser user);
        Task<AppResponse<AuditTabResponse>> GetInstrumentAudit(Guid bookingId, int page, int pageSize, DateOnly? postingStartDate, DateOnly? postingEndDate, DateOnly? valueStartDate, DateOnly? valueEndDate, AppUser user);
        Task<AppResponse<TradeDetailsResponse>> GetTradeDetails(Guid transactionId, AppUser user);
        Task<AppResponse<SubAccountInstrumentsResponse>> GetSubAccountInstruments(Guid subAccountId, int page, int pageSize, string? search, DateOnly? startDate, DateOnly? endDate, AppUser user);
    }
}