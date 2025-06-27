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
            //fiscal period
            //Pick all reords from different tables
            //insert into maturity table
            //process each records from the maturoty table
            //insert into transactions table 
            //update maturity table : status, retries

           
            var today = DateOnly.FromDateTime(DateTime.UtcNow);

            var maturingProducts = await _productRepo.GetAsync(x => x.MaturityDate == today && x.State == ProductState.Active);

            foreach (var product in maturingProducts)
            {
                try
                {
                    var relatedBookings = await _bookingRepo.GetAsync(b =>
                        b.SecurityName == product.InstrumentName &&
                        b.MaturityDate == today    /*&&
                     b.State == ProductState.Active*/);

                    if (!relatedBookings.Any())
                    {
                        _logger.LogWarning($"No active bookings found for product {product.InstrumentName} on maturity date {today}");
                        continue;
                    }

                    var portfolio = await _portfolioRepo.GetBy(x => x.Category == relatedBookings.First().Portfolio_Type_Category);

                    if (portfolio == null)
                    {
                        _logger.LogError($"Portfolio mapping not found for category {relatedBookings.First().Portfolio_Type_Category}");
                        continue;
                    }

                    foreach (var booking in relatedBookings)
                    {
                        var maturityAmount = booking.FaceValue;

                        var journalPosting = await MaturityJournalPosting(booking, portfolio, product);

                        if (journalPosting == null)
                        {
                            _logger.LogError($"Journal Posting returned null");
                            continue;
                        }

                        if (journalPosting.hasError)
                        {
                            _logger.LogError($"Journal Posting Response Error Message: {journalPosting.ErrorMessage}");
                            continue;
                        }

                        if (journalPosting.IsSuccess)
                        {
                            product.State = ProductState.Inactive;
                            
                            await _productRepo.UpdateAsync(product);
                        }

                        await InsertTransactionRecord(booking, journalPosting, today);
                       
                        await InsertJobTransactionRecord(product, booking, portfolio, journalPosting, today);

                        _logger.LogInformation($"Successfully processed maturity for security {booking.SecurityName}");
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, $"Error processing maturity for product {product.ProductName}");

                    await _maturityJobRepo.AddAsync(new SecurityMaturityEodJob
                    {
                        ProductId = product.Id,
                        SecurityBookingId = Guid.Empty,
                        IsSuccessful = false,
                        Remarks = $"Error: {ex.Message}"
                    });
                }
            }
        }
   
        public async Task<JournalPostResponse> MaturityJournalPosting(SecurityBooking booking, PortfolioCategory portfolio, Product product)
        {
            JournalPostModel journal = new()
            {
                currencyCode = product.Currency,
                reconciliationRemarks = $"Maturity payment for {booking.SecurityName}",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                requestId = Guid.NewGuid().ToString(),
            };
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = portfolio.CBN_NostroAccount,
                debitAmount = booking.FaceValue,
                debitNarration = $"Maturity payment for {booking.SecurityName}"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = portfolio.FaceValueAccount,
                creditAmount = booking.FaceValue,
                creditNarration = $"Maturity payment for {booking.SecurityName}"
            });

            journal.ValidateJournalEod(booking.Created_By_Branch);

            return await _journalService.PostJournal(journal, null, null);
        }

        public async Task InsertTransactionRecord(SecurityBooking booking, JournalPostResponse journalPosting, DateOnly date)
        {
            var transaction = new SecurityTransaction
            {
                SecurityBookingId = booking.Id,
                TradeDate = date,
                ValueDate = date,
                FaceValue = booking.FaceValue,
                Price = booking.Price,
                Consideration = booking.Consideration,
                DirtyPrice = booking.DirtyPrice,
                AccruedInterest = booking.AccruedInterest,
                Yield = booking.Yield,
                SecurityName = booking.SecurityName,
                SecurityCode = booking.SecurityCode,
                Currency = booking.Currency,
                JournalPostingReference = journalPosting.value.transactionId,
                Narration = $"Journal posted for maturity of {booking.SecurityName}",
                IsCompleted = journalPosting.IsSuccess ? true : false,
                IsJournalPosted = journalPosting.IsSuccess ? true : false,
                Position = booking.Position
            };

            await _transactionRepo.AddAsync(transaction);
        }

        public async Task InsertJobTransactionRecord(Product product, SecurityBooking booking, PortfolioCategory portfolio, JournalPostResponse journalPosting, DateOnly date)
        {
            var jobAudit = new SecurityMaturityEodJob
            {
                ProductId = product.Id,
                SecurityBookingId = booking.Id,
                InstrumentName = booking.SecurityName,
                MaturityDate = date,
                FaceValue = booking.FaceValue,
                CBN_NostroAccount = portfolio.CBN_NostroAccount,
                FaceValueAccount = portfolio.FaceValueAccount,
                JournalPayload = "",
                JournalResponse = JsonConvert.SerializeObject(journalPosting),
                TransactionReference = journalPosting.value.transactionId,
                IsSuccessful = journalPosting.IsSuccess ? true : false,
                Remarks = journalPosting.responseDescription,
                FailureReason = journalPosting.ErrorMessage,
                RetryCount = 0,
                IsFinalFailure = journalPosting.hasError ? true : false,
            };

            await _maturityJobRepo.AddAsync(jobAudit);
        }
    }
}



