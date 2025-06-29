using RetailCore_Securities_Management.Service.Features.JobModels;

namespace Securities_Daily_Interest_Accruals_Job.Repositories;

public interface IInterestAccrualRepository
{
    Task<decimal> InsertAccrualBatchBooking(AccrualProcessingInfo model);
    Task<IEnumerable<AccrualBatchBookingDto>> GetAccrualBatchBooking(AccrualProcessingInfo model);
    Dictionary<Guid, decimal> PrevAccruals(List<Guid> bookingIds);
}
