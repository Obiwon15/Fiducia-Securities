namespace RetailCore_Securities_Management.Domain.Entities.Booking
{
    /// <summary>
    /// Snapshot & Freeze Engine — GL-level snapshot (PRD §12).
    ///
    /// IMPORTANT SCOPE NOTE: this system posts journal entries to an external core-banking
    /// GL over HTTP but has no API to query that GL's actual account balance back. There is
    /// no local ledger to independently reconcile against. What's captured here is therefore
    /// NOT a true GL reconciliation (PRD §13.3's "Portfolio Fair Value = GL Investment Asset
    /// Balance" cannot be verified) — it is a same-day summary of the debits/credits THIS
    /// system itself posted to each account, reconstructed from the journal audit trails each
    /// EOD engine already writes (SecurityValuationEodEntry, OciRecyclingRecord,
    /// CouponAccrualAndAmortizationEod, CouponPaymentEodRecord, SecurityMaturityEodJob).
    /// There is deliberately no Opening/ClosingBalance field here — fabricating a running
    /// balance we cannot verify against the real GL would be worse than not having one.
    /// Treat this as an internal cross-check of what we believe we posted, not proof the
    /// books agree with core banking.
    /// </summary>
    public class GlAccountSnapshot : BaseEntity
    {
        public Guid RunId { get; set; }
        public string BatchId { get; set; }
        public DateOnly BusinessDate { get; set; }
        public int SnapshotVersion { get; set; }

        public string GlAccountNumber { get; set; }
        public string GlAccountLabel { get; set; }

        public decimal TotalDebitsToday { get; set; }
        public decimal TotalCreditsToday { get; set; }
        public int PostingCount { get; set; }
    }
}
