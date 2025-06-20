using System.Text.Json.Serialization;

namespace Securities_Daily_Interest_Accruals_Job.Data;

public class LoginResponse
{
    [JsonProperty("refresh")] public string Refresh { get; set; }
    [JsonProperty("access")] public string Access { get; set; }
}
