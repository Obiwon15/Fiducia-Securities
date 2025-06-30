
using Newtonsoft.Json;

namespace RetailCore_Securities_Management.Service.Features.JobModels;
#region FiscalPeriodHolidayModel

public class IsHolidayDataContent
{
    [JsonProperty("date")] 
    public string Date { get; set; }

    [JsonProperty("next_business_day")]
    public string NextBusinessDay { get; set; }

    [JsonProperty("is_holiday")] 
    public bool IsHoliday { get; set; }

    [JsonProperty("is_business_day")] 
    public bool IsBusinessDay { get; set; }

    [JsonProperty("is_weekend")] 
    public bool IsWeekend { get; set; }

    [JsonProperty("is_grace_period")]
    public bool IsGracePeriod { get; set; }

    [JsonProperty("fiscal_period_code")]
    public string FiscalPeriodCode { get; set; }

    [JsonProperty("is_within_current_fiscal")]
    public bool IsWithinCurrentFiscal { get; set; }

    [JsonProperty("week_ends")] 
    public string WeekEnds { get; set; }

    [JsonProperty("week_begins")]
    public string WeekBegins { get; set; }
}

#endregion
