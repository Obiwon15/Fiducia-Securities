using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Serialization;
using Newtonsoft.Json;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Infrastructure.Data;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using RetailCore_Securities_Management.Service.Util;

namespace Securities_Amortization.Services
{
    public class AmortizationService : IAmortizationService
    {
        private readonly ILogger<AmortizationService> _logger;
        private readonly IEodRepository _repo;
        private readonly IBondCalculationService _bondCalculationService;
        private readonly IJournalPostService _postService;
        public AmortizationService(ILogger<AmortizationService> logger, IEodRepository repo, IBondCalculationService bondCalculationService, IJournalPostService postService)
        {
            _logger = logger;
            _repo = repo;
            _bondCalculationService = bondCalculationService;
            _postService = postService;
        }

        public async Task ProcessAmortization(EocRequestModel model)
        {
            var coreBankingDate = DateOnly.Parse(model.coreBankingDate);
            var dateFrom = DateTime.Parse(model.coreBankingDate);
            var startofday = DateTime.SpecifyKind(dateFrom, DateTimeKind.Utc).StartofDay();

            //var loginstaus = await SystemUserLogin(model);
            //string token = loginstaus.access;
            int batchProcessed = 0;
            int batchSize = 1000;
            try
            {
                
                var date = dateFrom.Date;
                DateTime runDate = date.Date;
                DateTime corebankingDate = dateFrom.Date;
                var insertAccruals = _repo.InsertAmortization(corebankingDate);
                //var insertAccruals = 1;
                if (insertAccruals > 0)
                {
                    _logger.LogInformation($"Amortization Running At EOC Date: {runDate}");
                    var records = _repo.GetSecurityAmortizations();

                    if (records.Count() > 0)
                    {
                        while (true)
                        {
                            if (batchProcessed >= records.Count()) break;

                            var activebookings = records
                              .Skip(batchProcessed)
                                .Take(batchSize)
                                .ToList();

                            foreach (var booking in activebookings)
                            {

                                await ProcessSingleRecord(booking, startofday, model, coreBankingDate);
                            }
                            batchProcessed += batchSize;
                        }
                    }



                }

            }
            catch (Exception ex)
            {

                _logger.LogInformation($"Amortization Process Error: {ex}");
            }
        }
        private async Task ProcessSingleRecord(SecurityAmortization record, DateTime startofday, EocRequestModel model, DateOnly coreBankingDate)
        {
            var message = string.Empty;
            try
            {
                //var maturitydateValue = DateOnly.FromDateTime(DateTime.Now);
               // maturitydateValue = record.MaturityDate.ToDateTime(TimeOnly.MinValue);
                DateTime Maturitydate = record.MaturityDate.ToDateTime(TimeOnly.MinValue);
                CalcInvestmentBondModel calbond = new() 
                {
                    FaceValue = record.FaceValue,
                    ValueDate = record.ValueDate,
                    MaturityDate = record.MaturityDate,
                    CouponRate = record.CouponRate,
                    CleanPrice = record.InitialPrice,
                    Interval = (SecurityPurchaseIntervals)record.CouponFrequency
                };
                
                var bondcal =  _bondCalculationService.AllBondCalc(calbond);
                var securityAmortizationProcessing = new SecurityAmortizationProcessing
                {
                    Id = Guid.NewGuid(),
                    SecurityName = record.SecurityName,
                    Consideration = bondcal.Data.BondConsideration,
                    FaceValue = record.InitialFaceValue,
                    Price = record.PurchasePriceOrInitailCarryingValue,
                    CouponRate = record.CouponRate,
                    MaturityDate = Maturitydate,
                    PurchaseDate = record.CreatedAt,
                    LastAmortizationDate = coreBankingDate.ToDateTime(TimeOnly.MinValue),
                    CreatedAt = DateTime.UtcNow
                };

                if (bondcal != null && bondcal.Data != null) 
                {
                    var days = (Maturitydate - startofday).Days;
                    var purchasePrice = record.InitialPrice;
                    var purchaseDate = record.CreatedAt;
                    var totalDiscount = purchasePrice - bondcal.Data.BondConsideration;

                    var dailyAmortizationAmount = totalDiscount / days;

                    securityAmortizationProcessing.PurchasePrice = purchasePrice;
                    securityAmortizationProcessing.DailyAmortizationAmount = dailyAmortizationAmount;
                    securityAmortizationProcessing.TotalDiscount = totalDiscount;


                    
                    var postJournal = await JournalPostAmortizationsed(record, totalDiscount, bondcal.Data.BondConsideration);
                    if (postJournal != null && postJournal.value != null && postJournal.IsSuccess && !postJournal.hasError) 
                    {
                        
                       message = $"{record.SecurityName}, Daily Amortization accrual for booking {record.SecurityCode} is {dailyAmortizationAmount}";

                    }
                    else
                    {
                        message = $"{record.SecurityName} {postJournal?.ErrorMessage}";
                    }
                    securityAmortizationProcessing.Message = message;
                    securityAmortizationProcessing.Request = JsonConvert.SerializeObject(model);
                    securityAmortizationProcessing.Response = JsonConvert.SerializeObject(postJournal);
                    await _repo.AddSecurityAmortizationProcessing(securityAmortizationProcessing);
                }
                else
                {
                    message = $"{record.SecurityName} AllBondCal Failed";
                    securityAmortizationProcessing.Message = message;
                    securityAmortizationProcessing.PurchasePrice = 0M;
                    securityAmortizationProcessing.DailyAmortizationAmount = 0M;
                    securityAmortizationProcessing.TotalDiscount = 0M;
                    await _repo.AddSecurityAmortizationProcessing(securityAmortizationProcessing);
                }

                

            }
            catch (Exception ex)
            {
                _logger.LogError($"{record.SecurityName} Error processing record {record.SecurityName}: {ex}");
            }

        }
        public async Task<JournalPostResponse> JournalPostAmortizationsed(SecurityAmortization amortization, decimal amount, decimal Consideration)
        {
            

            JournalPostModel journal = new()
            {
                currencyCode = amortization.Currency,
                reconciliationRemarks = $"Amortization for {amortization.SecurityName} security",
                transactionSubSource = TransactionSubSource.PURCHASEOFSECURITIES,
                requestId = Guid.NewGuid().ToString(),
            };
            journal.AddDebitEntry(new()
            {
                debitAccountNumber = Environment.GetEnvironmentVariable(EnvNames.SecurityAssetGl),
                debitAmount = amount,
                debitNarration = $"Amortization for {amortization.SecurityName} security"
            });

            journal.AddCreditEntry(new()
            {
                creditAccountNumber = Environment.GetEnvironmentVariable(EnvNames.InterestIncomeGl),
                creditAmount = amount,
                creditNarration = $"Amortization for {amortization.SecurityName} security"
            });

            //journal.ValidateJournal(user);
            journal.ValidateJournalEod();

            return await _postService.PostJournal(journal, null, null);
           

        }
    }
}
