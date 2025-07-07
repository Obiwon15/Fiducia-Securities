using Newtonsoft.Json;
using RetailCore_Securities_Management.Domain.Common;
using RetailCore_Securities_Management.Domain.Models;
using RetailCore_Securities_Management.Service.Util;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Service.Features.FiscalPeriodFeature;

public class FiscalPeriod : IFiscalPeriod
{
    private readonly Serilog.ILogger _logger;
    private readonly IHttpHelper _htppHelper;

    public FiscalPeriod(Serilog.ILogger logger, IHttpHelper htppHelper)
    {
        _logger = logger;
        _htppHelper = htppHelper;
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
            var data = await _htppHelper.PostData<IsHolidayResponseModel>(dateValue, url, token);
            if (!data.status)
            {
                var logError = $"FisicalPeriod Request failed!!!";

                throw new ValidationException(logError);
            }
            return data.data;
        }
        catch (Exception ex)
        {

            _logger.Error($"FiscalPeriodError: {ex.Message}");
        }

        return response;

    }

}
