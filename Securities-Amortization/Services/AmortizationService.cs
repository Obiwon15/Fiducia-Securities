using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Infrastructure;
using RetailCore_Securities_Management.Infrastructure.Data;
using RetailCore_Securities_Management.Service.Util;

namespace Securities_Amortization.Services
{
    public class AmortizationService : IAmortizationService
    {
        private readonly ILogger<AmortizationService> _logger;
        private readonly IEodRepository _repo;

        public AmortizationService(ILogger<AmortizationService> logger, IEodRepository repo)
        {
            _logger = logger;
            _repo = repo;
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
                //var insertAccruals = _repo.InsertAmortization(corebankingDate);
                var insertAccruals = 1;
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

                            //foreach (var booking in activebookings)
                            //{

                            //    await ProcessSingleRecord(booking, startofday, model, expectedNoofAccruals, coreBankingDate, token);
                            //}
                            //batchProcessed += batchSize;
                        }
                    }



                }

            }
            catch (Exception ex)
            {

                _logger.LogInformation($"Amortization Process Error: {ex}");
            }
        }
    }
}
