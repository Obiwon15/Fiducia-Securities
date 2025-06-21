using RetailCore_Securities_Management.Domain.Models;

namespace Securities_Daily_Interest_Accruals_Job;

public interface IInterestAccrualService
{
    Task ProcessDailyAccruals(DateOnly processingDate);
    public Task<PagedResponse<IReadOnlyCollection<AccrualDetailsResponse>>> GetAccruals(DateTime? startDate, DateTime? endDate, string? securityCode, Portfolio_Type_Category? portfolioType, string? status, int pageNumber = 1, int pageSize = 20);
}

public interface IInterestAccrualRepository
{
    Task<List<AccrualBatchBookingDto>> GetAccrualBatchBooking(DateOnly processingDate);
    Dictionary<Guid, decimal> PrevAccruals(List<Guid> bookingIds);
}
