using Microsoft.Identity.Client;
using Newtonsoft.Json;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using RetailCore_Securities_Management.Service.Features.NotificationFeature.Model;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices.Marshalling;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Securities_Maturity_Processing.Services
{
    public class MaturityProcessingService : IMaturityProcessorService
    {
        private readonly IGenericRepository<Product> _productRepo;
        private readonly IGenericRepository<SecurityBooking> _bookingRepo;
        private readonly IGenericRepository<PortfolioCategory> _portfolioRepo;
        private readonly IGenericRepository<SecurityTransaction> _transactionRepo;
        private readonly IGenericRepository<SecurityMaturityEodJob> _maturityJobRepo;
        private readonly IJournalPostService _journalService;
        private readonly ILogger<MaturityProcessingService> _logger;

        public MaturityProcessingService(IGenericRepository<Product> productRepo, IGenericRepository<SecurityBooking> bookingRepo,IGenericRepository<PortfolioCategory> portfolioRepo,IGenericRepository<SecurityTransaction> transactionRepo,IGenericRepository<SecurityMaturityEodJob> maturityJobRepo, IJournalPostService journalService,ILogger<MaturityProcessingService> logger)
        {
            _productRepo = productRepo;
            _bookingRepo = bookingRepo;
            _portfolioRepo = portfolioRepo;
            _transactionRepo = transactionRepo;
            _maturityJobRepo = maturityJobRepo;
            _journalService = journalService;
            _logger = logger;
        }

        public async Task ProcessMaturingSecuritiesAsync()
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);

            var maturingProducts = await _productRepo.GetAsync(x => x.MaturityDate == today && x.State == ProductState.Active);

            var maturityJobEntries = new List<SecurityMaturityEodJob>();

            foreach (var product in maturingProducts)
            {
                var bookings = await _bookingRepo.GetAsync(b =>
                    b.SecurityName == product.InstrumentName &&
                    b.MaturityDate == today);

                if (!bookings.Any())
                {
                    _logger.LogWarning($"No bookings found for {product.InstrumentName}");
                    continue;
                }

                var portfolio = await _portfolioRepo.GetBy(x => x.Category == bookings.First().Portfolio_Type_Category);
               
                if (portfolio == null)
                {
                    _logger.LogError($"Missing portfolio for {bookings.First().Portfolio_Type_Category}");
                    continue;
                }

                foreach (var booking in bookings)
                {
                    maturityJobEntries.Add(new SecurityMaturityEodJob
                    {
                        Id = Guid.NewGuid(),
                        ProductId = product.Id,
                        SecurityBookingId = booking.Id,
                        InstrumentName = booking.SecurityName,
                        MaturityDate = today,
                        FaceValue = booking.FaceValue,
                        CBN_NostroAccount = portfolio.CBN_NostroAccount,
                        FaceValueAccount = portfolio.FaceValueAccount,
                        IsSuccessful = false,
                        RetryCount = 0,
                        IsFinalFailure = false,
                        Created_At = DateTime.UtcNow
                    });
                }
            }

            if (maturityJobEntries.Any())
                await _maturityJobRepo.AddManyAsync(maturityJobEntries);

            await ProcessMaturity();
        }

        public async Task ProcessMaturity()
        {
            var unprocessedJobs = await _maturityJobRepo.GetAsync(x => !x.IsSuccessful && !x.IsFinalFailure && x.Status == Status.Pending);

            foreach (var job in unprocessedJobs)
            {
                try
                {
                    var journalRsp = new JournalPostResponse();
                    var journalReq = new JournalPostModel();

                    journalRsp = await MaturityJournalPosting(job);

                    if (journalRsp.IsSuccess)
                    {
                        job.IsSuccessful = true;
                        job.TransactionReference = journalRsp.value?.transactionId;
                        job.Remarks = journalRsp.responseDescription;

                        await _productRepo.UpdateAsync(new Product
                        {
                            State = ProductState.Inactive
                        });
                    }
                    else if (journalRsp.hasError)
                    {
                        job.FailureReason = journalRsp.ErrorMessage;
                        job.Remarks = $"Failed: {journalRsp.ErrorMessage}";
                        job.IsFinalFailure = journalRsp.hasError;

                        _logger.LogInformation(journalRsp?.ErrorMessage ?? $"Journal Posting error {journalRsp.ErrorMessage} for {job.Id} | {job.InstrumentName}");
                    }
                    else
                    {
                        job.FailureReason = journalRsp.ErrorMessage ?? "unable to process journal posting";
                        job.Remarks = $"Failed: {journalRsp.ErrorMessage}";
                        job.IsFinalFailure = true;

                        _logger.LogInformation(journalRsp?.ErrorMessage ?? $"Journal Posting returned Null for {job.Id} | {job.InstrumentName}");
                    }

                    job.JournalPayload = JsonConvert.SerializeObject(journalReq);
                    job.JournalResponse = JsonConvert.SerializeObject(journalRsp);
                    job.Updated_At = DateTime.UtcNow;

                    await InsertTransactionRecordFromJob(job, journalRsp);

                    _logger.LogInformation($"Maturity processed for {job.InstrumentName}");
                }
                catch (Exception ex)
                {
                    job.RetryCount += 1;
                    job.FailureReason = ex.Message;
                    job.Remarks = $"Failed: {ex.Message}";
                    job.IsFinalFailure = job.RetryCount >= 3;
                    _logger.LogError(ex, $"Failed processing {job.InstrumentName}");
                }

                await _maturityJobRepo.UpdateAsync(job);
            }
        }
       
        public async Task<JournalPostResponse> MaturityJournalPosting(SecurityMaturityEodJob job)
        {
            var journal = new JournalPostModel
            {
                currencyCode = job.Currency,
                reconciliationRemarks = $"Maturity payment for {job.InstrumentName}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                requestId = Guid.NewGuid().ToString(),
            };

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = job.CBN_NostroAccount,
                debitAmount = job.FaceValue,
                debitNarration = $"Maturity payment for {job.InstrumentName}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = job.FaceValueAccount,
                creditAmount = job.FaceValue,
                creditNarration = $"Maturity payment for {job.InstrumentName}"
            });

            journal.ValidateJournalEod(booking.Created_By_Branch);

            return await _journalService.PostJournal(journal, null, null);
        }

        public async Task InsertTransactionRecordFromJob(SecurityMaturityEodJob job, JournalPostResponse journalPosting)
        {
            var transaction = new SecurityTransaction
            {
                SecurityBookingId = job.SecurityBookingId,
                TradeDate = job.MaturityDate,
                ValueDate = job.MaturityDate,
                FaceValue = job.FaceValue,
                SecurityName = job.InstrumentName,
                Currency = job.Currency,
                JournalPostingReference = journalPosting.value?.transactionId,
                Narration = $"Journal posted for maturity of {job.InstrumentName}",
                IsCompleted = journalPosting.IsSuccess,
                IsJournalPosted = journalPosting.IsSuccess,
                JournalPayload = job.JournalPayload,
                JournalResponse = JsonConvert.SerializeObject(journalPosting),  
            };

            await _transactionRepo.AddAsync(transaction);
        }
    }
}






