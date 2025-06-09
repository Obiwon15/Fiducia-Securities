using Microsoft.EntityFrameworkCore;
using RepoDb;
using RepoDb.Enumerations;
using Securities.Functions.Features.Bonds;
using Securities.Functions.Domain;
using Securities_Jobs.Persistence.RepoDb;

namespace Securities_Jobs.DailyInterestAccrualsWorker1Services;

public class InterestAccrualService
{
    private readonly IGenericRepoDb<SecurityInstrument> _securityInstrumentDb;
    private readonly IGenericRepoDb<InterestAccrual> _interestAccruals;
    private readonly ILogger<InterestAccrualService> _logger;

    public InterestAccrualService(IGenericRepoDb<SecurityInstrument> securityInstrumentDb, ILogger<InterestAccrualService> logger, IGenericRepoDb<InterestAccrual> interestAccruals)
    {
        _securityInstrumentDb = securityInstrumentDb;
        _logger = logger;
        _interestAccruals = interestAccruals;
    }

    public async Task ProcessDailyAccruals(DateOnly processingDate, CancellationToken cancellationToken)
    {
        try
        {

            // Get all active securities
            var activeSecurities = await _securityInstrumentDb.GetWhereAsync(
                new QueryGroup(new List<QueryField>
                {
                    new("IssueDate", Operation.LessThanOrEqual, processingDate),
                    new("MaturityDate", Operation.GreaterThan, processingDate),
                }));

            foreach (var security in activeSecurities)
            {
                try
                {
                    var dailyAccrual = CalculateDailyAccrual(security, processingDate);

                    // Get previous day's cumulative accrual
                    var fields = new List<QueryField>
                    {
                        new("IssueDate", Operation.LessThanOrEqual, processingDate),
                        new("MaturityDate", Operation.GreaterThan, processingDate),
                    };
                    var where = new QueryGroup(fields);
                    var previousAccruals = await _interestAccruals.GetWhereAsync(
                        new QueryGroup(new List<QueryField>
                        {
                            new("SecurityCode", Operation.LessThanOrEqual, security.SecurityCode),
                        }),
                        new List<OrderField> { new("AccrualDate", Order.Descending) });
                    var previousAccrual = previousAccruals?.FirstOrDefault();
                    var cumulativeAccrual = (previousAccrual?.CumulativeAccruedInterest ?? 0) + dailyAccrual;

                    // Create new accrual record
                    var accrualRecord = new InterestAccrual
                    {
                        Id = Guid.NewGuid(),
                        SecurityCode = security.SecurityCode,
                        AccrualDate = processingDate,
                        DailyAccrualAmount = dailyAccrual,
                        CumulativeAccruedInterest = cumulativeAccrual,
                        FaceValue = security.FaceValue,
                        CouponRate = security.CouponRate,
                        NextCouponDate = security.NextCouponDate,
                        MaturityDate = security.MaturityDate,
                        Portfolio = security.Portfolio,
                        TransactionReference = $"ACCR_{security.SecurityCode}_{processingDate:yyyyMMdd}"
                    };

                    await _interestAccruals.InsertAsync(accrualRecord);

                    // If this is a coupon date, reset the cumulative accrual
                    if (processingDate == security.NextCouponDate)
                    {
                        security.LastCouponDate = security.NextCouponDate;
                        security.NextCouponDate = CouponDates.COUPNCDCalc(processingDate, security.MaturityDate, security.CouponInterval);
                        security.CurrentAccruedInterest = 0;
                        await _securityInstrumentDb.UpdateAsync(security);
                    }
                    else
                    {
                        security.CurrentAccruedInterest = cumulativeAccrual;
                        await _securityInstrumentDb.UpdateAsync(security);
                    }

                    _logger.LogInformation("Processed accrual for security {SecurityCode} on {Date}", security.SecurityCode, processingDate);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error processing accrual for security {SecurityCode}", security.SecurityCode);
                }
            }

            //await _genericRepoDb.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing daily accruals for date {Date}", processingDate);
            throw;
        }
    }

    private decimal CalculateDailyAccrual(SecurityInstrument security, DateOnly processingDate)
    {
        var daysInYear = GetDaysInYear(security.DayCountBasis);
        var perCouponRate = security.CouponRate / 100;

        // Calculate daily accrual based on day count convention
        decimal dailyAccrual = security.DayCountBasis switch
        {
            "ACT/ACT" => BondsCalculator.AccruedInterestCalc(processingDate, security.MaturityDate, perCouponRate, security.CouponInterval, 1),
            "ACT/360" => BondsCalculator.AccruedInterestCalc(processingDate, security.MaturityDate, perCouponRate, security.CouponInterval, 2),
            "ACT/365" => BondsCalculator.AccruedInterestCalc(processingDate, security.MaturityDate, perCouponRate, security.CouponInterval, 3),
            "30/360-US" or "30/360" => BondsCalculator.AccruedInterestCalc(processingDate, security.MaturityDate, perCouponRate, security.CouponInterval, 4),
            _ => throw new ArgumentException($"Unsupported day count basis: {security.DayCountBasis}")
        };

        return dailyAccrual * security.FaceValue / 100;
    }

    private int GetDaysInYear(string dayCountBasis) => dayCountBasis switch
    {
        "ACT/ACT" => DateTime.IsLeapYear(DateTime.Now.Year) ? 366 : 365,
        "ACT/360" => 360,
        "ACT/365" => 365,
        "30/360-US" or "30/360" => 360,
        _ => throw new ArgumentException($"Unsupported day count basis: {dayCountBasis}")
    };
}
