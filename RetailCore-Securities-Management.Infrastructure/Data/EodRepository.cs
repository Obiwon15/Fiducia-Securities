using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using static Dapper.SqlMapper;

namespace RetailCore_Securities_Management.Infrastructure.Data
{
    public class EodRepository : IEodRepository
    {
        private readonly ILogger<EodRepository> _logger;
        private readonly string _connectionString;
        public EodRepository(ILogger<EodRepository> logger, IConfiguration configuration)
        {
            _logger = logger;
            _connectionString = configuration.GetConnectionString("DefaultConnection")
                           ?? throw new Exception("Database connection string not found in environment variables.");
        }

        public async Task<int> AddSecurityAmortizationProcessing(SecurityAmortizationProcessing amortizationProcessing)
        {
            const string sql = @"
            INSERT INTO public.""SecurityAmortizationProcessing"" (
                ""Id"",
                ""SecurityName"",
                ""Consideration"",
                ""FaceValue"",
                ""PurchasePrice"",
                ""Price"",
                ""DailyAmortizationAmount"",
                ""CouponRate"",
                ""TotalDiscount"",
                ""Request"",
                ""Response"",
                ""Message"",
                ""MaturityDate"",
                ""PurchaseDate"",
                ""LastAmortizationDate"",
                ""CreatedAt""
            )
            VALUES (
                @Id,
                @SecurityName,
                @Consideration,
                @FaceValue,
                @PurchasePrice,
                @Price,
                @DailyAmortizationAmount,
                @CouponRate,
                @TotalDiscount,
                @Request,
                @Response,
                @Message,
                @MaturityDate,
                @PurchaseDate,
                @LastAmortizationDate,
                @CreatedAt
            );";

            try
            {
                using var connection = new NpgsqlConnection(_connectionString);
                return await connection.ExecuteAsync(sql, amortizationProcessing);
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error inserting Amortization Processing record records: {ex}", ex.Message);
                return 0;
            }
        }



        public IEnumerable<SecurityAmortization> GetSecurityAmortizations()
        {
            try
            {
                using var connection4 = new NpgsqlConnection(_connectionString);
                connection4.Open();

                string query = @"SELECT * FROM public.""SecurityAmortization""";

                _logger.LogInformation("Executing query to fetch Security Amortization ");

                return connection4.Query<SecurityAmortization>(query);
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error fetching Amortization records: {ex}", ex.Message);
                return null;
            }
        }