//public async Task ProcessMaturingSecuritiesAsync()
//{
//    //fiscal period
//    //Pick all reords from different tables
//    //insert into maturity table
//    //process each records from the maturoty table
//    //insert into transactions table 
//    //update maturity table : status, retries


//    var today = DateOnly.FromDateTime(DateTime.UtcNow);

//    var maturingProducts = await _productRepo.GetAsync(x => x.MaturityDate == today && x.State == ProductState.Active);

//    foreach (var product in maturingProducts)
//    {
//        try
//        {
//            var relatedBookings = await _bookingRepo.GetAsync(b =>
//                b.SecurityName == product.InstrumentName &&
//                b.MaturityDate == today    /*&&
//                     b.State == ProductState.Active*/);

//            if (!relatedBookings.Any())
//            {
//                _logger.LogWarning($"No active bookings found for product {product.InstrumentName} on maturity date {today}");
//                continue;
//            }

//            var portfolio = await _portfolioRepo.GetBy(x => x.Category == relatedBookings.First().Portfolio_Type_Category);

//            if (portfolio == null)
//            {
//                _logger.LogError($"Portfolio mapping not found for category {relatedBookings.First().Portfolio_Type_Category}");
//                continue;
//            }

//            foreach (var booking in relatedBookings)
//            {
//                var maturityAmount = booking.FaceValue;

//                var journalPosting = await MaturityJournalPosting(booking, portfolio, product);

