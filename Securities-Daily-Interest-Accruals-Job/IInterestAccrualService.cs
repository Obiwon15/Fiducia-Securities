namespace Securities_Daily_Interest_Accruals_Job;

public interface IInterestAccrualService
{
    Task ProcessDailyAccruals(DateOnly processingDate);
}
