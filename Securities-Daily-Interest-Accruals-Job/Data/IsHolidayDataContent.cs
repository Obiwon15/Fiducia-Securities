using System.Text.Json.Serialization;

namespace Securities_Daily_Interest_Accruals_Job.Data;
#region FiscalPeriodHolidayModel

public class IsHolidayDataContent
{
    [JsonPropertyName("date")] public string Date { get; set; }

    [JsonPropertyName("next_business_day")]
    public string NextBusinessDay { get; set; }

    [JsonPropertyName("is_holiday")] public bool IsHoliday { get; set; }

    [JsonPropertyName("is_business_day")] public bool IsBusinessDay { get; set; }

    [JsonPropertyName("is_weekend")] public bool IsWeekend { get; set; }

    [JsonPropertyName("is_grace_period")] public bool IsGracePeriod { get; set; }

    [JsonPropertyName("fiscal_period_code")]
    public string FiscalPeriodCode { get; set; }

    [JsonPropertyName("is_within_current_fiscal")]
    public bool IsWithinCurrentFiscal { get; set; }

    [JsonPropertyName("week_ends")] public object WeekEnds { get; set; }

    [JsonPropertyName("week_begins")] public object WeekBegins { get; set; }
}

#endregion
#region JournalPostResponse

#endregion
