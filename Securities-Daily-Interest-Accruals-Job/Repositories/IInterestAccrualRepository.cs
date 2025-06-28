using RetailCore_Securities_Management.Service.Features.JobModels;

namespace Securities_Daily_Interest_Accruals_Job.Repositories;

public interface IInterestAccrualRepository
{
    Task<IEnumerable<AccrualBatchBookingDto>> GetAccrualBatchBooking(AccrualInsertInfo model);
    Dictionary<Guid, decimal> PrevAccruals(List<Guid> bookingIds);
}
