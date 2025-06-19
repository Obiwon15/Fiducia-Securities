global using Newtonsoft.Json;

namespace Securities_Daily_Interest_Accruals_Job.Data;
#region FiscalPeriodHolidayModel

public class IsHolidayResponseModel
{
    [JsonProperty("success")] public bool Success { get; set; }

    [JsonProperty("data")] public IsHolidayDataContent Data { get; set; }
}

#endregion

