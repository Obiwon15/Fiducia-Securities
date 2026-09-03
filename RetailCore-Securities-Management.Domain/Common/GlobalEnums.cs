using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RetailCore_Securities_Management.Domain.Common
{
    public enum ProductState
    {
        Pending = 0,
        Inactive = 1,
        Active = 2,
        Matured = 3
    }
    public enum HolderType
    {
        Customer = 0,
        Proprietary = 1
    }
    public enum RequestStatus
    {
        Draft = 0,
        InReview = 1,
        Approved = 2,
        InIssue = 3
    }

    public enum Portfolio_Type_Category
    {
        //Face Value Through Profit And Loss
        FVPL=0,

        //Face Value Through other comprehensive income
        FVOCI=1,

        //Amortized Cost i.e . Held to Maturity(HTM)
        Amortized_Cost = 2,

        // Third Party GL Mapping
        ThirdPartySettlement = 3,
        ThirdPartySoloTrade = 4,
        NA = 5
    }

    public enum Portfolio_Sub
    {
        Sub1 = 0,
        Sub2 = 1,
        Sub3 = 2,
        NA = 3
    }

    public enum Security_Category
    {
        //discount
        NIGTB=0,
        FGN_Bonds=1,
        Euro_Bonds=2,
        FGN_Euro_Bonds=3,
        Corporate_Euro_Bond=4,
        Corporate_Bond=5,
        State_Bond=6,
        Other_Bond=7,       
        Prommisory_Bond=8,
        //discount
        NGOMOB=9,
        //discount
        NIGPN=10,
        //discount
        CP=11,
        //discount
        NGSPEB=12
    }

    public enum AuditActivityType
    {
        DATA_ADDED = 0,
        DATA_CHANGED = 1,
        DATA_REMOVED = 2,
        DATA_VIEWED = 3,
        CREATE = 4,
        DRAFT = 5,
        MODIFY = 6,
        BOOK = 7,
        DEACTIVATE = 8,
        REACTIVATE = 9,
        APPROVE = 10,
        REJECT = 11,
        VIEW = 12,
        LIQUIDATE = 13,
        EOD = 14,
    }

    public enum SecurityPurchaseIntervals
    {
        Annually = 1,
        SemiAnnually = 2,
        Monthly = 3,
        Quaterly = 4,
        
    }

    public enum CouponProcessingStatus
    {
        Pending = 0,
        Processing = 1,
        Completed = 2,
        PartiallyProcessed = 3,
        Failed = 4,
        Cancelled = 5
    }

    public enum Status
    {
        Pending = 0,
        Completed = 1,
        Failed = 2,
        Processing = 3
    }

    public enum MaturityProcessingStatus
    {
        /// <summary>Not yet attempted by the Maturity Engine.</summary>
        Pending = 0,

        /// <summary>Maturity Engine has locked the position and is settling it.</summary>
        Processing = 1,

        /// <summary>Principal and coupon (if due) both fully received. Spec's "Matured".</summary>
        Completed = 2,

        /// <summary>Technical/GL posting error — retryable, distinct from issuer non-payment.</summary>
        Failed = 3,

        /// <summary>Partial principal received (Examples doc Scenario 6). Position remains active.</summary>
        PartiallySettled = 4,

        /// <summary>Coupon received, principal not (Examples doc Scenario 4).</summary>
        MaturedAwaitingRedemption = 5,

        /// <summary>Principal received, coupon not (Examples doc Scenario 5).</summary>
        CouponSettlementPending = 6,

        /// <summary>Nothing received from the issuer (Examples doc Scenario 7).</summary>
        MaturityDefaulted = 7
    }

    public enum ActivityStatus
    {
        Initiated = 0,
        Successful = 1,
        Failed = 2
    }

    public enum SettlementStatus
    {
        Settled = 0,
        UnSettled,
        Processing,
        Failed
    }



    /// <summary>
    /// Indicates the type of split for transactions that are decomposed
    /// Per Dome Doc: "Long + Sale (into short Position)" requires splitting
    /// </summary>
    public enum SplitType
    {
        None = 0,
        LongPortion = 1,
        ShortPortion = 2
    }

    /// <summary>
    /// Tracks the outcome of the EOD Valuation Engine for each eligible holding.
    /// Written to SecurityBooking.ValuationStatus after each run.
    /// </summary>
    /// <summary>
    /// The ordered EOD engine chain. Each stage is expected to run after the previous one.
    /// Settlement and EIR Recompute run inside a single job, so they share one stage.
    /// (Impairment is not modelled — no Impairment Engine exists in this codebase yet.)
    /// </summary>
    public enum EodStage
    {
        SettlementAndEir = 1,
        InterestEngine = 2,
        CouponPayment = 3,
        Valuation = 4,
        OciRecycling = 5,
        Maturity = 6,
        SnapshotFreeze = 7
    }

    /// <summary>
    /// Terminal state of one EOD stage for one business date, recorded in EodStageCompletion.
    /// The dependency gate treats Completed, CompletedWithErrors and NoRecord as "ran to
    /// conclusion" (a successor may proceed); InProgress, Failed and BlockedByDependency mean
    /// the stage did not finish and block any dependent successor.
    /// </summary>
    public enum EodStageStatus
    {
        InProgress = 1,
        Completed = 2,            // ran to conclusion, zero failures
        CompletedWithErrors = 3,  // ran, but some records failed or were left pending
        NoRecord = 4,             // ran, nothing eligible (a legitimately quiet day)
        Failed = 5,               // fatal error / aborted before conclusion
        BlockedByDependency = 6   // did not run — a required predecessor had not completed
    }
    public enum CouponPaymentScenario
    {
        Normal = 1,
        Partial = 2,
        Missed = 3
    }

    public enum CouponPaymentEodStatus
    {
        Settled = 1,
        PartiallySettled = 2,
        Defaulted = 3,
        Skipped = 4,
        Failed = 5
    }
    public enum OciRecyclingType
    {
        Gain = 1,
        Loss = 2,
        ZeroReserve = 3,
        ExhaustedPosition = 4
    }

    public enum OciRecyclingStatus
    {
        Processed = 1,
        Skipped = 2,
        Failed = 3
    }
    public enum ValuationStatus
    {
        /// <summary>Holding has not yet been attempted for this business date.</summary>
        Pending = 0,

        /// <summary>Holding was successfully valued and GL entries posted.</summary>
        Valued = 1,

        /// <summary>
        /// No approved market price exists for this instrument on the business date,
        /// or the price failed the > 0 / ReadyForEodProcessing validation.
        /// </summary>
        Failed_Missing_Price = 2,

        /// <summary>
        /// Holding failed an eligibility check — inactive instrument, matured instrument,
        /// FVOCI short detected, product not found, or GL mapping not found.
        /// </summary>
        Failed_Validation = 3,

        /// <summary>
        /// Holding was intentionally bypassed — already valued today (idempotency)
        /// or explicitly excluded by a filter rule.
        /// </summary>
        Skipped = 4,

        /// <summary>
        /// Holding passed all eligibility and price checks but failed during execution —
        /// e.g. GL journal posting returned an error, an unexpected exception was thrown,
        /// or the holding state could not be persisted.
        /// Distinct from Failed_Missing_Price and Failed_Validation so retry logic
        /// and audit queries can filter by the correct failure category.
        /// </summary>
        Failed = 5
    }
    // ── Snapshot & Freeze Engine (PRD §25) ─────────────────────────────────────

    public enum SnapshotStatus
    {
        Pending = 0,
        InProgress = 1,
        Completed = 2,
        Failed = 3,
        Superseded = 4
    }

    public enum FreezeStatus
    {
        NotFrozen = 0,
        Frozen = 1,
        Reopened = 2,
        Refrozen = 3
    }

    public enum BusinessDateStatus
    {
        Open = 0,
        EodInProgress = 1,
        PendingFreeze = 2,
        Frozen = 3,
        Reopened = 4,
        Closed = 5
    }

    /// <summary>Position-level final EOD status captured by the Snapshot (PRD §9.9).</summary>
    public enum FinalPositionStatus
    {
        Active = 0,
        Sold = 1,
        PartiallySold = 2,
        Matured = 3,
        Defaulted = 4,
        Suspended = 5,
        Closed = 6
    }
}
