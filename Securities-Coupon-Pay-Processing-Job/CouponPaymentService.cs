using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Infrastructure;
using Securities.Functions.Domain;
using Securities.Functions.Features.Bonds;
using System.Text.Json;

namespace Securities_Coupon_Pay_Processing_Job;

public class CouponPaymentService : ICouponPaymentService
{
    private readonly IGenericRepository<CouponSchedule> _couponSchedule;
    private readonly ILogger<CouponPaymentService> _logger;
    private readonly BondsCalculator _calculator;
    private readonly string _reportPath;

    public CouponPaymentService(
        ILogger<CouponPaymentService> logger,
        IGenericRepository<CouponSchedule> couponSchedule,
        string reportPath = "Reports")
    {
        _logger = logger;
        _calculator = new BondsCalculator();
        _reportPath = reportPath;
        _couponSchedule = couponSchedule;
    }

    public async Task<CouponPaymentSummary> ProcessCouponPayments(
        DateOnly processingDate,
        bool isDryRun = false,
        CancellationToken cancellationToken = default)
    {
        var summary = new CouponPaymentSummary();

        try
        {
            _logger.LogInformation("Starting coupon payment processing for date: {Date}", processingDate);

            // Get all coupon schedules due today for interest-bearing securities
            var sql = """
                    SELECT cs.*, sb.* 
                    FROM "CouponSchedules" cs
                    INNER JOIN "SecurityBookings" sb ON cs."SecurityBookingId" = sb."Id"
                    WHERE cs."CouponDate" = @ProcessingDate
                    AND cs."IsProcessed" = FALSE
                """;

            var dueCoupons = await _couponSchedule.GetAllQueryable(x => x.ProcessedDate == processingDate, null, x => x.SecurityBooking);

            foreach (var coupon in dueCoupons)
            {
                try
                {
                    var security = await _couponSchedule.GetBy(x => x.SecurityCode == coupon.SecurityCode);

                    if (security is null)
                    {
                        LogError(summary, $"Security not found: {coupon.SecurityCode}");
                        continue;
                    }

                    // Get settled positions for this security
                    var positions = new List<SecurityBooking> { };//await GetSettledPositions(security.SecurityCode, processingDate);

                    foreach (var position in positions)
                    {
                        try
                        {
                            var payment = await ProcessSingleCouponPayment(
                                security, position, coupon, processingDate, isDryRun);

                            if (payment != null)
                            {
                                if (position.BookingType == BookingType.Customer)
                                    summary.TotalCustomerPayments += payment.CouponAmount;
                                else
                                    summary.TotalProprietaryIncome += payment.CouponAmount;

                                summary.ProcessedPaymentsCount++;
                            }
                        }
                        catch (Exception ex)
                        {
                            LogError(summary, $"Error processing position {position.Id} for security {security.SecurityCode}: {ex.Message}");
                        }
                    }

                    if (!isDryRun)
                    {
                        coupon.IsProcessed = true;
                        coupon.ProcessedDate = processingDate;
                        await _couponSchedule.UpdateAsync(coupon);
                    }
                }
                catch (Exception ex)
                {
                    LogError(summary, $"Error processing coupon schedule {coupon.Id}: {ex.Message}");
                }
            }

            //if (!isDryRun)
            //await _couponSchedule.SaveChangesAsync(cancellationToken);

            //await GeneratePaymentReport(processingDate, summary, isDryRun);

            _logger.LogInformation("Completed coupon payment processing for date: {Date}. Processed: {Count} payments",
                processingDate, summary.ProcessedPaymentsCount);
        }
        catch (Exception ex)
        {
            LogError(summary, $"Fatal error in coupon payment processing: {ex.Message}");
            _logger.LogError(ex, "Fatal error in coupon payment processing");
            throw;
        }

        return summary;
    }

