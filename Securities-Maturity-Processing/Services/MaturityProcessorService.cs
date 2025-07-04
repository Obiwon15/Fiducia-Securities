using Microsoft.Identity.Client;
using Newtonsoft.Json;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Domain.Entities.GLMapping;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Service.Features.FiscalPeriodFeature;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using RetailCore_Securities_Management.Service.Features.LoginFeature;
using RetailCore_Securities_Management.Service.Features.NotificationFeature.Model;
using RetailCore_Securities_Management.Service.Util;
using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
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
        private readonly ILogger<MaturityProcessingService> _logger;
        private readonly IFiscalPeriod _fiscalPeriod;
        private readonly ILoginService _loginService;
        private readonly IHttpHelper _client;


        public MaturityProcessingService(IGenericRepository<Product> productRepo, IGenericRepository<SecurityBooking> bookingRepo, IGenericRepository<PortfolioCategory> portfolioRepo, IGenericRepository<SecurityTransaction> transactionRepo, IGenericRepository<SecurityMaturityEodJob> maturityJobRepo, ILogger<MaturityProcessingService> logger, IFiscalPeriod fiscalPeriod, ILoginService loginService, IHttpHelper client)
        {
            _productRepo = productRepo;
            _bookingRepo = bookingRepo;
            _portfolioRepo = portfolioRepo;
            _transactionRepo = transactionRepo;
            _maturityJobRepo = maturityJobRepo;
            _logger = logger;
            _fiscalPeriod = fiscalPeriod;
            _loginService = loginService;
            _client = client;
        }

        public async Task<string> ProcessMaturingSecuritiesAsync(EocRequestModel model)
        {
            var coreBankingDate = DateOnly.Parse(model.coreBankingDate);
            var maturingProducts = await _productRepo.GetAsync(x => x.MaturityDate == coreBankingDate && x.State == ProductState.Active);

            var maturityJobEntries = new List<SecurityMaturityEodJob>();

            foreach (var product in maturingProducts)
            {
                var bookings = await _bookingRepo.GetAsync(b => b.SecurityName == product.SecurityName && b.MaturityDate == coreBankingDate);

                if (!bookings.Any())
                {
                    _logger.LogWarning($"No bookings found for {product.InstrumentName}");
                    continue;
                }

               

                foreach (var booking in bookings)
                {
                    // Check if a maturity job for this booking already exists
                    var existingJob = await _maturityJobRepo.GetBy(x =>
                        x.ProductId == product.Id &&
                        x.SecurityBookingId == booking.Id &&
                        x.MaturityDate == coreBankingDate);

                    if (existingJob != null)
                    {
                        _logger.LogInformation($"Skipping existing maturity job for BookingId: {booking.Id}, ProductId: {product.Id}");
                        continue;
                    }

                    var portfolio = await _portfolioRepo.GetBy(x => x.Category == booking.Portfolio_Type_Category && x.State == ProductState.Active);

                    if (portfolio == null)
                    {
                        _logger.LogError($"Missing portfolio for {bookings.First().Portfolio_Type_Category}");
                        continue;
                    }

                    maturityJobEntries.Add(new SecurityMaturityEodJob
                    {
                        Id = Guid.NewGuid(),
                        ProductId = product.Id,
                        SecurityBookingId = booking.Id,
                        InstrumentName = booking.SecurityName,
                        SecurityName = booking.SecurityName,
                        MaturityDate = coreBankingDate,
                        FaceValue = booking.FaceValue,
                        CBN_NostroAccount = portfolio.CBN_NostroAccount,
                        FaceValueAccount = portfolio.FaceValueAccount,
                        NewInvestmentAccount = portfolio.NewInvestmentAccount,
                        Category = portfolio.Category,
                        IsSuccessful = false,
                        RetryCount = 0,
                        IsFinalFailure = false,
                        Created_At = DateTime.UtcNow,
                        Created_By = model.eocRunName,
                        Created_By_Branch = model.branchCode,
                        Created_By_BranchName = model.branchName,
                        Created_By_Id = model.id,
                        Currency = product.Currency,
                        EocRequestModel = JsonConvert.SerializeObject(model)
                    });
                }
            }

            if (maturityJobEntries.Any())
                await _maturityJobRepo.AddManyAsync(maturityJobEntries);

            await ExecuteTransaction();

            return "DONE";
        }

        public async Task ExecuteTransaction()
        {
            var unprocessedJobs = await _maturityJobRepo.GetAsync(x => !x.IsSuccessful && !x.IsFinalFailure && x.Status == Status.Pending);

            foreach (var job in unprocessedJobs)
            {
                try
                {
                   
                    var journalRsp = new JournalPostResponse();
                    var journalReq = new JournalPostModel();

                    journalRsp = await PostJournal(job);

                    if (journalRsp.IsSuccess)
                    {
                        job.IsSuccessful = true;
                        job.TransactionReference = journalRsp.value?.transactionId;
                        job.Remarks = journalRsp.responseDescription;
                        job.Status = Status.Completed;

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

        public async Task<JournalPostResponse> PostJournal(SecurityMaturityEodJob job)
        {
               
            var creditAccount = job.Category == Portfolio_Type_Category.FVPL ? job.NewInvestmentAccount : job.FaceValueAccount;

            var journal = new JournalPostModel
            {
                currencyCode = job.Currency,
                reconciliationRemarks = $"Maturity Payment Of {job.FaceValue} For {job.SecurityName}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                requestId = Guid.NewGuid().ToString(),
            };

            journal.AddDebitEntry(new()
            {
                debitAccountNumber = job.CBN_NostroAccount,
                debitAmount = job.FaceValue,
                debitNarration = $"Maturity Payment Of {job.FaceValue} For {job.SecurityName}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = creditAccount,
                creditAmount = job.FaceValue,
                creditNarration = $"Maturity Payment Of {job.FaceValue} For {job.SecurityName}"
            });

            journal.ValidateJournalEod(job.Created_By_Branch);

            return await PostJournal(journal, null, null);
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

        public async Task<JournalPostResponse> PostJournal(JournalPostModel model, AppUser user, string token)
        {
            var baseUrl = Environment.GetEnvironmentVariable(EnvNames.AccountingUrl);

            var url = $"{baseUrl}/postjournal/investment";

            _logger.LogInformation($" JournalPost Request: {JsonConvert.SerializeObject(model)}");

            var result = await _client.PostDatawithkey<JournalPostResponse>(model, url, token, "", true);

            _logger.LogInformation($" JournalPost Response: {JsonConvert.SerializeObject(result)}");

            if (!result.status)
                return new JournalPostResponse { ErrorMessage = result.message };

            if (!result.data.IsSuccess)
                return new JournalPostResponse { ErrorMessage = $"{string.Join(",", result.data?.errors?.Values.SelectMany(e => e).Select(er => er).ToArray())}" };

            return result.data;
        }
    }
}


//public async Task<string> ProcessMaturingSecuritiesAsync(EocRequestModel model)
//{
//    var coreBankingDate = DateOnly.Parse(model.coreBankingDate);
//    //var dateFrom = DateTime.Parse(model.coreBankingDate);
//    //var startofday = DateTime.SpecifyKind(dateFrom, DateTimeKind.Utc).StartofDay();
//    //var loginstaus = await _loginService.SystemUserLogin();
//    //string token = loginstaus.access;

//    //var isHolidayData = await _fiscalPeriod.isFiscalPeriodHoliday(startofday, token);

//    //if (isHolidayData.data.is_holiday)
//    //{
//    //    _logger.LogInformation($"Core Banking Date {coreBankingDate} is a holiday. Skipping maturity processing.");
//    //    return;
//    //}

//    var maturingProducts = await _productRepo.GetAsync(x => x.MaturityDate == coreBankingDate && x.State == ProductState.Active);

//    //maturity date less or equal than coreBanking date

//    var maturityJobEntries = new List<SecurityMaturityEodJob>();

//    foreach (var product in maturingProducts)
//    {
//        var bookings = new List<SecurityBooking>();


//        bookings = await _bookingRepo.GetAsync(b =>
//        b.SecurityName == product.SecurityName &&
//        b.MaturityDate == coreBankingDate);

//        if (!bookings.Any())
//        {
//            _logger.LogWarning($"No bookings found for {product.InstrumentName}");
//            continue;
//        }

//        var portfolio = await _portfolioRepo.GetBy(x => x.Category == bookings.First().Portfolio_Type_Category);

//        if (portfolio == null)
//        {
//            _logger.LogError($"Missing portfolio for {bookings.First().Portfolio_Type_Category}");
//            continue;
//        }

//        foreach (var booking in bookings)
//        {
//            maturityJobEntries.Add(new SecurityMaturityEodJob
//            {
//                Id = Guid.NewGuid(),
//                ProductId = product.Id,
//                SecurityBookingId = booking.Id,
//                InstrumentName = booking.SecurityName,
//                MaturityDate = coreBankingDate,
//                FaceValue = booking.FaceValue,
//                CBN_NostroAccount = portfolio.CBN_NostroAccount,
//                FaceValueAccount = portfolio.FaceValueAccount,
//                IsSuccessful = false,
//                RetryCount = 0,
//                IsFinalFailure = false,
//                Created_At = DateTime.UtcNow,
//                Created_By = model.eocRunName,
//                Created_By_Branch = model.branchCode,
//                Created_By_BranchName = model.branchName,    
//                Created_By_Id = model.id,
//                Currency = product.Currency,
//                EocRequestModel = JsonConvert.SerializeObject(model)
//            });
//        }
//    }

//    if (maturityJobEntries.Any())
//        await _maturityJobRepo.AddManyAsync(maturityJobEntries);

//    await ExecuteTransaction();

//    return "DONE";
//}