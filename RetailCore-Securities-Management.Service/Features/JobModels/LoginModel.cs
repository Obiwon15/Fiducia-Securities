using Newtonsoft.Json;
using System.Text.Json.Serialization;

namespace RetailCore_Securities_Management.Service.Features.JobModels;

public class LoginModel
{
    [JsonProperty("email")] 
    public string Email { get; set; }
    [JsonProperty("password")] 
    public string Password { get; set; }
}