//                if (journalPosting == null)
//                {
//                    _logger.LogError($"Journal Posting returned null");
//                    continue;
//                }

//                if (journalPosting.hasError)
//                {
//                    _logger.LogError($"Journal Posting Response Error Message: {journalPosting.ErrorMessage}");
//                    continue;
//                }

//                if (journalPosting.IsSuccess)
//                {
//                    product.State = ProductState.Inactive;

//                    await _productRepo.UpdateAsync(product);
//                }

//                await InsertTransactionRecord(booking, journalPosting, today);

//                await InsertJobTransactionRecord(product, booking, portfolio, journalPosting, today);

//                _logger.LogInformation($"Successfully processed maturity for security {booking.SecurityName}");
//            }
//        }
//        catch (Exception ex)
//        {
//            _logger.LogError(ex, $"Error processing maturity for product {product.ProductName}");

//            await _maturityJobRepo.AddAsync(new SecurityMaturityEodJob
//            {
//                ProductId = product.Id,
//                SecurityBookingId = Guid.Empty,
//                IsSuccessful = false,
//                Remarks = $"Error: {ex.Message}"
//            });
//        }
//    }
//}

//public async Task<JournalPostResponse> MaturityJournalPosting(SecurityBooking booking, PortfolioCategory portfolio, Product product)
//{
//    JournalPostModel journal = new()
//    {
//        currencyCode = product.Currency,
//        reconciliationRemarks = $"Maturity payment for {booking.SecurityName}",
//        transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
//        requestId = Guid.NewGuid().ToString(),
//    };
//    journal.AddDebitEntry(new()
//    {
//        debitAccountNumber = portfolio.CBN_NostroAccount,
//        debitAmount = booking.FaceValue,
//        debitNarration = $"Maturity payment for {booking.SecurityName}"
//    });

//    journal.AddCreditEntry(new()
//    {
//        creditAccountNumber = portfolio.FaceValueAccount,
//        creditAmount = booking.FaceValue,
//        creditNarration = $"Maturity payment for {booking.SecurityName}"
//    });

//    journal.ValidateJournalEod();

//    return await _journalService.PostJournal(journal, null, null);
//}

//public async Task InsertTransactionRecord(SecurityBooking booking, JournalPostResponse journalPosting, DateOnly date)
//{
//    var transaction = new SecurityTransaction
//    {
//        SecurityBookingId = booking.Id,
//        TradeDate = date,
//        ValueDate = date,
//        FaceValue = booking.FaceValue,
//        Price = booking.Price,
//        Consideration = booking.Consideration,
//        DirtyPrice = booking.DirtyPrice,
//        AccruedInterest = booking.AccruedInterest,
//        Yield = booking.Yield,
//        SecurityName = booking.SecurityName,
//        SecurityCode = booking.SecurityCode,
//        Currency = booking.Currency,
//        JournalPostingReference = journalPosting.value.transactionId,
//        Narration = $"Journal posted for maturity of {booking.SecurityName}",
//        IsCompleted = journalPosting.IsSuccess ? true : false,
//        IsJournalPosted = journalPosting.IsSuccess ? true : false,
//        Position = booking.Position
//    };

//    await _transactionRepo.AddAsync(transaction);
//}

//public async Task InsertJobTransactionRecord(Product product, SecurityBooking booking, PortfolioCategory portfolio, JournalPostResponse journalPosting, DateOnly date)
//{
//    var jobAudit = new SecurityMaturityEodJob
//    {
//        ProductId = product.Id,
//        SecurityBookingId = booking.Id,
//        InstrumentName = booking.SecurityName,
//        MaturityDate = date,
//        FaceValue = booking.FaceValue,
//        CBN_NostroAccount = portfolio.CBN_NostroAccount,
//        FaceValueAccount = portfolio.FaceValueAccount,
//        JournalPayload = "",
//        JournalResponse = JsonConvert.SerializeObject(journalPosting),
//        TransactionReference = journalPosting.value.transactionId,
//        IsSuccessful = journalPosting.IsSuccess ? true : false,
//        Remarks = journalPosting.responseDescription,
//        FailureReason = journalPosting.ErrorMessage,
//        RetryCount = 0,
//        IsFinalFailure = journalPosting.hasError ? true : false,
//    };

//    await _maturityJobRepo.AddAsync(jobAudit);
//} 