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

    public async Task<IEnumerable<AccrualBatchBookingDto>> GetAccrualBatchBooking(AccrualProcessingInfo model)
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
                sb."SecurityName",
                sb."Mtm_Adjustment_Amount" AS "MtmAdjustmentAmount",
                COALESCE(p."CouponRate", 0) AS "CouponRate",
                p."CouponFrequency",
                p."CountBasis",
                p."NextCouponDate",
                COALESCE(p."LastCouponDate", '0001-01-01') AS "LastCouponDate",
                p."MaturityDate" AS "ProductMaturityDate",
                p."InterestBearingInstrumentType",
                pc."CouponRecievableAccount",
                pc."PorLAccount",
                ia."CumulativeAccruedInterest" AS "PreviousCumulativeAccruedInterest",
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
        //var processingInfo = new 
        //{
        //    CoreBankingDate = new DateOnly(2025, 6, 12).ToDateTime(TimeOnly.MinValue),
        //    ProcessingDate = new DateOnly(2025, 6, 12).ToDateTime(TimeOnly.MinValue),
        //    NextBusinessDay = new DateOnly(2025, 6, 13).ToDateTime(TimeOnly.MinValue),
        //    AccrualDays = 1,
        //    IsHolidayPeriod = false,
        //    Status = "InProgress",
        //    StartTime = DateTime.UtcNow,
        //    ProcessedCount = 0,
        //    ErrorCount = 0
        //    // Errors list is already initialized
        //};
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