using Newtonsoft.Json;

namespace RetailCore_Securities_Management.Service.Features.JobModels;
#region FiscalPeriodHolidayModel

public class IsHolidayResponseModel
{
    [JsonProperty("success")] public bool Success { get; set; }

    [JsonProperty("data")] public IsHolidayDataContent Data { get; set; }
}

#endregion

