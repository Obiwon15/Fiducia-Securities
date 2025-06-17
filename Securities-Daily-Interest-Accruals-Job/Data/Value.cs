using System.Text.Json.Serialization;

namespace Securities_Daily_Interest_Accruals_Job.Data;
#region JournalPostResponse

public class Value
{
    [JsonPropertyName("transactionId")] public string TransactionId { get; set; }
}

#endregion
