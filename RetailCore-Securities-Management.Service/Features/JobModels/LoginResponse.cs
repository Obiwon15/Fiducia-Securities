using Newtonsoft.Json;
using System.Text.Json.Serialization;

namespace RetailCore_Securities_Management.Service.Features.JobModels;

public class LoginResponse
{
    [JsonProperty("refresh")] public string Refresh { get; set; }
    [JsonProperty("access")] public string Access { get; set; }
}
