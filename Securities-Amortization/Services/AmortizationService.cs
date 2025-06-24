using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Serialization;
using CsvHelper;
using Newtonsoft.Json;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Infrastructure.Data;
using RetailCore_Securities_Management.Infrastructure.Migrations;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model;
using RetailCore_Securities_Management.Service.Features.FiscalPeriodFeature;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures;
using RetailCore_Securities_Management.Service.Features.JournalPostingFeatures.Models;
using RetailCore_Securities_Management.Service.Features.LoginFeature;
using RetailCore_Securities_Management.Service.Util;

namespace Securities_Amortization.Services
{
    public class AmortizationService : IAmortizationService
    {
        private readonly ILogger<AmortizationService> _logger;
        private readonly IEodRepository _repo;
        private readonly IBondCalculationService _bondCalculationService;
        private readonly IJournalPostService _postService;
        private readonly IFiscalPeriod _fiscalPeriod;
        private readonly ILoginService _loginService;
        public AmortizationService(ILogger<AmortizationService> logger, IEodRepository repo, IBondCalculationService bondCalculationService, 
            IJournalPostService postService, IFiscalPeriod fiscalPeriod, ILoginService loginService)
        {
            _logger = logger;
            _repo = repo;
            _bondCalculationService = bondCalculationService;
            _postService = postService;
            _fiscalPeriod = fiscalPeriod;
            _loginService = loginService;
        }

        public async Task ProcessAmortization(EocRequestModel model)
        {
            var coreBankingDate = DateOnly.Parse(model.coreBankingDate);
            var dateFrom = DateTime.Parse(model.coreBankingDate);
            var startofday = DateTime.SpecifyKind(dateFrom, DateTimeKind.Utc).StartofDay();

            var loginstaus = await _loginService.SystemUserLogin();
            string token = loginstaus.access;
            int batchProcessed = 0;
            int batchSize = 1000;
            try
            {
                var isHolidayData = await _fiscalPeriod.isFiscalPeriodHoliday(startofday, token);
                var expectedNoofAccruals = 0;
                if (isHolidayData.data != null)
                {
                    var diff = (DateTime.Parse(isHolidayData.data.next_business_day) - DateTime.Parse(isHolidayData.data.date)).Days;
                    var actualdifference = diff - 1;
                    if (actualdifference > 0)
                        expectedNoofAccruals += actualdifference;
                }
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

                                await ProcessSingleRecord(booking, startofday, model, coreBankingDate, expectedNoofAccruals);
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
        private async Task ProcessSingleRecord(SecurityAmortization record, DateTime startofday, EocRequestModel model, DateOnly coreBankingDate, int expectedNoofAccruals)
        {
            var message = string.Empty;
            var securityAmortizationProcessing = new SecurityAmortizationProcessing();
            var postJournal = new JournalPostResponse();
            try
            {
                //var maturitydateValue = DateOnly.FromDateTime(DateTime.Now);
                // maturitydateValue = record.MaturityDate.ToDateTime(TimeOnly.MinValue);
                //DateTime Maturitydate = record.MaturityDate.ToDateTime(TimeOnly.MinValue);
                CalcInvestmentBondModel calbond = new();
                if (record.Portfolio_Type_Category == Portfolio_Type_Category.FVOCI)
                {
                    calbond.FaceValue = record.InitialFaceValue;
                    calbond.ValueDate = DateOnly.FromDateTime(record.ValueDate);
                    calbond.MaturityDate = DateOnly.FromDateTime(record.MaturityDate);
                    calbond.CouponRate = record.CouponRate;
                    calbond.CleanPrice = record.PurchasePriceOrInitailCarryingValue;
                    calbond.Interval = (SecurityPurchaseIntervals)record.CouponFrequency;
                }
                else
                {
                    calbond.FaceValue = record.FaceValue;
                    calbond.ValueDate = DateOnly.FromDateTime(record.ValueDate);
                    calbond.MaturityDate = DateOnly.FromDateTime(record.MaturityDate);
                    calbond.CouponRate = record.CouponRate;
                    calbond.CleanPrice = record.InitialPrice;
                    calbond.Interval = (SecurityPurchaseIntervals)record.CouponFrequency;
                }
                   
                    
                
                var bondcal =  _bondCalculationService.AllBondCalc(calbond);

                securityAmortizationProcessing.Id = Guid.NewGuid();
                securityAmortizationProcessing.SecurityName = record.SecurityName;
                securityAmortizationProcessing.Consideration = bondcal.Data.BondConsideration;
                securityAmortizationProcessing.FaceValue = record.InitialFaceValue;
                securityAmortizationProcessing.Price = record.PurchasePriceOrInitailCarryingValue;
                securityAmortizationProcessing.CouponRate = record.CouponRate;
                securityAmortizationProcessing.MaturityDate = record.MaturityDate;
                securityAmortizationProcessing.PurchaseDate = record.CreatedAt;
                securityAmortizationProcessing.LastAmortizationDate = coreBankingDate.ToDateTime(TimeOnly.MinValue);
                securityAmortizationProcessing.CreatedAt = DateTime.UtcNow;

                if (bondcal != null && bondcal.Data != null) 
                {
                    var days = (record.MaturityDate - startofday).Days;
                    var purchasePrice = calbond.CleanPrice;
                    var purchaseDate = record.CreatedAt;
                    var totalDiscount = record.InitialFaceValue - bondcal.Data.BondConsideration;

                    var dailyAmortizationAmount = totalDiscount / days;

                    decimal Is_holiday_weekend = expectedNoofAccruals * dailyAmortizationAmount;
                    dailyAmortizationAmount += Is_holiday_weekend;

                   securityAmortizationProcessing.PurchasePrice = calbond.CleanPrice.Value;
                    securityAmortizationProcessing.DailyAmortizationAmount = dailyAmortizationAmount;
                    securityAmortizationProcessing.TotalDiscount = totalDiscount;

                    
                    postJournal = await JournalPostAmortizationsed(record, dailyAmortizationAmount, bondcal.Data.BondConsideration, model.branchCode);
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
                securityAmortizationProcessing.Message = ex.Message;
                securityAmortizationProcessing.Request = JsonConvert.SerializeObject(model);
                if (postJournal != null)
                    securityAmortizationProcessing.Response = JsonConvert.SerializeObject(postJournal);
                await _repo.AddSecurityAmortizationProcessing(securityAmortizationProcessing);
            }

        }
        public async Task<JournalPostResponse> JournalPostAmortizationsed(SecurityAmortization amortization, decimal amount, decimal Consideration, string branchCode)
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
            journal.ValidateJournalEod(branchCode);

            return await _postService.PostJournal(journal, null, null);          

        }

    }
}
