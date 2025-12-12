using Dapper;
using Npgsql;
using NPOI.SS.Formula.Functions;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.MarkToMarket;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Infrastructure.Data;
using RetailCore_Securities_Management.Service.Features.EocLogFeature;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static NPOI.HSSF.Util.HSSFColor;
using static Org.BouncyCastle.Asn1.Cmp.Challenge;

namespace Settlement_Processor.Service
{
    public class SettlementProcessor : ISettlementProcessor
    {
        private readonly ILogger<SettlementProcessor> _logger;
        private readonly IGenericRepository<SecurityBooking> _securityBookingRepo;
        private readonly IGenericRepository<FutureTransactions> _futureTransactionRepo;
        private readonly IGenericRepository<SecurityTransaction> _securityTrxRepo;
        private readonly IEocLogService _eocLogService;
        private readonly string _connectionString;

        public SettlementProcessor(IConfiguration configuration, ILogger<SettlementProcessor> logger, IGenericRepository<SecurityBooking> securityBookingRepo, IGenericRepository<FutureTransactions> futureTransactionRepo, IGenericRepository<SecurityTransaction> securityTrxRepo, IEocLogService eocLogService)
        {
            _connectionString = configuration.GetConnectionString("JournalPostingConnectionString")
                           ?? throw new Exception("Database connection string not found in environment variables.");
            _logger = logger;
            _securityBookingRepo = securityBookingRepo;
            _futureTransactionRepo = futureTransactionRepo;
            _securityTrxRepo = securityTrxRepo; 
            _eocLogService = eocLogService;
        }


        public async Task ProcessAsync(EocRequestModel model)
        {
            //checking booking table for today if there isFuture Transaction
            //if yes, take the info and go journal posting table to check the status of such posting IsPosted
            //If posted, updated status to settled

            //check security transaction table
            var dueTxns = await _securityTrxRepo.GetAsync
                     (x => x.ValueDate == DateOnly.FromDateTime(DateTime.Now)
                                            && x.IsFutureTransaction == true && x.SettlementStatus == SettlementStatus.UnSettled);

            foreach (var txn in dueTxns)
            {
                try
                {
                    //check future tran table
                    var checkFutureTrnTable = await CheckFutureTransactionsAsync(txn.TransactionId, txn.ValueDate);

                    _logger.LogInformation("Processing settlement for Account {Account}", txn.DestinationCasaAccount);

                    if (checkFutureTrnTable != null) 
                    { 
                        break; 
                    }

                    //update settlementStatus on security booking table
                    //var settlement = await _securityBookingRepo.GetAsync
                    //    (x => x.TransactionId == txn.TransactionId
                    //                           && x.ValueDate == txn.ValueDate && x.SettlementStatus == SettlementStatus.UnSettled);

                    var settlement = await _securityBookingRepo.GetByIdAsync(txn.SecurityBookingId);
 

                    if (settlement == null)
                    {
                        _logger.LogWarning("No unsettled position found for Account {Acc}", txn.DestinationCasaAccount);
                        continue;
                    }

                    if (settlement.SettlementStatus == SettlementStatus.Settled)
                    {
                        _logger.LogInformation("Position already settled for {Acc}", txn.DestinationCasaAccount);
                        continue;
                    }

                    // UPDATE settlement status
                    settlement.SettlementStatus = SettlementStatus.Settled;
                    settlement.SettleDate = DateOnly.FromDateTime(DateTime.Now);

                    await _securityBookingRepo.UpdateAsync(settlement);

                    _logger.LogInformation("Settlement completed for Account {Acc}", txn.DestinationCasaAccount);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to settle position for Account {Acc}", txn.DestinationCasaAccount);
                }
            }
        }

        //GetDueTransactionsAsync()
        public async Task<IEnumerable<FutureTransactions>> CheckFutureTransactionsAsync(string tranId, DateOnly date)
        {
            try
            {
                using var connection4 = new NpgsqlConnection(_connectionString);
                connection4.Open();

                //SELECT * FROM public.""FutureTransactions"" WHERE ""ACCOUNT_NO"" = '0098977575' AND ""VALUE_DATE"" = '2025-12-03'
                string query = @"SELECT * FROM public.""FutureTransactions"" WHERE ""TRANSACTION_ID"" = '{tranId}' AND ""VALUE_DATE"" = '{date}'";

                _logger.LogInformation("Executing query to fetch Future Transactions");

                return connection4.Query<FutureTransactions>(query);
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error fetching Amortization records: {ex}", ex.Message);
                return null;
            }
        }
    }

    public class FutureTransactions
    {
        public string Account_No { get; set; }
        public string Transaction_Id { get; set; }
        public DateTime ValueDate { get; set; }
        public bool IsPosted { get; set; }
        public string Transaction_status { get; set; }
    }
}


