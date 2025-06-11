using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RepoDb;
using RepoDb.Enumerations;
using Securities.Functions.Domain;
using Securities.Functions.Features.Bonds;
using Securities_Jobs.Persistence;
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
            _logger.LogInformation("Starting daily interest accrual processing for date: {ProcessingDate}", processingDate);

            // Get all active interest-bearing securities
            var activeSecurities = await _securityInstrumentDb.GetWhereAsync(
            new QueryGroup(new List<QueryField>
            {
                    new("IssueDate", Operation.LessThanOrEqual, processingDate),
                    new("MaturityDate", Operation.GreaterThan, processingDate),
            }));

            _logger.LogInformation("Found {activeSecurities} active securities for processing", activeSecurities.Count());

            foreach (var security in activeSecurities)
            {
                try
                {
                    await ProcessSecurityAccrual(security, processingDate, cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error processing accrual for security {SecurityCode}", security.SecurityCode);
                }
            }

            //await _context.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("Completed daily interest accrual processing for date: {ProcessingDate}", processingDate);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing daily accruals for date {ProcessingDate}", processingDate);
            throw;
        }
    }

    private async Task ProcessSecurityAccrual(SecurityInstrument security, DateOnly processingDate, CancellationToken cancellationToken)
    {
        // Validate the security data
        ValidateSecurityData(security);

        // Get previous day's cumulative accrual
        var previousAccruals = await _interestAccruals.GetWhereAsync(
                       new QueryGroup(new List<QueryField>
                       {
                            new("SecurityCode", Operation.LessThanOrEqual, security.SecurityCode),
                       }),
                       new List<OrderField> { new("AccrualDate", Order.Descending) });
        var previousAccrual = previousAccruals?.FirstOrDefault();

        // Calculate daily accrual
        var dailyAccrual = CalculateDailyAccrual(security, processingDate);

        // Calculate new cumulative accrual
        var cumulativeAccrual = (previousAccrual?.CumulativeAccruedInterest ?? 0) + dailyAccrual;

        // Create accrual record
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
            DayCountBasis = security.DayCountBasis,
            Currency = security.Currency,
            PortfolioTypeCategory = security.PortfolioTypeCategory,
            TransactionReference = GenerateTransactionReference(security.SecurityCode, processingDate),
            IsActive = true
        };

        //_context.InterestAccruals.Add(accrualRecord);
        await _interestAccruals.InsertAsync(accrualRecord);

        // Handle coupon payment date
        if (processingDate == security.NextCouponDate)
        {
            security.LastCouponDate = security.NextCouponDate;
            security.NextCouponDate = CouponDates.COUPNCDCalc(processingDate, security.MaturityDate, security.CouponInterval);
            security.CurrentAccruedInterest = 0;
            await _securityInstrumentDb.UpdateAsync(security);

            _logger.LogInformation(
                "Reset accrual for security {SecurityCode} on coupon date. New next coupon date: {NextCouponDate}",
                security.SecurityCode,
                security.NextCouponDate);
        }
        else
        {
            security.CurrentAccruedInterest = cumulativeAccrual;
            //_context.SecurityInstruments.Update(security);
            await _securityInstrumentDb.UpdateAsync(security);
        }
    }

    private decimal CalculateDailyAccrual(SecurityInstrument security, DateOnly processingDate)
    {
        var perCouponRate = security.CouponRate / 100;

        decimal dailyAccrual = security.DayCountBasis switch
        {
            "ACT/ACT" => CalculateActualActual(security, processingDate, perCouponRate),
            "ACT/360" => CalculateActual360(security, perCouponRate),
            "ACT/365" => CalculateActual365(security, perCouponRate),
            "30/360-US" => Calculate30360US(security, processingDate, perCouponRate),
            "30/360" => Calculate30360Euro(security, processingDate, perCouponRate),
            _ => throw new ArgumentException($"Unsupported day count basis: {security.DayCountBasis}")
        };

        return Math.Round(dailyAccrual * security.FaceValue, 8);
    }

    private decimal CalculateActualActual(SecurityInstrument security, DateOnly processingDate, decimal perCouponRate)
    {
        var daysInYear = DateTime.IsLeapYear(processingDate.Year) ? 366m : 365m;
        return BondsCalculator.AccruedInterestCalc(processingDate, security.MaturityDate, perCouponRate, security.CouponInterval, 1);
    }

    private decimal CalculateActual360(SecurityInstrument security, decimal perCouponRate)
    {
        return perCouponRate / 360m;
    }

    private decimal CalculateActual365(SecurityInstrument security, decimal perCouponRate)
    {
        return perCouponRate / 365m;
    }

    private decimal Calculate30360US(SecurityInstrument security, DateOnly processingDate, decimal perCouponRate)
    {
        return BondsCalculator.AccruedInterestCalc(processingDate, security.MaturityDate, perCouponRate, security.CouponInterval, 4);
    }

    private decimal Calculate30360Euro(SecurityInstrument security, DateOnly processingDate, decimal perCouponRate)
    {
        return BondsCalculator.AccruedInterestCalc(processingDate, security.MaturityDate, perCouponRate, security.CouponInterval, 4);
    }

    private void ValidateSecurityData(SecurityInstrument security)
    {
        if (security.CouponRate <= 0)
            throw new ArgumentException($"Invalid coupon rate for security {security.SecurityCode}");

        if (security.FaceValue <= 0)
            throw new ArgumentException($"Invalid face value for security {security.SecurityCode}");

        if (security.MaturityDate <= security.IssueDate)
            throw new ArgumentException($"Invalid maturity date for security {security.SecurityCode}");

        if (security.CouponInterval <= 0)
            throw new ArgumentException($"Invalid coupon interval for security {security.SecurityCode}");
    }

    private string GenerateTransactionReference(string securityCode, DateOnly processingDate)
    {
        return $"ACCR_{securityCode}_{processingDate:yyyyMMdd}_{Guid.NewGuid().ToString("N").Substring(0, 8)}";
    }
}
