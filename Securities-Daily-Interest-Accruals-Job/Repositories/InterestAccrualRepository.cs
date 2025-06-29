using Dapper;
using Microsoft.EntityFrameworkCore;
using RetailCore_Securities_Management.Service.Features.JobModels;

namespace Securities_Daily_Interest_Accruals_Job.Repositories;

public class InterestAccrualRepository : IInterestAccrualRepository
{
    private readonly IGenericRepository<InterestAccrual> _interestAccruals;
    private readonly SecurityDbContext _dbContext;

    public InterestAccrualRepository(IGenericRepository<InterestAccrual> interestAccruals, SecurityDbContext dbContext)
    {
        _interestAccruals = interestAccruals;
        _dbContext = dbContext;
    }

    public async Task<decimal> InsertAccrualBatchBooking(AccrualProcessingInfo model)
    {
        var sql = """
            WITH inserted AS (
                INSERT INTO public."InterestAccruals" (
                    "Id",
                    "SecurityBookingId",
                    "SecurityCode",
                    "AccrualDate",
                    "DailyAccrualAmount",
                    "CumulativeAccruedInterest",
                    "FaceValue",
                    "CouponRate",
                    "NextCouponDate",
                    "MaturityDate",
                    "Portfolio",
                    "TransactionReference",
                    "DayCountBasis",
                    "Currency",
                    "PortfolioTypeCategory",
                    "IsActive",
                    "ProcessingJobId",
                    "ProcessingDate",
                    "NextBusinessDay",
                    "DaysAccrued",
                    "IsHolidayPeriod",
                    "JournalPostingStatus",
                    "BookingType",
                    "Position",
                    "JournalPostingError",
                    "Created_By",
                    "Created_By_Id",
                    "Created_By_Branch",
                    "Created_By_BranchName",
                    "Created_At",
                    "Updated_At",
                    "Deleted"
                )
                SELECT
                    gen_random_uuid() AS "Id",
                    sb."Id" AS "SecurityBookingId",
                    p."SecurityCode",
                    @CoreBankingDate::date AS "AccrualDate",
                    ROUND(ABS(sb."Position") * COALESCE(p."CouponRate", 0) / 100.0 * @AccrualDays /
                        CASE
                            WHEN p."CountBasis" = 1 THEN 365.0
                            WHEN p."CountBasis" = 2 THEN 360.0
                            WHEN p."CountBasis" = 3 THEN 360.0
                            ELSE 365.0
                        END,
                    8) AS "DailyAccrualAmount",
                    (
                        COALESCE(ia."CumulativeAccruedInterest", 0) +
                        ROUND(
                            ABS(sb."Position") * COALESCE(p."CouponRate", 0) / 100.0 * @AccrualDays /
                            CASE
                                WHEN p."CountBasis" = 1 THEN 365.0
                                WHEN p."CountBasis" = 2 THEN 360.0
                                WHEN p."CountBasis" = 3 THEN 360.0
                                ELSE 365.0
                            END,
                        8)
                    ) AS "CumulativeAccruedInterest",
                    sb."FaceValue",
                    p."CouponRate",
                    p."NextCouponDate",
                    p."MaturityDate",
                    sb."Portfolio_Type_Category",
                    @TransactionReference::text,
                    p."CountBasis",
                    sb."Currency",
                    sb."Portfolio_Type_Category",
                    TRUE,
                    @ProcessingJobId::uuid,
                    @ProcessingDate::date,
                    @NextBusinessDay::date,
                    @AccrualDays,
                    @IsHolidayPeriod,
                    NULL,
                    sb."BookingType",
                    sb."Position",
                    NULL,
                    sb."Created_By",
                    sb."Created_By_Id",
                    sb."Created_By_Branch",
                    sb."Created_By_BranchName",
                    now(),
                    now(),
                    false
                FROM 
                    "SecurityBookings" sb
                INNER JOIN 
                    "Products" p ON sb."ProductId" = p."Id"
                INNER JOIN 
                    "PortfolioCategories" pc ON sb."Portfolio_Type_Category" = pc."Category" 
                                              AND p."InterestBearingInstrumentType" = pc."Sub_Category"
                LEFT JOIN LATERAL (
                    SELECT "CumulativeAccruedInterest"
                    FROM "InterestAccruals" ia
                    WHERE ia."SecurityBookingId" = sb."Id"
                      AND ia."AccrualDate" < @CoreBankingDate
                    ORDER BY ia."AccrualDate" DESC
                    LIMIT 1
                ) ia ON true
                WHERE 
                    sb."ValueDate" <= @CoreBankingDate
                    AND sb."ProductType" = 0  
                    AND sb."Deleted" = false
                    AND sb."Position" != 0
                    AND sb."MaturityDate" > @CoreBankingDate
                    AND p."CouponRate" > 0
                    AND p."CouponFrequency" != 0
                    AND sb."ProductId" = ANY(@ProductIds)
                    AND sb."Portfolio_Type_Category" = @Portfolio_Type_Category
            )
            SELECT SUM("DailyAccrualAmount") AS "TotalAccrualAmount" FROM inserted;
            """;
        var result = await _interestAccruals.ExecuteScalarAsync<decimal>(sql, model);
        return result;
    }



