using RetailCore_Securities_Management.Domain.Common;

namespace RetailCore_Securities_Management.Domain.Entities.Booking;

public class CouponPayment : BaseEntity
{
    public string SecurityCode { get; set; }
    public DateOnly PaymentDate { get; set; }
    public decimal FaceValueHeld { get; set; }
    public decimal CouponRate { get; set; }
    public decimal CouponAmount { get; set; }
    //public Guid BeneficiaryAccountId { get; set; }
    public string TransactionReference { get; set; }
    public DateTime ProcessingDateTime { get; set; }
    public HolderType HolderType { get; set; }
    public string Currency { get; set; }
    public bool IsProcessed { get; set; }
    public string ProcessingStatus { get; set; }
    public string ErrorMessage { get; set; }
    public Portfolio_Type_Category PortfolioType { get; set; }
    public string ProcessedBy { get; set; }
}
