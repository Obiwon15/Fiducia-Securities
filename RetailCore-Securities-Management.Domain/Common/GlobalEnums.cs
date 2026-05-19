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
        Active = 2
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
        NA = 5,

        // Customer Trade GL Mapping
        CustomerTrade = 6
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
        Failed = 4
    }

    public enum Status
    {
        Pending = 0,
        Completed = 1,
        Failed = 2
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
}
