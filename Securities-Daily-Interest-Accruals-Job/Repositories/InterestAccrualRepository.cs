namespace Securities_Daily_Interest_Accruals_Job.Repositories;

public class InterestAccrualRepository : IInterestAccrualRepository
{
    private readonly IGenericRepository<InterestAccrual> _interestAccruals;

    public InterestAccrualRepository(IGenericRepository<InterestAccrual> interestAccruals)
    {
        _interestAccruals = interestAccruals;
    }

    public async Task<IEnumerable<AccrualBatchBookingDto>> GetAccrualBatchBooking(DateOnly coreBankingDate)
    {
        var sql = """
                SELECT 
                sb."Id" AS "BookingId",
                p."Id" AS "ProductId",
                p."SecurityCode",
                sb."Currency",
                sb."Position",
                sb."FaceValue",
                sb."Price",
                sb."CurrentAccruedInterest",
                sb."ValueDate",
                sb."MaturityDate",
                sb."Portfolio_Type_Category" AS "PortfolioTypeCategory",
                sb."CustomerInvestmentAccount",
                sb."Approved_By_BranchName",
                sb."Created_By_Branch",
                sb."BookingType",
                sb."Discount_Premium",
                sb."DirtyPrice",
                sb."Yield",
                sb."BuyPrice",
                sb."SellPrice",
                sb."BuyYield",
                sb."SellYield",
                sb."NetSettlement",
                sb."BuyConsideration",
                sb."SellConsideration",
                sb."WithHoldingTax",
                sb."SellCounterParty",
                sb."BuyCounterParty",
                sb."SecurityBookingRequestId",
                sb."FMDQCharge",
                sb."CustodyFee",
                sb."Created_By_BranchName",
                sb."Department",
                sb."Created_By_Id",
                sb."CustomerPortfolioId",
                sb."SubAccountId",
                COALESCE(p."CouponRate", 0) AS "CouponRate",
                p."CouponFrequency",
                p."CountBasis",
                p."NextCouponDate",
                COALESCE(p."LastCouponDate", '0001-01-01') AS "LastCouponDate",
                p."MaturityDate" AS "ProductMaturityDate",
                p."InterestBearingInstrumentType",
                pc."CouponRecievableAccount",
                pc."PorLAccount",
                NULL AS "PreviousCumulativeAccruedInterest"
            FROM 
                "SecurityBookings" sb
            INNER JOIN 
                "Products" p ON sb."ProductId" = p."Id"
            INNER JOIN "PortfolioCategories" pc 
                ON sb."Portfolio_Type_Category" = pc."Category" 
                AND p."InterestBearingInstrumentType" = pc."Sub_Category"
            WHERE 
                sb."ValueDate" <= @coreBankingDate
                AND sb."ProductType" = 0  
                AND sb."Deleted" = false
                AND sb."Position" != 0
                AND sb."MaturityDate" > @coreBankingDate;
            """;
        var result = await _interestAccruals.ExecuteSqlQueryAsync<AccrualBatchBookingDto>(sql, new { coreBankingDate = coreBankingDate.ToDateTime(TimeOnly.MinValue) });
        return result;
    }

    public Dictionary<Guid, decimal> PrevAccruals(List<Guid> bookingIds)
    {
        throw new NotImplementedException();
    }
}