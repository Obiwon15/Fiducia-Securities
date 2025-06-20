using System.Text.Json.Serialization;

namespace Securities_Daily_Interest_Accruals_Job.Data;

public class LoginModel
{
    [JsonProperty("email")] 
    public string Email { get; set; }
    [JsonProperty("password")] 
    public string Password { get; set; }
}
