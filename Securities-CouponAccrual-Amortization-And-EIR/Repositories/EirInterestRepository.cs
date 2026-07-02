namespace Securities_CouponAccrual_Amortization_And_EIR.Repositories;

public class EirInterestRepository : IEirInterestRepository
{
    private readonly IGenericRepository<InterestAccrual> _interestAccruals;

    public EirInterestRepository(IGenericRepository<InterestAccrual> interestAccruals)
    {
        _interestAccruals = interestAccruals;
    }

    public async Task<decimal> ProcessDailyEirInterest(DateOnly coreBankingDate)
    {
        var sql = """
            WITH eligible AS (
                SELECT
                    sb."Id" AS "SecurityBookingId",
                    sb."SecurityCode",
                    sb."SecurityName",
                    sb."FaceValue",
                    sb."Position",
                    sb."BookValue",
                    sb."PortfolioEIR",
                    sb."CouponRate" AS "BookingCouponRate",
                    sb."Portfolio_Type_Category",
                    sb."BookingType",
                    sb."Currency",
                    sb."MaturityDate",
                    sb."Created_By",
                    sb."Created_By_Id",
                    sb."Created_By_Branch",
                    sb."Created_By_BranchName",
                    p."CouponRate" AS "ProductCouponRate",
                    p."CountBasis" AS "DayCountBasis",
                    p."NextCouponDate",
                    p."MaturityDate" AS "ProductMaturityDate"
                FROM public."SecurityBookings" sb
                INNER JOIN public."Products" p ON p."Id" = sb."ProductId"
                WHERE
                    sb."Deleted" = false
                    AND p."Deleted" = false
                    AND sb."ProductType" = 0
                    AND sb."Position" > 0
                    AND sb."FaceValue" > 0
                    AND sb."MaturityDate" > @CoreBankingDate::date
                    AND p."MaturityDate" > @CoreBankingDate::date
                    AND COALESCE(p."CouponRate", sb."CouponRate", 0) > 0
            ),
            prior AS (
                SELECT
                    e.*,
                    ia."CumulativeAccruedInterest" AS "PriorCumulativeAccruedInterest"
                FROM eligible e
                LEFT JOIN LATERAL (
                    SELECT ia2."CumulativeAccruedInterest"
                    FROM public."InterestAccruals" ia2
                    WHERE ia2."SecurityBookingId" = e."SecurityBookingId"
                    ORDER BY ia2."AccrualDate" DESC
                    LIMIT 1
                ) ia ON true
            ),
            calc AS (
                SELECT
                    p.*,
                    CASE
                        WHEN p."DayCountBasis" = 1 THEN 365.0
                        WHEN p."DayCountBasis" = 2 THEN 360.0
                        WHEN p."DayCountBasis" = 3 THEN 360.0
                        ELSE 365.0
                    END AS "DayCountDivisor",
                    ROUND(
                        ABS(p."Position") * COALESCE(p."ProductCouponRate", p."BookingCouponRate", 0) / 100.0
                        * (1.0 / CASE
                            WHEN p."DayCountBasis" = 1 THEN 365.0
                            WHEN p."DayCountBasis" = 2 THEN 360.0
                            WHEN p."DayCountBasis" = 3 THEN 360.0
                            ELSE 365.0
                          END)
                    , 8) AS "DailyCouponAccrual",
                    ROUND(
                        p."BookValue" * COALESCE(NULLIF(p."PortfolioEIR", 0), p."ProductCouponRate", p."BookingCouponRate", 0) / 100.0
                        * (1.0 / CASE
                            WHEN p."DayCountBasis" = 1 THEN 365.0
                            WHEN p."DayCountBasis" = 2 THEN 360.0
                            WHEN p."DayCountBasis" = 3 THEN 360.0
                            ELSE 365.0
                          END)
                    , 8) AS "DailyEirInterest"
                FROM prior p
            ),
            calc2 AS (
                SELECT
                    c.*,
                    ROUND(c."DailyEirInterest" - c."DailyCouponAccrual", 8) AS "DailyAmortization",
                    ROUND(c."BookValue" + (c."DailyEirInterest" - c."DailyCouponAccrual"), 8) AS "UpdatedBookValue"
                FROM calc c
            ),
            updated_book AS (
                UPDATE public."SecurityBookings" sb
                SET
                    "BookValue" = c."UpdatedBookValue",
                    "Updated_At" = now()
                FROM calc2 c
                WHERE sb."Id" = c."SecurityBookingId"
                RETURNING sb."Id", c."DailyEirInterest"
            )
            SELECT COALESCE(SUM(u."DailyEirInterest"), 0)
            FROM updated_book u;
        """;

        return await _interestAccruals.ExecuteScalarAsync<decimal>(sql, new
        {
            CoreBankingDate = coreBankingDate
        });
    }
}
