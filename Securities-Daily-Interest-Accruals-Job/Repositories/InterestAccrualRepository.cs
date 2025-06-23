namespace Securities_Daily_Interest_Accruals_Job.Repositories;

public class InterestAccrualRepository : IInterestAccrualRepository
{
    private readonly IGenericRepository<InterestAccrual> _interestAccruals;

    public InterestAccrualRepository(IGenericRepository<InterestAccrual> interestAccruals)
    {
        _interestAccruals = interestAccruals;
    }

    public Task<List<AccrualBatchBookingDto>> GetAccrualBatchBooking(DateOnly processingDate)
    {
        var sql = """

            """;
        var result = _interestAccruals.ExecuteSqlQueryAsync<AccrualBatchBookingDto>(sql);
    }

    public Dictionary<Guid, decimal> PrevAccruals(List<Guid> bookingIds)
    {
        throw new NotImplementedException();
    }
}