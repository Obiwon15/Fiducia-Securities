namespace Securities_Daily_Interest_Accruals_Job.Repositories;

public interface IInterestAccrualRepository
{
    Task<List<AccrualBatchBookingDto>> GetAccrualBatchBooking(DateOnly processingDate);
    Dictionary<Guid, decimal> PrevAccruals(List<Guid> bookingIds);
}
