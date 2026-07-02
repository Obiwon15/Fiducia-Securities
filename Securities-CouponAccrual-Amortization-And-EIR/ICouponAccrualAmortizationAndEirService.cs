namespace Securities_CouponAccrual_Amortization_And_EIR;

public interface ICouponAccrualAmortizationAndEirService
{
    Task ProcessDailyEirInterest(EocRequestModel model);
}
