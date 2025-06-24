using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Models;

namespace RetailCore_Securities_Management.Service.Features.FiscalPeriodFeature
{
    public class FiscalPeriod : IFiscalPeriod
    {
        private readonly Serilog.ILogger _logger;

        public FiscalPeriod(Serilog.ILogger logger)
        {
            _logger = logger;

        }

        public async Task<IsHolidayResponseModel> isFiscalPeriodHoliday(DateTime date, string token)
        {
            var response = new IsHolidayResponseModel();
            var _client = new HttpClient();
            DateOnly datetime = DateOnly.FromDateTime(date);
            var dateValue = new FiscalPeriodHolidayModel()
            {
                date = datetime.ToString("yyyy-MM-dd")
            };

            var baseUrl = Environment.GetEnvironmentVariable(EnvNames.FiscalPeriodUrl);

            var url = $"{baseUrl}/api/v2/fiscal-periods/date-info";

            _logger.Information($"FiscalPeriodUrl: {url}");

            var payload = JsonConvert.SerializeObject(dateValue);
            try
            {
                ServicePointManager.ServerCertificateValidationCallback += (sender, certificate, chain, sslPolicyErrors) => true;

                using var request = new HttpRequestMessage(HttpMethod.Post, url);
                request.Headers.Add("Authorization", token);
                _logger.Information($"FisicalPeriod Request: {payload}");
                var content = new StringContent(payload, Encoding.UTF8, "application/json");
                request.Content = content;
                var responseData = await _client.SendAsync(request);
                _logger.Information($"FisicalPeriod responseData: {responseData}");
                var result = await responseData.Content.ReadAsStringAsync();
                responseData.EnsureSuccessStatusCode();
                _logger.Information($"FisicalPeriod Response: {result}");
                return JsonConvert.DeserializeObject<IsHolidayResponseModel>(result);

            }
            catch (Exception ex)
            {

                _logger.Error($"FiscalPeriodError: {ex.Message}");
            }

            return response;

        }

    }
}