    private async Task<CouponPayment> ProcessSingleCouponPayment(
        CouponSchedule security,
        SecurityBooking position,
        CouponSchedule coupon,
        DateOnly processingDate,
        bool isDryRun)
    {
        // Calculate coupon amount based on day count basis
        var daysInPeriod = GetDaysInPeriod(security.CouponFrequency);
        var dayCountDenominator = GetDayCountDenominator(security.DayCountBasis, processingDate);

        var couponAmount = CalculateCouponAmount(
            position.FaceValue,
            security.CouponRate,
            daysInPeriod,
            dayCountDenominator);

        var payment = new CouponPayment
        {
            Id = Guid.NewGuid(),
            SecurityCode = security.SecurityCode,
            PaymentDate = processingDate,
            FaceValueHeld = position.FaceValue,
            CouponRate = security.CouponRate,
            CouponAmount = couponAmount,
            BeneficiaryAccountId = position.SubAccountId.Value,
            TransactionReference = GenerateTransactionReference(security.SecurityCode, processingDate),
            ProcessingDateTime = DateTime.UtcNow,
            //HolderType = position.HolderType,
            Currency = security.Currency,
            IsProcessed = !isDryRun,
            ProcessingStatus = isDryRun ? "Simulated" : "Processed",
            PortfolioType = coupon.Portfolio_Type_Category,
            IsDryRun = isDryRun
        };

        if (!isDryRun)
        {
            // Generate accounting entries
            await GenerateAccountingEntries(payment);

            // Update portfolio balance
            await UpdatePortfolioBalance(position, couponAmount);

            //_context.CouponPayments.Add(payment);
        }

        return payment;
    }

    private decimal CalculateCouponAmount(
        decimal faceValueHeld,
        decimal couponRate,
        int daysInPeriod,
        decimal dayCountDenominator)
    {
        return faceValueHeld * (couponRate / 100m) * daysInPeriod / dayCountDenominator;
    }

    private async Task GenerateAccountingEntries(CouponPayment payment)
    {
        // TODO: Implement actual accounting entries based on your GL system
        // This is a placeholder for the actual implementation
        var journalEntry = new
        {
            DebitAccount = "NOSTRO_ACCOUNT",
            //CreditAccount = payment.HolderType == HolderType.Customer
            //    ? payment.BeneficiaryAccountId
            //    : "BANK_INCOME_ACCOUNT",
            Amount = payment.CouponAmount,
            payment.Currency,
            ValueDate = payment.PaymentDate,
            Narrative = $"Coupon Payment for {payment.SecurityCode}"
        };

        // Log the journal entry for audit
        _logger.LogInformation("Generated journal entry: {Entry}",
            JsonSerializer.Serialize(journalEntry));
    }


    private async Task UpdatePortfolioBalance(
        SecurityBooking position,
        decimal couponAmount)
    {
        // TODO: Implement actual portfolio balance update
        position.AccruedInterest += couponAmount;
        //_context.SecurityPositions.Update(position);
    }
 
    private void LogError(CouponPaymentSummary summary, string error)
    {
        summary.ErrorCount++;
        summary.ProcessingErrors.Add(error);
        _logger.LogError(error);
    }

    private string GenerateTransactionReference(string securityCode, DateOnly processingDate)
    {
        return $"CPN_{securityCode}_{processingDate:yyyyMMdd}_{Guid.NewGuid().ToString("N").Substring(0, 8)}";
    }

    private static int GetDaysInPeriod(int couponFrequency) => couponFrequency switch
    {
        1 => 365, // Annual
        2 => 180, // Semi-annual
        4 => 90,  // Quarterly
        12 => 30, // Monthly
        _ => throw new ArgumentException($"Unsupported coupon frequency: {couponFrequency}")
    };

    private static decimal GetDayCountDenominator(string dayCountBasis, DateOnly processingDate) => dayCountBasis switch
    {
        "ACT/ACT" => DateTime.IsLeapYear(processingDate.Year) ? 366m : 365m,
        "ACT/360" => 360m,
        "ACT/365" => 365m,
        "30/360-US" or "30/360" => 360m,
        _ => throw new ArgumentException($"Unsupported day count basis: {dayCountBasis}")
    };
}