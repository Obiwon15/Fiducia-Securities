using System.Text.Json.Serialization;

namespace Securities_Daily_Interest_Accruals_Job.Data;
#region JournalPostResponse

public class Value
{
    [JsonProperty("transactionId")] public string TransactionId { get; set; }
}

#endregion
