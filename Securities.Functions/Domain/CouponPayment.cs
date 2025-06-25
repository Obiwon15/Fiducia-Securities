using RetailCore_Securities_Management.Domain.Common;
using System;

namespace Securities.Functions.Domain;


    
public class CouponPaymentSummary
{
    public decimal TotalCustomerPayments { get; set; }
    public decimal TotalProprietaryIncome { get; set; }
    public int ProcessedPaymentsCount { get; set; }
    public int SkippedPaymentsCount { get; set; }
    public int ErrorCount { get; set; }
    public List<string> ProcessingErrors { get; set; } = new();
}