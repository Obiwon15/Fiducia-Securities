using System.Text.Json.Serialization;
using Newtonsoft.Json;

namespace RetailCore_Securities_Management.Service.Features.JobModels;
#region JournalPostResponse

public class Value
{
    [JsonProperty("transactionId")] public string TransactionId { get; set; }
}

#endregion
