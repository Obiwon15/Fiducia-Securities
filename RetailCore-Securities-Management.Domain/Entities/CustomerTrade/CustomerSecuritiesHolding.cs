using RetailCore_Securities_Management.Domain.Common;

namespace RetailCore_Securities_Management.Domain.Entities.CustomerTrade
{
    /// <summary>
    /// Represents a CASA customer's beneficial ownership record for a single
    /// interest-bearing instrument. Created on BUY, reduced on partial SELL,
    /// and closed (Status = Inactive) when Face Value reaches zero.
    /// Per doc §4.7 and §5.6.
    /// </summary>
    public class CustomerSecuritiesHolding : BaseEntity
    {
        /// <summary>External customer identifier from the core-banking system.</summary>
        public string CustomerId { get; set; }

        /// <summary>FK to the Product (instrument) being held.</summary>
        public Guid InstrumentId { get; set; }

        /// <summary>Security category of the held instrument.</summary>
        public Security_Category SecurityCategory { get; set; }

        /// <summary>Outstanding face value still held by the customer.</summary>
        public decimal FaceValue { get; set; }

        /// <summary>
        /// Total acquisition cost (clean value paid at trade time).
        /// Reduced pro-rata on partial SELLs.
        /// </summary>
        public decimal AcquisitionCost { get; set; }

        /// <summary>
        /// Trade-time accrued interest recorded at the last BUY.
        /// Settlement tracking only — not income recognition.
        /// </summary>
        public decimal TradeAccruedInterest { get; set; }

        /// <summary>Value date of the trade that opened or last increased this holding.</summary>
        public DateTime HoldingStartDate { get; set; }

        /// <summary>
        /// Last date from which coupon accrual is measured.
        /// Set to value date on BUY; updated by the Accrual Engine / Corporate Actions.
        /// </summary>
        public DateTime LastAccrualCutoffDate { get; set; }

        /// <summary>Whether daily coupon accrual applies to this holding.</summary>
        public bool IsAccrualBearing { get; set; }

        /// <summary>
        /// Whether this holding is eligible to receive future coupon payments
        /// from the Corporate Actions module.
        /// </summary>
        public bool IsCorporateActionEligible { get; set; }

        /// <summary>
        /// Active while the customer holds a position.
        /// Set to Inactive when face value reaches zero on full SELL.
        /// Reuses existing ProductState enum (Active = 2, Inactive = 1).
        /// </summary>
        public ProductState Status { get; set; }
    }
}
