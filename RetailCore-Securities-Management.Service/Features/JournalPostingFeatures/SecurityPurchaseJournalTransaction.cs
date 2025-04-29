using Microsoft.Extensions.Logging;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace RetailCore_Securities_Management.Service.Features.JournalPostingFeatures
{
    public class SecurityPurchaseJournalTransaction
    {
        private readonly ILogger<SecurityPurchaseJournalTransaction> _logger;
        private readonly IGenericRepository<SecurityJournalEntry> _repo;

        public SecurityPurchaseJournalTransaction(ILogger<SecurityPurchaseJournalTransaction> logger, IGenericRepository<SecurityJournalEntry> repo)
        {
            _logger = logger;
            _repo = repo;
        }
        public async Task SaveSecurityJournalTransaction(Guid id, Guid? requestId, string transactionId, JournalPostModel journalPost, SecuryTransactionType transactionType, string transactionRef)
        {
            try
            {
                var transaction = new SecurityJournalEntry();
                transaction.TransactionType = transactionType;

                transaction.TransactionId = transactionId;
                transaction.SecurityPurchaseId = id;
                transaction.RequestId = requestId;

                if (journalPost != null)
                {
                    transaction.Narration = journalPost.reconciliationRemarks;

                }
                else
                {
                    // Handle the case where journalPost is null
                    transaction.Narration = "No narration";

                }
                transaction.Narration += $"transaction reference: {transactionRef}";
                transaction.Created_By = journalPost?.postedBy;
                transaction.Approved_By = journalPost?.approvedBy;

                transaction.JournalPostingPayLoad = JsonSerializer.Serialize(journalPost);
                transaction.JournalPostingStatus = false;
                transaction.Completed = false;
                await SaveTransactionDetails(transaction);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, ex.Message ?? ex.InnerException?.Message);

            }

        }

        public async Task<AppResponse<Guid>> SaveTransactionDetails(SecurityJournalEntry model)
        {
            await _repo.AddAsync(model);
            return new AppResponse<Guid>(model.Id, "Transaction successfully returned");
        }


        public async Task UpdateTransaction(Guid id, SecuryTransactionType transactionType, string transactionref)
        {
            var transaction = await GetTransaction(id, transactionType);

            //  _repo.GetBy(c => c.SecurityPurchaseId == id && c.TransactionType == transactionType);
            if (transaction is null)
                throw new ValidationException("Transaction not found");

            transaction.Completed = true;
            transaction.JournalPostingStatus = true;

            if (!string.IsNullOrEmpty(transactionref))
                transaction.Narration += $"transactionref {transactionref}";

            try
            {
                _repo.ClearChanges();
                await _repo.UpdateAsync(transaction);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, ex.Message ?? ex.InnerException?.Message ?? "Error occured saving transaction");
            }

        }

        public async Task<SecurityJournalEntry> GetTransaction(Guid id, SecuryTransactionType transactionType)
        {
            var transactions = await _repo.GetAllQueryable(c => c.TransactionType == transactionType);
            SecurityJournalEntry transaction = null;

            //switch (transactionType)
            //{
            //    case SecuryTransactionType.SecurityPurchase:
            //        transaction = transactions.FirstOrDefault(c => c.SecurityPurchaseId == id);
            //        break;
            //    case SecuryTransactionType.SecurityPurchaseSell:
            //        transaction = transactions.FirstOrDefault(c => c.SecurityPurchaseId == id);
            //        break;
            //    case SecuryTransactionType.SecurityPurchaseTopUp:
            //        transaction = transactions.FirstOrDefault(c => c.RequestId.Value == id);
            //        break;
            //    default:
            //        break;
            //}


            return transaction;
        }


        public async Task CheckTransactionStatus(Guid id, SecuryTransactionType transactionType)
        {
            var existing = await GetTransaction(id, transactionType);
            if (existing is not null)
            {

                if (existing.JournalPostingStatus == true)
                {
                    await UpdateTransaction(id, transactionType, null);
                }
                else
                {
                    throw new ValidationException("Journal posting transaction still pending, verify journal entries");
                }
            }
        }


        //public async Task<PagedResponse<IReadOnlyList<SecurityJournalTransactionModel>>> GetAllTransaction(JournalTransactionFilter filter, string token)
        //{
        //    var transactionRecords = await _repo.GetAllQueryable(null, null, null);
        //    transactionRecords = transactionRecords.OrderByDescending(c => c.Created_At).AsQueryable();


        //    if (filter.Id is not null)
        //        transactionRecords = transactionRecords.Where(c => c.SecurityPurchaseId == filter.Id);

        //    if (filter.TransactionType != null)
        //        transactionRecords = transactionRecords.Where(t => t.TransactionType == filter.TransactionType);


        //    var count = transactionRecords.Count();

        //    var pagedData = transactionRecords.GetPaginatedReponseAsync(filter.Page, filter.Page_Size);

        //    var result = (from m in pagedData
        //                  select new SecurityJournalTransactionModel()
        //                  {
        //                      Id = m.Id,
        //                      Total = m.Total,
        //                      CreatedAt = m.Created_At,
        //                      SecurityPurchaseId = m.SecurityPurchaseId,

        //                      TransactionType = m.TransactionType,
        //                      TransactionTypeName = m.TransactionType.ToString(),
        //                      SourceAccountNo = m.SourceCasaAccount,
        //                      DestinationAccountNo = m.DestinationCasaAccount,
        //                      Narration = m.Narration,
        //                      //  Updated_At = m.Updated_At,
        //                      JournalPostingPayLoad = m.JournalPostingPayLoad,
        //                      JournalPostingStatus = m.JournalPostingStatus,
        //                      Completed = m.Completed

        //                  }).ToList();

        //    return new PagedResponse<IReadOnlyList<SecurityJournalTransactionModel>>("Success", result, count, filter.Page, filter.Page_Size);
        //}


    }
}
