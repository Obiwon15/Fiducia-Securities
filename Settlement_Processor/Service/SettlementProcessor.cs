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
       
        public async Task ProcessAsync(EocRequestModel? model = null)
        {
            var today = DateOnly.FromDateTime(DateTime.Now);


            var dueTxns = await _securityTrxRepo.GetAsync(x =>
                x.ValueDate == today &&
                x.IsFutureTransaction &&
                x.SettlementStatus == SettlementStatus.UnSettled);

            foreach (var txn in dueTxns)
            {
                try
                {
                    _logger.LogInformation("Processing settlement for Transaction {TxnId}", txn.TransactionId);

                    var journalConfirmed = await IsJournalPostedSuccessfullyAsync(txn.TransactionId, txn.ValueDate);

                    if (!journalConfirmed)
                    {
                        _logger.LogInformation("Journal not posted for Transaction {TxnId}", txn.TransactionId);
                        
                        continue;
                    }

                    var booking = await _securityBookingRepo.GetByIdAsync(txn.SecurityBookingId);

                    if (booking == null)
                    {
                        _logger.LogWarning("SecurityBooking not found for Transaction {TxnId}", txn.TransactionId);
                        continue;
                    }

                    if (booking.SettlementStatus == SettlementStatus.Settled)
                    {
                        _logger.LogInformation("Already settled for Transaction {TxnId}", txn.TransactionId);
                        continue;
                    }

                    // ✅ APPLY POSITION EFFECTS (THIS WAS MISSING)
                    booking.FaceValue += txn.FaceValue;
                    booking.Position += txn.FaceValue;
                    booking.Consideration += txn.Consideration;

                    booking.SettlementStatus = SettlementStatus.Settled;
                    booking.SettleDate = today;
                    booking.SettlementRemark = "success";
                    booking.IsSettlementFinalized = true;

                    txn.SettlementStatus = SettlementStatus.Settled;
                    txn.IsFutureTransaction = false;
                    txn.SettleDate = today;
                    txn.SettlementAttemptedAt = DateTime.UtcNow;
                    txn.IsSettlementSuccessful = true;


                    await _securityBookingRepo.UpdateAsync(booking);
                    await _securityTrxRepo.UpdateAsync(txn);

                    //await _eocLogService.LogAsync($"Settlement completed for Transaction {txn.TransactionId}");

                    _logger.LogInformation("Settlement completed for Transaction {TxnId}", txn.TransactionId);
                }
                catch (Exception ex)
                {
                    txn.SettlementAttemptedAt = DateTime.UtcNow;
                    txn.IsSettlementSuccessful = false;
                    txn.SettlementErrorMessage = ex.Message;

                    await _securityTrxRepo.UpdateAsync(txn);

                    _logger.LogError(ex, "Settlement failed for TransactionId: {TxnId}", txn.TransactionId);
                    _logger.LogError(ex,"Failed settling Transaction {TxnId}", txn.TransactionId);
                }
            }
        }

        private async Task<bool> IsJournalPostedSuccessfullyAsync(string transactionId, DateOnly valueDate)
        {
            const string sql = @"
                                    SELECT 1
                                    FROM public.""FutureTransactions""
                                    WHERE ""TRANSACTION_ID"" = @TransactionId
                                      AND ""VALUE_DATE"" = @ValueDate
                                      AND ""IS_POSTED"" = TRUE
                                      AND ""TRANSACTION_STATUS"" = 'Successful'
                                    LIMIT 1;
                                ";

            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();

            return await connection.ExecuteScalarAsync<bool>(
                sql,
                new
                {
                    TransactionId = transactionId,
                    ValueDate = valueDate
                });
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

/*
 *  public async Task ProcessAsync(EocRequestModel model)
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
                        if (checkFutureTrnTable.IsPosted)
                        {
                            var settlement = await _securityBookingRepo.GetByIdAsync(txn.SecurityBookingId);

                            if (settlement == null)
                            {
                                _logger.LogWarning("No unsettled booking record found for Account {Acc} in the security booking table", txn.DestinationCasaAccount);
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

                        break; 
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to settle position for Account {Acc}", txn.DestinationCasaAccount);
                }
            }
        }

  public async Task<FutureTransactions?> CheckFutureTransactionsAsync(string tranId, DateOnly date)
        {
            try
            {
                using var connection4 = new NpgsqlConnection(_connectionString);
                connection4.Open();

                //SELECT * FROM public.""FutureTransactions"" WHERE ""ACCOUNT_NO"" = '0098977575' AND ""VALUE_DATE"" = '2025-12-03'
                string query = $@"SELECT * FROM public.""FutureTransactions"" WHERE ""TRANSACTION_ID"" = '{tranId}' AND ""VALUE_DATE"" = '{date}'";

                _logger.LogInformation("Executing query to fetch Future Transactions");

                return connection4.Query<FutureTransactions>(query).FirstOrDefault();
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error fetching Amortization records: {ex}", ex.Message);
                return null;
            }
        }
 
 
 */