    /// <summary>
    /// to be removed
    /// </summary>
    /// <param name="model"></param>
    /// <returns></returns>
    public async Task<IEnumerable<AccrualBatchBookingDto>> GetAccrualBatchBooking(AccrualProcessingInfo model)
    {
        var sql = """
            SELECT                            
                sb."Id" AS "SecurityBookingId",
                p."SecurityCode",
                sb."FaceValue",
                p."CouponRate",
                p."NextCouponDate",
                p."MaturityDate",
                sb."Portfolio_Type_Category" AS "Portfolio",
                sb."SecurityBookingRequestId" AS "TransactionReference",
                p."CountBasis" AS "DayCountBasis",
                sb."Currency",
                sb."Portfolio_Type_Category" AS "PortfolioTypeCategory",
                TRUE AS "IsActive",
                NULL AS "JournalPostingStatus",
                sb."BookingType",
                sb."Position",
                NULL AS "JournalPostingError",
                gen_random_uuid() AS "ProcessingInfo",
                @ProcessingDate :: date AS "ProcessingDate",
                @ProcessingJobId :: uuid AS "ProcessingJobId",
                @AccrualDays AS "AccrualDays",
                @IsHolidayPeriod AS "IsHolidayPeriod",
                @NextBusinessDay ::date AS "NextBusinessDay",
                @CoreBankingDate ::date AS "CoreBankingDate",
                ROUND(ABS(sb."Position") * COALESCE(p."CouponRate", 0) / 100.0 * @AccrualDays /
                    CASE
                        WHEN p."CountBasis" = 1 THEN 365.0
                        WHEN p."CountBasis" = 2 THEN 360.0
                        WHEN p."CountBasis" = 3 THEN 360.0
                        ELSE 365.0
                    END,
                8) AS "DailyAccrual",
                (
                    COALESCE(ia."CumulativeAccruedInterest", 0) +
                    ROUND(
                        ABS(sb."Position") * COALESCE(p."CouponRate", 0) / 100.0 * @AccrualDays /
                        CASE
                            WHEN p."CountBasis" = 1 THEN 365.0
                            WHEN p."CountBasis" = 2 THEN 360.0
                            WHEN p."CountBasis" = 3 THEN 360.0
                            ELSE 365.0
                        END,
                    8)
                ) AS "NewCumulativeAccrual"
            FROM 
                "SecurityBookings" sb
            INNER JOIN 
                "Products" p ON sb."ProductId" = p."Id"
            INNER JOIN 
                "PortfolioCategories" pc ON sb."Portfolio_Type_Category" = pc."Category" 
                                          AND p."InterestBearingInstrumentType" = pc."Sub_Category"
            LEFT JOIN LATERAL (
                SELECT "CumulativeAccruedInterest"
                FROM "InterestAccruals" ia
                WHERE ia."SecurityBookingId" = sb."Id"
                  AND ia."AccrualDate" < @CoreBankingDate
                ORDER BY ia."AccrualDate" DESC
                LIMIT 1
            ) ia ON true
            WHERE 
                sb."ValueDate" <= @CoreBankingDate
                AND sb."ProductType" = 0  
                AND sb."Deleted" = false
                AND sb."Position" != 0
                AND sb."MaturityDate" > @CoreBankingDate
                AND p."CouponRate" > 0
                AND p."CouponFrequency" != 0;
            """;
        var result = await _interestAccruals.ExecuteSqlQueryAsync<AccrualBatchBookingDto>(sql, model);
        return result;
    }

    public async Task<int> UpdateEntityAsync<T>(T entity, string keyColumn = "Id", CancellationToken cancellationToken = default) where T : class
    {
        if (entity == null) throw new ArgumentNullException(nameof(entity));

        // Use EF Core metadata to get actual table name
        var tableName = _dbContext.Model.FindEntityType(typeof(T))?.GetTableName()
                        ?? throw new InvalidOperationException($"Unable to find table for type {typeof(T).Name}");

        var type = typeof(T);
        var properties = type.GetProperties()
            .Where(p => p.Name != keyColumn && p.CanRead && p.GetValue(entity) != null)
            .ToList();

        if (!properties.Any())
            throw new InvalidOperationException("No updatable properties found.");

        var setClause = string.Join(", ", properties.Select(p => $"\"{p.Name}\" = @{p.Name}"));

        var sql = $"""
        UPDATE "{tableName}"
        SET {setClause}
        WHERE "{keyColumn}" = @{keyColumn};
    """;

        return await _dbContext.Connection.ExecuteAsync(
            new CommandDefinition(sql, entity, cancellationToken: cancellationToken));
    }

    public Dictionary<Guid, decimal> PrevAccruals(List<Guid> bookingIds)
    {
        throw new NotImplementedException();
    }
}