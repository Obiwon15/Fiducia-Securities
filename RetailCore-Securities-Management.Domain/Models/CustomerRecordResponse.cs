using System.Text.Json.Serialization;

namespace RetailCore_Securities_Management.Domain.Models;

public class CustomerRecordResponse
{
    [JsonPropertyName("status")]
    public string Status { get; set; }
    [JsonPropertyName("message")]
    public string Message { get; set; }
    [JsonPropertyName("data")]
    public CustomerRecordData Data { get; set; }
}

public class CustomerRecordData
{
    [JsonPropertyName("customerRecordRecords")]
    public List<CustomerRecord> CustomerRecordRecords { get; set; }
}

public class CustomerRecord
{
    [JsonPropertyName("customerName")]
    public string CustomerName { get; set; }
    [JsonPropertyName("customerId")]
    public string CustomerId { get; set; }
    [JsonPropertyName("counterPartyId")]
    public string CounterPartyId { get; set; }
}