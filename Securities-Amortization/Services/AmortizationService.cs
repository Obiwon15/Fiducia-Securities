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
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature;
using RetailCore_Securities_Management.Service.Features.BondCalculationFeature.Model;
using RetailCore_Securities_Management.Service.Features.EocLogFeature;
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
        private readonly IEocLogService _eocLogService;
        public AmortizationService(ILogger<AmortizationService> logger, IEodRepository repo, IBondCalculationService bondCalculationService, 
            IJournalPostService postService, IFiscalPeriod fiscalPeriod, ILoginService loginService, IEocLogService eocLogService)
        {
            _logger = logger;
            _repo = repo;
            _bondCalculationService = bondCalculationService;
            _postService = postService;
            _fiscalPeriod = fiscalPeriod;
            _loginService = loginService;
            _eocLogService = eocLogService;
        }

        public async Task ProcessAmortization(EocRequestModel model)
        {
            var coreBankingDate = DateOnly.Parse(model.coreBankingDate);
            var dateFrom = DateTime.Parse(model.coreBankingDate);
            var startofday = DateTime.SpecifyKind(dateFrom, DateTimeKind.Utc).StartofDay();

            var loginstaus = await _loginService.SystemUserLogin();
            string token = loginstaus.access;
            // EOC audit log for process start
            await _eocLogService.PublishEocActivityLog(new EocActivityLogModel
            {
                RequestModel = model,
                ActivityStatus = "Initiated",
                LogMessage = $"Amortization EOC process has started for date {model.coreBankingDate}",
                LogLevel = "Information",
                AuditLogToken = token,
                ImpactedDatabaseTables = new List<string> { "SecurityAmortization" },
                HasActivityRunEnded = false,
                TotalSuccessful = 0,
                TotalFailed = 0,
                IsSuccess = true,
                LogObjects = new List<LogObject>()
            });

            int batchProcessed = 0;
            int batchSize = 1000;
            bool lastactivity = false;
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
                    var lastrecord = records.Last();
                    if (records.Count() > 0)
                    {
                        int total = records.Count();
                        var logmessage = $"Daily Security Amortization Started. Processing {total} records";
                        await _eocLogService.PublishFirstEocLog(model, total, "", logmessage);
                        while (true)
                        {
                            if (batchProcessed >= records.Count()) break;

                            var activebookings = records
                              .Skip(batchProcessed)
                                .Take(batchSize)
                                .ToList();

                            foreach (var booking in activebookings)
                            {
                                if (booking == lastrecord)
                                    lastactivity = true;
                                await ProcessSingleRecord(booking, model, coreBankingDate, lastactivity);
                            }
                            batchProcessed += batchSize;
                        }
                    }



                }
                else
                {
                    await _eocLogService.PublishNoRecordEocLog(model, 0);
                }

            }
            catch (Exception ex)
            {
                await _eocLogService.PublishEocLogSecurityAmortization(model, null, 0, false, false, ex.Message, "", "", "");
                _logger.LogInformation($"Amortization Process Error: {ex}");
            }
        }
        private async Task ProcessSingleRecord(SecurityAmortization record, EocRequestModel model, DateOnly coreBankingDate, bool lastactivity)
        {
            var message = string.Empty;
            var securityAmortizationProcessing = new SecurityAmortizationProcessing();
            var postJournal = new JournalPostResponse();
            try
            {
                var bondcal = new AppResponse<CalcInvestmentBondResponse>();
                //var maturitydateValue = DateOnly.FromDateTime(DateTime.Now);
                // maturitydateValue = record.MaturityDate.ToDateTime(TimeOnly.MinValue);
                //DateTime Maturitydate = record.MaturityDate.ToDateTime(TimeOnly.MinValue);
                CalcInvestmentBondModel calbond = new();
                if (record.Portfolio_Type_Category == Portfolio_Type_Category.Amortized_Cost)
                {
                    if(record.InitialFaceValue == record.FaceValue)
                        calbond.CleanPrice = record.InitialPrice;
                    else
                        calbond.CleanPrice = record.PurchasePriceOrInitailCarryingValue;
                    calbond.FaceValue = record.InitialFaceValue;
                    calbond.ValueDate = DateOnly.FromDateTime(record.ValueDate);
                    calbond.MaturityDate = DateOnly.FromDateTime(record.MaturityDate);
                    calbond.CouponRate = record.CouponRate;
                    calbond.Interval = (SecurityPurchaseIntervals)record.CouponFrequency;
                    _logger.LogInformation($"{record.SecurityName} AllBondCalc Request: {JsonConvert.SerializeObject(calbond)} {record.SecurityCode}");
                    bondcal = _bondCalculationService.AllBondCalc(calbond);
                    _logger.LogInformation($"{record.SecurityName} AllBondCalc Response: {JsonConvert.SerializeObject(bondcal)} {record.SecurityCode}");
                }
                if (record.Portfolio_Type_Category == Portfolio_Type_Category.Amortized_Cost)
                {
                    securityAmortizationProcessing.PurchasePrice = calbond.CleanPrice.Value;
                    securityAmortizationProcessing.Consideration = bondcal.Data.BondConsideration;
                }

                else
                {
                    securityAmortizationProcessing.Consideration = record.CurrentCarryingValue;
                }
                   

                securityAmortizationProcessing.Id = Guid.NewGuid();
                securityAmortizationProcessing.SecurityName = record.SecurityName;
                securityAmortizationProcessing.FaceValue = record.InitialFaceValue;
                securityAmortizationProcessing.Price = record.PurchasePriceOrInitailCarryingValue;
                securityAmortizationProcessing.CouponRate = record.CouponRate;
                securityAmortizationProcessing.MaturityDate = record.MaturityDate;
                securityAmortizationProcessing.PurchaseDate = record.CreatedAt;
                securityAmortizationProcessing.LastAmortizationDate = coreBankingDate.ToDateTime(TimeOnly.MinValue);
                securityAmortizationProcessing.CreatedAt = DateTime.UtcNow;

                if (bondcal == null|| bondcal.Data == null && record.Portfolio_Type_Category == Portfolio_Type_Category.Amortized_Cost) 
                {
                    message = $"{record.SecurityName} AllBondCal Failed";
                    securityAmortizationProcessing.Message = message;
                    securityAmortizationProcessing.PurchasePrice = 0M;
                    securityAmortizationProcessing.DailyAmortizationAmount = 0M;
                    securityAmortizationProcessing.TotalDiscount = 0M;
                    await _repo.AddSecurityAmortizationProcessing(securityAmortizationProcessing);
                }
                
                var dailyInput = await _repo.GetDailyAmortizationInput(record.SecurityCode);
                var faceValue = dailyInput?.FaceValue ?? record.FaceValue;
                var openingBookValue = dailyInput?.OpeningBookValue ?? record.CurrentCarryingValue;
                var couponRate = dailyInput?.CouponRate ?? record.CouponRate;

                if (faceValue <= 0)
                {
                    message = $"{record.SecurityName} skipped for amortization because holding Face Value is non-positive.";
                    securityAmortizationProcessing.Message = message;
                    securityAmortizationProcessing.DailyAmortizationAmount = 0M;
                    securityAmortizationProcessing.TotalDiscount = 0M;
                    await _repo.AddSecurityAmortizationProcessing(securityAmortizationProcessing);
                    return;
                }

                var portfolioEir = dailyInput?.PortfolioEIR > 0
                    ? dailyInput.PortfolioEIR
                    : (bondcal?.Data?.YieldRate > 0 ? bondcal.Data.YieldRate : couponRate);

                var dayCountDivisor = ResolveDayCountDivisor(dailyInput?.DayCountBasis);
                var dayFraction = 1M / dayCountDivisor;

                var dailyCouponAccrual = Math.Round(faceValue * (couponRate / 100M) * dayFraction, 8);
                var dailyEirInterest = Math.Round(openingBookValue * (portfolioEir / 100M) * dayFraction, 8);
                var dailyAmortizationAmount = Math.Round(dailyEirInterest - dailyCouponAccrual, 8);
                var totalDiscount = record.InitialFaceValue - record.CurrentCarryingValue;
                _logger.LogInformation($"{record.SecurityName} Amortization Details: {JsonConvert.SerializeObject(bondcal)} {record.SecurityCode}");

               
                securityAmortizationProcessing.DailyAmortizationAmount = dailyAmortizationAmount;
                securityAmortizationProcessing.TotalDiscount = totalDiscount;

                if (record.Portfolio_Type_Category == Portfolio_Type_Category.Amortized_Cost)
                    postJournal = await JournalPostAmortizationsed(record, dailyAmortizationAmount, bondcal.Data.BondConsideration, model.branchCode);
                else
                    postJournal = await JournalPostAmortizationsed(record, dailyAmortizationAmount, record.CurrentCarryingValue, model.branchCode);
                
                if (postJournal != null && postJournal.value != null && postJournal.IsSuccess && !postJournal.hasError)
                {

                    message = $"{record.SecurityName}, Daily Amortization for booking {record.SecurityCode} is {dailyAmortizationAmount} (EIR Interest: {dailyEirInterest}, Coupon Accrual: {dailyCouponAccrual})";
                    await _eocLogService.PublishEocLogSecurityAmortization(model, null, 0, true, lastactivity, postJournal.ErrorMessage, "", Environment.GetEnvironmentVariable(EnvNames.SecurityAssetGl), Environment.GetEnvironmentVariable(EnvNames.InterestIncomeGl));
                   
                }
                else
                {
                    message = $"{record.SecurityName} {postJournal?.ErrorMessage}";
                    await _eocLogService.PublishEocLogSecurityAmortization(model, null, 0, false, lastactivity, postJournal.ErrorMessage, "", Environment.GetEnvironmentVariable(EnvNames.SecurityAssetGl), Environment.GetEnvironmentVariable(EnvNames.InterestIncomeGl));
                }
                securityAmortizationProcessing.Message = message;
                securityAmortizationProcessing.Request = JsonConvert.SerializeObject(model);
                securityAmortizationProcessing.Response = JsonConvert.SerializeObject(postJournal);
                await _repo.AddSecurityAmortizationProcessing(securityAmortizationProcessing);



            }
            catch (Exception ex)
            {
                _logger.LogError($"{record.SecurityName} Error processing record {record.SecurityName}: {ex}");
                securityAmortizationProcessing.Message = ex.Message;
                securityAmortizationProcessing.Request = JsonConvert.SerializeObject(model);
                if (postJournal != null)
                    securityAmortizationProcessing.Response = JsonConvert.SerializeObject(postJournal);
                await _repo.AddSecurityAmortizationProcessing(securityAmortizationProcessing);
                await _eocLogService.PublishEocLogSecurityAmortization(model, null, 0, false, lastactivity, ex.Message, "", "", "");
            }

        }
        private static decimal ResolveDayCountDivisor(CountBasis? dayCountBasis)
        {
            return dayCountBasis switch
            {
                CountBasis.Actual_360 => 360M,
                CountBasis.Thirty_360 => 360M,
                CountBasis.Actual_365 => 365M,
                _ => 365M
            };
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

            // ═══════════════════════════════════════════════════════════════════════
            // For HTM (Amortized_Cost): Use portfolio-level GL accounts
            // Per HTM Spec:
            //   Premium Amortisation: DR Interest Income/P&L, CR Premium on HTM Securities
            //   Discount Accretion:   DR Discount on HTM Securities, CR Interest Income/P&L
            //
            // The amortisation component is the difference between EIR-based interest
            // and coupon accrual. If total discount > 0 (FV > Carrying), the carrying
            // value accretes up; if < 0 (premium), the carrying value amortises down.
            // ═══════════════════════════════════════════════════════════════════════
            if (amortization.Portfolio_Type_Category == Portfolio_Type_Category.Amortized_Cost)
            {
                var incomeAccount = !string.IsNullOrEmpty(amortization.InterestIncomeAccount)
                    ? amortization.InterestIncomeAccount
                    : !string.IsNullOrEmpty(amortization.PorLAccount)
                        ? amortization.PorLAccount
                        : Environment.GetEnvironmentVariable(EnvNames.InterestIncomeGl);

                // Positive daily amortization => discount accretion.
                // Negative daily amortization => premium amortization.
                if (amount >= 0)
                {
                    // Discount Accretion: DR Discount Account, CR Interest Income
                    var discountAccount = !string.IsNullOrEmpty(amortization.DiscountPremiumAccount)
                        ? amortization.DiscountPremiumAccount
                        : Environment.GetEnvironmentVariable(EnvNames.SecurityAssetGl);

                    journal.AddDebitEntry(new()
                    {
                        debitAccountNumber = discountAccount,
                        debitAmount = Math.Abs(amount),
                        debitNarration = $"Discount Accretion for {amortization.SecurityName}"
                    });

                    journal.AddCreditEntry(new()
                    {
                        creditAccountNumber = incomeAccount,
                        creditAmount = Math.Abs(amount),
                        creditNarration = $"Discount Accretion Income for {amortization.SecurityName}"
                    });
                }
                else
                {
                    // Premium Amortisation: DR Interest Income/P&L, CR Premium Account
                    var premiumAccount = !string.IsNullOrEmpty(amortization.PremiumAccount)
                        ? amortization.PremiumAccount
                        : Environment.GetEnvironmentVariable(EnvNames.SecurityAssetGl);

                    journal.AddDebitEntry(new()
                    {
                        debitAccountNumber = incomeAccount,
                        debitAmount = Math.Abs(amount),
                        debitNarration = $"Premium Amortisation for {amortization.SecurityName}"
                    });

                    journal.AddCreditEntry(new()
                    {
                        creditAccountNumber = premiumAccount,
                        creditAmount = Math.Abs(amount),
                        creditNarration = $"Premium Amortisation for {amortization.SecurityName}"
                    });
                }
            }
            else
            {
                // Non-HTM amortization: use original env-var based approach
                journal.AddDebitEntry(new()
                {
                    debitAccountNumber = Environment.GetEnvironmentVariable(EnvNames.InterestIncomeGl),
                    debitAmount = Math.Abs(amount),
                    debitNarration = $"Amortization for {amortization.SecurityName} security"
                });

                journal.AddCreditEntry(new()
                {
                    creditAccountNumber = Environment.GetEnvironmentVariable(EnvNames.SecurityAssetGl),
                    creditAmount = Math.Abs(amount),
                    creditNarration = $"Amortization for {amortization.SecurityName} security"
                });
            }

            //journal.ValidateJournal(user);
            journal.ValidateJournalEod(branchCode);

            return await _postService.PostJournal(journal, null, null);
        }

    }
}
