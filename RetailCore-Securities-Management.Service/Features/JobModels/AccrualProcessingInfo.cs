using RetailCore_Securities_Management.Domain.Common;

namespace RetailCore_Securities_Management.Service.Features.JobModels;

public class AccrualProcessingInfo
{
    public Guid ProcessingJobId { get; set; } = Guid.NewGuid();
    public DateOnly ProcessingDate { get; set; }
    public DateOnly? NextBusinessDay { get; set; }
    public int AccrualDays { get; set; } = 1;
    public bool IsHolidayPeriod { get; set; }
    public DateOnly CoreBankingDate { get; set; }
    public string Status { get; set; }
    public string TransactionReference { get; set; } = Guid.NewGuid().ToString();
    public DateTime StartTime { get; set; } = DateTime.UtcNow;
    public int ProcessedCount { get; set; }
    public int ErrorCount { get; set; }
    public List<string> Errors { get; } = new();
    public Guid[] ProductIds { get; set; }
    public Portfolio_Type_Category Portfolio_Type_Category { get; set; }
}
