namespace Securities_Daily_Interest_Accruals_Job;


// DTO for batch accrual processing
public class AccrualBatchBookingDto
{
    public Guid BookingId { get; set; }
    public Guid ProductId { get; set; }
    public string SecurityCode { get; set; }
    public string Currency { get; set; }
    public decimal Position { get; set; }
    public decimal FaceValue { get; set; }
    public decimal Price { get; set; }
    public decimal? CurrentAccruedInterest { get; set; }
    public DateOnly ValueDate { get; set; }
    public DateOnly MaturityDate { get; set; }
    public Portfolio_Type_Category PortfolioTypeCategory { get; set; }
    public string? CustomerInvestmentAccount { get; set; }
    public string? Approved_By_BranchName { get; set; }
    public string Created_By_Branch { get; set; }
    public BookingType BookingType { get; set; }
    public decimal Discount_Premium { get; set; }
    public decimal DirtyPrice { get; set; }
    public decimal Yield { get; set; }
    public decimal? BuyPrice { get; set; }
    public decimal? SellPrice { get; set; }
    public decimal? BuyYield { get; set; }
    public decimal? SellYield { get; set; }
    public decimal? NetSettlement { get; set; }
    public decimal? BuyConsideration { get; set; }
    public decimal? SellConsideration { get; set; }
    public decimal? WithHoldingTax { get; set; }
    public string? SellCounterParty { get; set; }
    public string? BuyCounterParty { get; set; }
    public Guid? SecurityBookingRequestId { get; set; }
    public decimal? FMDQCharge { get; set; }
    public decimal? CustodyFee { get; set; }
    public string Created_By_BranchName { get; set; }
    public string? Department { get; set; }
    public string Created_By_Id { get; set; }
    public Guid? CustomerPortfolioId { get; set; }
    public Guid? SubAccountId { get; set; }
    public string SecurityName { get; set; }
    public decimal? MtmAdjustmentAmount { get; set; }
    // Product fields
    public decimal CouponRate { get; set; }
    public SecurityPurchaseIntervals? CouponFrequency { get; set; }
    public CountBasis CountBasis { get; set; }
    public DateOnly? NextCouponDate { get; set; }
    public DateOnly LastCouponDate { get; set; }
    public DateOnly ProductMaturityDate { get; set; }
    public Security_Category? InterestBearingInstrumentType { get; set; }
    // PortfolioCategory fields
    public string? CouponRecievableAccount { get; set; }
    public string? PorLAccount { get; set; }
    // Previous accrual
    public decimal DailyAccrual { get; set; }
    public decimal PreviousCumulativeAccruedInterest { get; set; }
    public decimal NewCumulativeAccrual { get; set; }
    //just test
    public Guid ProcessingJobId { get; set; } = Guid.NewGuid();
    public DateOnly ProcessingDate { get; set; }
    public DateOnly? NextBusinessDay { get; set; }
    public int AccrualDays { get; set; } = 1;
    public bool IsHolidayPeriod { get; set; }
    public DateOnly CoreBankingDate { get; set; }


}
