using System.Text.Json.Serialization;

namespace Securities_Daily_Interest_Accruals_Job.Data;

public class LoginModel
{
    [JsonPropertyName("email")] public string Email { get; set; }
    [JsonPropertyName("password")] public string Password { get; set; }
}
