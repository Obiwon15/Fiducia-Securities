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

namespace RetailCore_Securities_Management.Infrastructure.Data
{
    public class EodRepository : IEodRepository
    {
        private readonly ILogger _logger;
        private readonly string _connectionString;
        public EodRepository(ILogger logger, IConfiguration configuration)
        {
            _logger = logger;
            _connectionString = configuration.GetConnectionString("DefaultConnection")
                           ?? throw new Exception("Database connection string not found in environment variables.");
        }
        public IEnumerable<SecurityAmortization> GetSecurityAmortizations()
        {
            try
            {
                using var connection4 = new NpgsqlConnection(_connectionString);
                connection4.Open();

                string query = @"WITH initial_tx AS (
                    SELECT DISTINCT ON (""SecurityName"")
                        ""SecurityName"",
                        ""FaceValue"" AS ""InitialFaceValue"",
                        ""Price"" AS ""PurchasePriceOrInitialCarryingValue""
                    FROM public.""SecurityTransactions""
                    WHERE ""Deleted"" = false
                    ORDER BY ""SecurityName"", ""Created_At"" ASC
                ),
                latest_tx AS (
                    SELECT DISTINCT ON (""SecurityName"")
                        ""SecurityName"",
                        ""FaceValue"" AS ""LatestFaceValue"",
                        ""Discount_Premium"",
                        ""Consideration""
                    FROM public.""SecurityTransactions""
                    WHERE ""Deleted"" = false
                    ORDER BY ""SecurityName"", ""Created_At"" DESC
                ),
                latest_price AS (
                    SELECT DISTINCT ON (""InstrumentName"")
                        ""InstrumentName"",
                        ""NewPrice"" AS ""InitialPrice""
                    FROM public.""MarkToMarketInstruments""
                    ORDER BY ""InstrumentName"", ""Created_At""  DESC
                )

                SELECT 
                    p.""SecurityName"",
                    p.""MaturityDate"", 
                    p.""CouponRate"", 
                    p.""FirstSettlementDate"",

                    lt.""LatestFaceValue"" AS ""FaceValue"",
                    it.""InitialFaceValue"",
                    it.""PurchasePriceOrInitialCarryingValue"",
                    lp.""InitialPrice"",

                    lt.""Discount_Premium"" AS ""InitialPremiumOrDiscountAmount"",
                    lt.""Discount_Premium"" AS ""PremiumOrDiscountAmount"",
                    lt.""Consideration"" AS ""CurrentCarryingValue""

                FROM 
                    public.""Products"" p
                INNER JOIN initial_tx it ON p.""SecurityName"" = it.""SecurityName""
                INNER JOIN latest_tx lt ON p.""SecurityName"" = lt.""SecurityName""
                INNER JOIN latest_price lp ON p.""SecurityName"" = lp.""InstrumentName""

                WHERE 
                    p.""MaturityDate""::DATE >= @eocDate::DATE;";

                _logger.LogInformation("Executing query to fetch Security Amortization ");

                return connection4.Query<SecurityAmortization>(query);
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error fetching Amortization records: {ex}", ex.Message);
                return null;
            }
        }

        public int InsertAmortization(DateTime eocDate)
        {
            try
            {
                using var connection5 = new NpgsqlConnection(_connectionString);
                connection5.Open();

                string checkQuery = @"
            SELECT COUNT(*) 
            FROM public.""SecurityAmortization"" 
            WHERE DATE(""LastAmortizationDate"") = @eocDate;";



                int existingRecords = connection5.ExecuteScalar<int>(checkQuery, new { LastAmortizationDate = eocDate });

                if (existingRecords > 0)
                {
                    _logger.LogInformation("Skipping insert: Record with EOCDATE {LastAmortizationDate} already exists.", eocDate);
                    return 0;
                }

                string trancatequery = @"TRUNCATE TABLE public.""SecurityAmortization"" RESTART IDENTITY";
                int truncate = connection5.Execute(trancatequery);
                string insertQuery = @"INSERT INTO public.""SecurityAmortization"" (
                    ""Id"",
                    ""SecurityName"",
                    ""InitialFaceValue"",
                    ""FaceValue"",
                    ""InitialPrice"",
                    ""PurchasePriceOrInitailCarryingValue"",
                    ""InitialPremiumOrDiscountAmount"",
                    ""PremiumOrDiscountAmount"",
                    ""CouponRate"",
                    ""MaturityDate"",
                    ""FirstSettlementDate"",
                    ""LastAmortizationDate"",
                    ""CurrentCarryingValue"",
                    ""CreatedAt""
                )
                WITH initial_tx AS (
                    SELECT DISTINCT ON (""SecurityName"")
                        ""SecurityName"",
                        ""FaceValue"" AS ""InitialFaceValue"",
                        ""Price"" AS ""PurchasePriceOrInitialCarryingValue""
                    FROM public.""SecurityTransactions""
                    WHERE ""Deleted"" = false
                    ORDER BY ""SecurityName"", ""Created_At"" ASC
                ),
                latest_tx AS (
                    SELECT DISTINCT ON (""SecurityName"")
                        ""SecurityName"",
                        ""FaceValue"" AS ""LatestFaceValue"",
                        ""Discount_Premium"",
                        ""Consideration""
                    FROM public.""SecurityTransactions""
                    WHERE ""Deleted"" = false
                    ORDER BY ""SecurityName"", ""Created_At"" DESC
                ),
                latest_price AS (
                    SELECT DISTINCT ON (""InstrumentName"")
                        ""InstrumentName"",
                        ""NewPrice"" AS ""InitialPrice""
                    FROM public.""MarkToMarketInstruments""
                    ORDER BY ""InstrumentName"", ""Created_At"" DESC
                )
                SELECT 
                    gen_random_uuid() AS ""Id"",  
                    p.""SecurityName"",
                    it.""InitialFaceValue"",
                    lt.""LatestFaceValue"" AS ""FaceValue"",
                    lp.""InitialPrice"",
                    it.""PurchasePriceOrInitialCarryingValue"",
                    lt.""Discount_Premium"" AS ""InitialPremiumOrDiscountAmount"",
                    lt.""Discount_Premium"" AS ""PremiumOrDiscountAmount"",
                    p.""CouponRate"",
                    p.""MaturityDate"",
                    p.""FirstSettlementDate"",
                    @eocDate AS ""LastAmortizationDate"", 
                    lt.""Consideration"" AS ""CurrentCarryingValue"",
                    CURRENT_TIMESTAMP AS ""CreatedAt""

                FROM 
                    public.""Products"" p
                INNER JOIN initial_tx it ON p.""SecurityName"" = it.""SecurityName""
                INNER JOIN latest_tx lt ON p.""SecurityName"" = lt.""SecurityName""
                INNER JOIN latest_price lp ON p.""SecurityName"" = lp.""InstrumentName""
                WHERE 
                    p.""MaturityDate""::DATE >= '2025-06-17'::DATE;";

                _logger.LogInformation("Inserting Amortization records for LastAmortizationDate: {LastAmortizationDate}", eocDate);
                int rowsInserted = connection5.Execute(insertQuery, new { LastAmortizationDate = eocDate });

                _logger.LogInformation("Inserted {Rows} records successfully.", rowsInserted);
                return rowsInserted;
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error inserting Amortization records: {ex}", ex.Message);
                return -1;
            }
        }
    }

}
