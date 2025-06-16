using Microsoft.EntityFrameworkCore;
using RepoDb;
using RepoDb.Enumerations;
using RetailCore_Securities_Management.Domain.Entities;
using RetailCore_Securities_Management.Domain.Entities.Booking;
using RetailCore_Securities_Management.Infrastructure.Migrations;
using Securities.Functions.Domain;
using Securities.Functions.Features.Bonds;
using Securities.Shared.infrastructure.Persistence;
using Securities.Shared.infrastructure.Persistence.RepoDb;
using System.Text.Json;

namespace Securities_Jobs.CouponPayProcessingWorkerServices;

public class CouponPaymentService
{
    private readonly IGenericRepoDb<CouponSchedule> _couponSchedule;
    //private readonly ApplicationDbContext _context;
    private readonly ILogger<CouponPaymentService> _logger;
    private readonly BondsCalculator _calculator;
    private readonly string _reportPath;

    public CouponPaymentService(
        //ApplicationDbContext context,
        ILogger<CouponPaymentService> logger,
        IGenericRepoDb<CouponSchedule> couponSchedule,
        string reportPath = "Reports")
    {
        //_context = context;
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

            var dueCoupons = await _couponSchedule.QueryWithJoinAsync<CouponSchedule, SecurityBooking, CouponSchedule>(
                sql,
                (cs, sb) =>
                {
                    cs.SecurityBooking = sb;
                    return cs;
                },
                new { ProcessingDate = processingDate }
            );

            foreach (var coupon in dueCoupons)
            {
                try
                {
/*                    var security = await _context.SecurityInstruments
                        .FirstOrDefaultAsync(s => s.SecurityCode == coupon.SecurityCode, cancellationToken);
*/
                    var securityList = await _couponSchedule.GetWhereAsync(
                        new QueryGroup(new List<QueryField>
                        {
                            new("SecurityCode", Operation.Equal, coupon.SecurityCode)
                        }));

                    var security = securityList?.FirstOrDefault();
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

    //private async Task<List<SecurityBooking>> GetSettledPositions(
    //    string securityCode,
    //    DateOnly processingDate)
    //{
    //    // TODO: Implement actual query to get settled positions
    //    // This is a placeholder implementation
    //    return await _context.SecurityPositions
    //        .Where(p => p.SecurityCode == securityCode &&
    //                   p.SettlementDate <= processingDate &&
    //                   p.FaceValueHeld > 0)
    //        .ToListAsync();
    //}

    private async Task UpdatePortfolioBalance(
        SecurityBooking position,
        decimal couponAmount)
    {
        // TODO: Implement actual portfolio balance update
        position.AccruedInterest += couponAmount;
        //_context.SecurityPositions.Update(position);
    }
    /*
    private async Task GeneratePaymentReport(
        DateOnly processingDate,
        CouponPaymentSummary summary,
        bool isDryRun)
    {
        try
        {
            var reportFileName = $"CouponPayments_{processingDate:yyyyMMdd}_{(isDryRun ? "DryRun" : "Actual")}.xlsx";
            var reportPath = Path.Combine(_reportPath, reportFileName);

            Directory.CreateDirectory(_reportPath);

            using var workbook = new XLWorkbook();
            var worksheet = workbook.Worksheets.Add("Coupon Payments");

            // Add headers
            worksheet.Cell(1, 1).Value = "Security Code";
            worksheet.Cell(1, 2).Value = "Payment Date";
            worksheet.Cell(1, 3).Value = "Face Value";
            worksheet.Cell(1, 4).Value = "Coupon Amount";
            worksheet.Cell(1, 5).Value = "Beneficiary";
            worksheet.Cell(1, 6).Value = "Status";

            // Add data
            var payments = await _context.CouponPayments
                .Where(p => p.PaymentDate == processingDate)
                .OrderBy(p => p.SecurityCode)
                .ToListAsync();

            var row = 2;
            foreach (var payment in payments)
            {
                worksheet.Cell(row, 1).Value = payment.SecurityCode;
                worksheet.Cell(row, 2).Value = payment.PaymentDate.ToString("yyyy-MM-dd");
                worksheet.Cell(row, 3).Value = payment.FaceValueHeld;
                worksheet.Cell(row, 4).Value = payment.CouponAmount;
                worksheet.Cell(row, 5).Value = payment.BeneficiaryAccountId;
                worksheet.Cell(row, 6).Value = payment.ProcessingStatus;
                row++;
            }

            // Add summary
            worksheet.Cell(row + 2, 1).Value = "Summary";
            worksheet.Cell(row + 3, 1).Value = "Total Customer Payments:";
            worksheet.Cell(row + 3, 2).Value = summary.TotalCustomerPayments;
            worksheet.Cell(row + 4, 1).Value = "Total Proprietary Income:";
            worksheet.Cell(row + 4, 2).Value = summary.TotalProprietaryIncome;
            worksheet.Cell(row + 5, 1).Value = "Processed Payments:";
            worksheet.Cell(row + 5, 2).Value = summary.ProcessedPaymentsCount;
            worksheet.Cell(row + 6, 1).Value = "Skipped Payments:";
            worksheet.Cell(row + 6, 2).Value = summary.SkippedPaymentsCount;
            worksheet.Cell(row + 7, 1).Value = "Errors:";
            worksheet.Cell(row + 7, 2).Value = summary.ErrorCount;

            workbook.SaveAs(reportPath);
            _logger.LogInformation("Generated coupon payment report: {Path}", reportPath);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error generating coupon payment report");
        }
    }
*/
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