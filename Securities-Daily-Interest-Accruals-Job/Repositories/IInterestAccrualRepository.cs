namespace Securities_Daily_Interest_Accruals_Job.Repositories;

public interface IInterestAccrualRepository
{
    Task<IEnumerable<AccrualBatchBookingDto>> GetAccrualBatchBooking(DateOnly processingDate, int accrualDays);
    Dictionary<Guid, decimal> PrevAccruals(List<Guid> bookingIds);
}