/*
   public class MaturityProcessorService
   {
       private readonly IJournalService _journalService;
       private readonly ICustomerService _customerService;
       private readonly IInvestmentTransactionService _transactionService;
       private readonly IEodRepository _eodRepo;
       private readonly INotificationService _notificationService;
       private readonly IEocLogService _eocLogService;
       private readonly IEodAuditLogService _auditLogService;
       private readonly ILogger _logger;

       public MaturityProcessorService( IJournalService journalService,ICustomerService customerService,IInvestmentTransactionService transactionService,IEodRepository eodRepo,INotificationService notificationService,IEocLogService eocLogService,IEodAuditLogService auditLogService,ILogger logger)
       {
           _journalService = journalService;
           _customerService = customerService;
           _transactionService = transactionService;
           _eodRepo = eodRepo;
           _notificationService = notificationService;
           _eocLogService = eocLogService;
           _auditLogService = auditLogService;
           _logger = logger;
       }

       public async Task<JournalPostResponse> ProcessMaturityAsync(InvestmentBooking booking,InvestmentProduct product,string token,EOD eod)
       {
           if (!ValidateBooking(booking, product, out var validationError))
               return FailedResponse(validationError);

           var response = await PostPrincipalAsync(booking, product, token, eod);

           if (!response.IsSuccess) 
               return response;

           var interestResult = await PostInterestAsync(booking, product, token, eod);

           if (!interestResult.IsSuccess) 
               return interestResult;

           var taxResult = await PostTaxChargesAsync(booking, product, token, eod);

           if (!taxResult.IsSuccess) 
               return taxResult;

           await FinalizeBookingAsync(booking, product, response, eod);
           await SendNotificationAsync(booking, product, token);

           return SuccessResponse(response);
       }

       private bool ValidateBooking(InvestmentBooking booking, InvestmentProduct product, out string error)
       {
           if (string.IsNullOrWhiteSpace(booking.CustomerInvestmentAccount))
           {
               error = "Customer investment account is empty.";
               return false;
           }

           if (string.IsNullOrWhiteSpace(booking.AccountforLiquidation))
           {
               error = "Liquidation account not set.";
               return false;
           }

           if (string.IsNullOrWhiteSpace(product.LiabilityAccount))
           {
               error = "Liability account not set in product.";
               return false;
           }

           error = null;
           return true;
       }

       private async Task<JournalPostResponse> PostPrincipalAsync(InvestmentBooking booking, InvestmentProduct product, string token,EOD eod)
       {
           var result = await _journalService.PostPrincipalAsync(booking, product, token, eod);

           if (result.IsSuccess)
               await _transactionService.SaveJournalTransaction(booking, result.journalPost, TransactionType.Maturity, result.TransactionRef);

           return result;
       }

       private async Task<JournalPostResponse> PostInterestAsync( InvestmentBooking booking,InvestmentProduct product,string token, EOD eod)
       {
           if (booking.CapitalizationMethod == CapitalizationMethod.UponBooking) return SuccessResponse();

           var result = await _journalService.PostInterestAsync(booking, product, token, eod);

           if (result.IsSuccess)
               await _transactionService.SaveJournalTransaction(booking, result.journalPost, TransactionType.MaturityInterest, result.TransactionRef);

           return result;
       }

       private async Task<JournalPostResponse> PostTaxChargesAsync( InvestmentBooking booking,InvestmentProduct product,string token,EOD eod)
       {
           var result = await _journalService.PostTaxChargesAsync(booking, product, token, eod);

           if (result.IsSuccess)
               await _transactionService.SaveJournalTransaction(booking, result.journalPost, TransactionType.MaturityTaxandCharges, result.TransactionRef);

           return result;
       }

       private async Task FinalizeBookingAsync(InvestmentBooking booking, InvestmentProduct product,JournalPostResponse journalResponse,EOD eod)
       {
           booking.Principal = 0;
           booking.InvestmentBookingStatus = InvestmentBookingStatus.Liquidated;

           _eodRepo.UpdateBooking(booking.Id, booking.InterestOnInvestment, booking.NumberofAccruals, booking.Principal, (int)booking.InvestmentBookingStatus);

           var balance = await _transactionService.GetCustomerAccountBalance(booking.CustomerInvestmentAccount);

           if (balance?.value?.clearedBalance <= 0)
           {
               var closeRequest = new CLoseAccountRequestModel
               {
                   accountNo = booking.CustomerInvestmentAccount,
                   lastModifiedBy = "EODService"
               };

               await _customerService.CloseInvestmentAccount(closeRequest);
           }
       }

       private async Task SendNotificationAsync(InvestmentBooking booking, InvestmentProduct product, string token)
       {
           try
           {
               if (string.IsNullOrEmpty(booking.CustomerEmailAddress)) 
                   return;

               var data = NotificationHelper.BuildMaturityData(booking, product);
               var model = NotificationHelper.BuildEmailModel(booking.CustomerEmailAddress, booking.CustomerName, data);

               await _notificationService.SendNoficationMaturity(model, token);
           }
           catch (Exception ex)
           {
               _logger.Error(ex, "Notification failed");
           }
       }

       private static JournalPostResponse FailedResponse(string message) =>
           new() { IsSuccess = false, hasError = true, ErrorMessage = message };

       private static JournalPostResponse SuccessResponse(JournalPostResponse response = null) =>
           response ?? new JournalPostResponse { IsSuccess = true, hasError = false, ErrorMessage = "Completed" };
   }
   */