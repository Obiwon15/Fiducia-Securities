using System.Text.Json.Serialization;

namespace Securities_Daily_Interest_Accruals_Job.Data;

public class LoginResponse
{
    [JsonPropertyName("refresh")] public string Refresh { get; set; }
    [JsonPropertyName("access")] public string Access { get; set; }
}
