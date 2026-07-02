namespace Securities_CouponAccrual_Amortization_And_EIR.Repositories;

public interface IEirInterestRepository
{
    Task<decimal> ProcessDailyEirInterest(DateOnly coreBankingDate);
}
