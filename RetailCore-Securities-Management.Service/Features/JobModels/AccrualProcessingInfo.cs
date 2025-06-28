namespace RetailCore_Securities_Management.Service.Features.JobModels;

public class AccrualProcessingInfo
{
    public Guid JobId { get; set; } = Guid.NewGuid();
    public DateOnly ProcessingDate { get; set; }
    public DateOnly? NextBusinessDay { get; set; }
    public int AccrualDays { get; set; } = 1;
    public bool IsHolidayPeriod { get; set; }
    public string Status { get; set; }
    public DateTime StartTime { get; set; } = DateTime.UtcNow;
    public int ProcessedCount { get; set; }
    public int ErrorCount { get; set; }
    public List<string> Errors { get; } = new();
}

public class AccrualInsertInfo
{
    public Guid ProcessingJobId { get; set; }
    public int DaysAccrued { get; set; }
    public bool IsHolidayPeriod { get; set; }
    public DateOnly NextBusinessDay { get; set; }
    public DateOnly CoreBankingDate { get; set; }
    public int AccrualDays { get; set; }
}
