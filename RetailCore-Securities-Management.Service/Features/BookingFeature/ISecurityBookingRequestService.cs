using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Features.BookingFeature.Models;
using RetailCore_Securities_Management.Service.Features.ProductRequestFeature.Models;

namespace RetailCore_Securities_Management.Service.Features.BookingFeature
{
    public interface ISecurityBookingRequestService
    {
        Task<AppResponse<bool>> ApproveRequest(Guid requestId, AppUser user, string token);
        Task<AppResponse<bool>> Delete(Guid requestId, AppUser user);
        Task<PagedResponse<IReadOnlyList<SecurityBookingRequest>>> GetAll(GetSecurityBookingRequestFilters filter, AppUser user);
        Task<AppResponse<SecurityBookingRequestDetailsModel>> GetDetails(Guid id);
        Task<AppResponse<object>> GetStats(string filterBy, AppUser user, Portfolio_Type_Category? category);
        Task<AppResponse<bool>> RejectRequest(Guid requestId, AppUser user, RejectRequestModel model);
        Task<AppResponse<Guid>> Edit(Guid bookingId,AppUser user);
        Task<AppResponse<BulkUploadSummaryModel>> GetBulkUploadSummary(Guid bulkUploadId, AppUser user);
        Task<ProductCommissionAndFMDQChareges> FetchChargesAndCommissionInfo(Guid id, string token);
        Task<SecurityBooking> HandleBulkTPSBookingApproval(SecurityBookingRequest request,List<Product> products, AppUser user, string token);
        Task<(string, string)> PostApprovedTPSSettlements(List<SecurityBooking> securityBookings, List<Product> products, List<CustomerPortfolio> customerPortfolios, AppUser user, string token);
    }
}