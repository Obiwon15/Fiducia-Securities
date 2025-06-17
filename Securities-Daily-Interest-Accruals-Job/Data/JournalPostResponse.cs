using System.Text.Json.Serialization;

namespace Securities_Daily_Interest_Accruals_Job.Data;
#region JournalPostResponse

public class JournalPostResponse
{
    [JsonPropertyName("value")] public Value Value { get; set; }

    [JsonPropertyName("requestId")] public string RequestId { get; set; }

    [JsonPropertyName("errorMessage")] public string ErrorMessage { get; set; }

    [JsonPropertyName("errors")]
    public IDictionary<string, string[]> Errors { get; set; } = new Dictionary<string, string[]>();

    [JsonPropertyName("hasError")] public bool HasError { get; set; }

    [JsonPropertyName("responseCode")] public string ResponseCode { get; set; }

    [JsonPropertyName("responseDescription")]
    public string ResponseDescription { get; set; }

    [JsonPropertyName("requestTime")] public DateTime RequestTime { get; set; }

    [JsonPropertyName("responseTime")] public DateTime ResponseTime { get; set; }

    [JsonPropertyName("activityTime")] public decimal ActivityTime { get; set; }

    [JsonPropertyName("isSuccess")] public bool IsSuccess { get; set; }

    //[JsonPropertyName("journalPost")]
    //public JournalPostModel? JournalPost { get; set; }
}

#endregion