        public int InsertAmortization(DateTime LastAmortizationDate)
        {
            try
            {
                using var connection5 = new NpgsqlConnection(_connectionString);
                connection5.Open();

                string checkQuery = @"
            SELECT COUNT(*) 
            FROM public.""SecurityAmortization"" 
            WHERE DATE(""LastAmortizationDate"") = @LastAmortizationDate;";



                int existingRecords = connection5.ExecuteScalar<int>(checkQuery, new { LastAmortizationDate = @LastAmortizationDate });

                if (existingRecords > 0)
                {
                    _logger.LogInformation("Skipping insert: Record with EOCDATE {LastAmortizationDate} already exists.", LastAmortizationDate);
                    return 0;
                }

                string trancatequery = @"TRUNCATE TABLE public.""SecurityAmortization"" RESTART IDENTITY";
                int truncate = connection5.Execute(trancatequery);
                string insertQuery = @"INSERT INTO public.""SecurityAmortization"" (
                        ""Id"",
                        ""SecurityName"",
                        ""SecurityCode"",
                        ""InitialFaceValue"",
                        ""FaceValue"",
                        ""InitialPrice"",
                        ""PurchasePriceOrInitailCarryingValue"",
                        ""InitialPremiumOrDiscountAmount"",
                        ""PremiumOrDiscountAmount"",
                        ""CouponRate"",
                        ""CouponFrequency"",
                        ""Currency"",
                        ""MaturityDate"",
                        ""ValueDate"",
                        ""FirstSettlementDate"",
                        ""LastAmortizationDate"",
                        ""CurrentCarryingValue"",
                        ""CreatedAt"",
                        ""Portfolio_Type_Category""
                    )
                    WITH initial_tx AS (
                        SELECT DISTINCT ON (""SecurityName"")
                            ""SecurityName"",
                            ""FaceValue"" AS ""InitialFaceValue"",
                            ""Price"" AS ""PurchasePriceOrInitialCarryingValue"",
                            ""ValueDate"",
                            ""Created_At""
                        FROM public.""SecurityTransactions""
                        WHERE ""Deleted"" = false
                            AND ""BookingTransactionType"" = 0
                        ORDER BY ""SecurityName"", ""Created_At"" ASC
                    ),
                    latest_tx AS (
                        SELECT DISTINCT ON (""SecurityName"")
                            ""SecurityName"",
                            ""FaceValue"" AS ""LatestFaceValue"",
                            ""Discount_Premium"",
                            ""Consideration""
                        FROM public.""SecurityBookings""
                        WHERE ""Deleted"" = false
                            AND (""BookingTransactionType"" = 0 OR ""BookingTransactionType"" = 1)
                            AND ""Position"" > 0
                            AND ""FaceValue"" > 0
                        ORDER BY ""SecurityName"", ""Created_At"" DESC
                    ),
                    latest_price AS (
                        SELECT DISTINCT ON (""InstrumentName"")
                            ""InstrumentName"",
                            ""NewPrice"" AS ""InitialPrice""
                        FROM public.""MarkToMarketInstruments""
                        ORDER BY ""InstrumentName"", ""Created_At"" DESC
                    ),
                    portfolio_filter AS (
                        SELECT DISTINCT ""SecurityName"",""Portfolio_Type_Category""
                        FROM public.""SecurityBookings""
                        WHERE ""Portfolio_Type_Category"" IN (1, 2)
                    )
                    SELECT 
                        gen_random_uuid() AS ""Id"",
                        p.""SecurityName"",
                        p.""SecurityCode"",
                        it.""InitialFaceValue"",
                        lt.""LatestFaceValue"" AS ""FaceValue"",
                        lp.""InitialPrice"",
                        it.""PurchasePriceOrInitialCarryingValue"",
                        lt.""Discount_Premium"" AS ""InitialPremiumOrDiscountAmount"",
                        lt.""Discount_Premium"" AS ""PremiumOrDiscountAmount"",
                        p.""CouponRate"",
                        p.""CouponFrequency"",
                        p.""Currency"",
                        p.""MaturityDate"",
                        it.""ValueDate"",
                        p.""FirstSettlementDate"",
                        @LastAmortizationDate AS ""LastAmortizationDate"",
                        lt.""Consideration"" AS ""CurrentCarryingValue"",
                        it.""Created_At"" AS ""Created_At"",
                        pf.""Portfolio_Type_Category""
                    FROM 
                        public.""Products"" p
                    INNER JOIN initial_tx it ON p.""SecurityName"" = it.""SecurityName""
                    INNER JOIN latest_tx lt ON p.""SecurityName"" = lt.""SecurityName""
                    INNER JOIN latest_price lp ON p.""SecurityName"" = lp.""InstrumentName""
                    INNER JOIN portfolio_filter pf ON p.""SecurityName"" = pf.""SecurityName""
                    WHERE 
                        p.""MaturityDate""::DATE >= @LastAmortizationDate::DATE;";

                _logger.LogInformation("Inserting Amortization records for LastAmortizationDate: {LastAmortizationDate}", LastAmortizationDate);
                int rowsInserted = connection5.Execute(insertQuery, new { LastAmortizationDate = @LastAmortizationDate });

                _logger.LogInformation("Inserted {Rows} records successfully.", rowsInserted);
                return rowsInserted;
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error inserting Amortization records: {ex}", ex.Message);
                return -1;
            }
        }

