using System.Text.Json.Serialization;

namespace Securities_Daily_Interest_Accruals_Job.Data;
#region FiscalPeriodHolidayModel

public class IsHolidayResponseModel
{
    [JsonPropertyName("success")] public bool Success { get; set; }

    [JsonPropertyName("data")] public IsHolidayDataContent Data { get; set; }
}

#endregion
#region JournalPostResponse

#endregion
