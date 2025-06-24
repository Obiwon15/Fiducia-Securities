namespace Securities_Daily_Interest_Accruals_Job.Repositories;

public class InterestAccrualRepository : IInterestAccrualRepository
{
    private readonly IGenericRepository<InterestAccrual> _interestAccruals;

    public InterestAccrualRepository(IGenericRepository<InterestAccrual> interestAccruals)
    {
        _interestAccruals = interestAccruals;
    }

    public async Task<IEnumerable<AccrualBatchBookingDto>> GetAccrualBatchBooking(DateOnly processingDate)
    {
        var sql = """

            """;
        var result = await _interestAccruals.ExecuteSqlQueryAsync<AccrualBatchBookingDto>(sql);
        return result;
    }

    public Dictionary<Guid, decimal> PrevAccruals(List<Guid> bookingIds)
    {
        throw new NotImplementedException();
    }
}