        public IEnumerable<SecurityAmortization> GetSecurityAmortizationData(DateTime eocDate)
        {
            const string sql = @"
                WITH initial_tx AS (
                    SELECT DISTINCT ON (""SecurityName"")
                        ""SecurityName"",
                        ""FaceValue"" AS ""InitialFaceValue"",
                        ""Price"" AS ""PurchasePriceOrInitialCarryingValue"",
                        ""ValueDate"",
                        ""Created_At""
                    FROM public.""SecurityTransactions""
                    WHERE ""Deleted"" = false
                        AND ""BookingTransactionType"" = 0
                    ORDER BY ""SecurityName"", ""Created_At"" ASC
                ),
                latest_tx AS (
                    SELECT DISTINCT ON (""SecurityName"")
                        ""SecurityName"",
                        ""FaceValue"" AS ""LatestFaceValue"",
                        ""Discount_Premium"",
                        ""Consideration""
                    FROM public.""SecurityBookings""
                    WHERE ""Deleted"" = false
                        AND (""BookingTransactionType"" = 0 OR ""BookingTransactionType"" = 1)
                        AND ""Position"" > 0
                        AND ""FaceValue"" > 0
                    ORDER BY ""SecurityName"", ""Created_At"" DESC
                ),
                latest_price AS (
                    SELECT DISTINCT ON (""InstrumentName"")
                        ""InstrumentName"",
                        ""NewPrice"" AS ""InitialPrice""
                    FROM public.""MarkToMarketInstruments""
                    ORDER BY ""InstrumentName"", ""Created_At"" DESC
                ),
                portfolio_filter AS (
                    SELECT DISTINCT ""SecurityName"", ""Portfolio_Type_Category""
                    FROM public.""SecurityBookings""
                    WHERE ""Portfolio_Type_Category"" IN (1, 2)
                )
                SELECT
                    gen_random_uuid()                          AS ""Id"",
                    p.""SecurityName"",
                    p.""SecurityCode"",
                    it.""InitialFaceValue"",
                    lt.""LatestFaceValue""                     AS ""FaceValue"",
                    lp.""InitialPrice"",
                    it.""PurchasePriceOrInitialCarryingValue"" AS ""PurchasePriceOrInitailCarryingValue"",
                    lt.""Discount_Premium""                    AS ""InitialPremiumOrDiscountAmount"",
                    lt.""Discount_Premium""                    AS ""PremiumOrDiscountAmount"",
                    p.""CouponRate"",
                    p.""CouponFrequency"",
                    p.""Currency"",
                    p.""MaturityDate"",
                    it.""ValueDate"",
                    p.""FirstSettlementDate"",
                    @EocDate                                   AS ""LastAmortizationDate"",
                    lt.""Consideration""                       AS ""CurrentCarryingValue"",
                    it.""Created_At""                          AS ""CreatedAt"",
                    pf.""Portfolio_Type_Category""
                FROM public.""Products"" p
                INNER JOIN initial_tx it ON p.""SecurityName"" = it.""SecurityName""
                INNER JOIN latest_tx lt ON p.""SecurityName"" = lt.""SecurityName""
                INNER JOIN latest_price lp ON p.""SecurityName"" = lp.""InstrumentName""
                INNER JOIN portfolio_filter pf ON p.""SecurityName"" = pf.""SecurityName""
                WHERE p.""MaturityDate""::DATE >= @EocDate::DATE;";

            try
            {
                using var connection = new NpgsqlConnection(_connectionString);
                _logger.LogInformation("Fetching direct amortization data for EocDate: {EocDate}", eocDate);
                return connection.Query<SecurityAmortization>(sql, new { EocDate = eocDate });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching direct amortization data for EocDate {EocDate}", eocDate);
                return Enumerable.Empty<SecurityAmortization>();
            }
        }

        public async Task<DailyAmortizationInput?> GetDailyAmortizationInput(string securityCode)
        {
            const string sql = @"
                SELECT
                    sb.""FaceValue"" AS ""FaceValue"",
                    sb.""BookValue"" AS ""OpeningBookValue"",
                    COALESCE(p.""CouponRate"", sb.""CouponRate"", 0) AS ""CouponRate"",
                    sb.""PortfolioEIR"" AS ""PortfolioEIR"",
                    p.""CountBasis"" AS ""DayCountBasis""
                FROM public.""SecurityBookings"" sb
                INNER JOIN public.""Products"" p ON p.""Id"" = sb.""ProductId""
                WHERE
                    sb.""Deleted"" = false
                    AND p.""Deleted"" = false
                    AND sb.""ProductType"" = 0
                    AND sb.""Position"" > 0
                    AND sb.""FaceValue"" > 0
                    AND sb.""SecurityCode"" = @SecurityCode
                ORDER BY sb.""Created_At"" DESC
                LIMIT 1;";

            try
            {
                using var connection = new NpgsqlConnection(_connectionString);
                return await connection.QueryFirstOrDefaultAsync<DailyAmortizationInput>(sql, new { SecurityCode = securityCode });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching daily amortization input for security code {SecurityCode}", securityCode);
                return null;
            }
        }
   
    
        
    
    }

}
