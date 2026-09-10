-- ============================================================================
-- Baseline schema bootstrap
-- ============================================================================
--
-- WHY THIS FILE EXISTS
--
-- The migration chain cannot build a database from scratch. The first
-- migration (20251208104518_InitialMigration) has an EMPTY Up() body, yet its
-- model snapshot declares 29 entities as already existing. Every later
-- migration therefore only ALTERs tables that nothing ever created. On an
-- empty database "dotnet ef database update" records InitialMigration as
-- applied, then fails on the next migration with:
--
--     42P01: relation "SecurityBookings" does not exist
--
-- Existing environments are unaffected because their schema predates this
-- migration history.
--
-- WHAT THIS FILE DOES
--
-- Creates the full current schema (45 tables) generated from the live
-- SecurityDbContext model, then marks all 45 migrations as applied so EF
-- considers the database up to date.
--
-- WHEN TO USE IT
--
-- ONLY on a brand-new, EMPTY database (local dev, CI, a disposable test
-- database). It is wrapped in a transaction and will abort if any table
-- already exists.
--
-- NEVER run it against an existing environment. Those databases already have
-- the schema; use "dotnet ef database update" there as usual.
--
--   createdb securities_dev
--   psql -d securities_dev -v ON_ERROR_STOP=1 -f 000_baseline_schema.sql
--
-- REGENERATING
--
-- After adding migrations, regenerate the schema section from the model:
--   see Scripts/README.md
--
-- ============================================================================

BEGIN;

-- Abort early if this is not an empty database.
DO $$
BEGIN
    IF EXISTS (
        SELECT 1 FROM information_schema.tables
        WHERE table_schema = 'public' AND table_name = 'SecurityBookings'
    ) THEN
        RAISE EXCEPTION
            'Refusing to run: "SecurityBookings" already exists. This script is for EMPTY databases only; use "dotnet ef database update" on an existing environment.';
    END IF;
END $$;

-- ---------------------------------------------------------------------------
-- Schema (generated from SecurityDbContext model)
-- ---------------------------------------------------------------------------

CREATE TABLE "BusinessDateFreezes" (
    "Id" uuid NOT NULL,
    "RunId" uuid NOT NULL,
    "BatchId" text,
    "BusinessDate" date NOT NULL,
    "SnapshotVersion" integer NOT NULL,
    "SnapshotStatus" integer NOT NULL,
    "FreezeStatus" integer NOT NULL,
    "BusinessDateStatus" integer NOT NULL,
    "EirRecomputeCompleted" boolean NOT NULL,
    "InterestEngineCompleted" boolean NOT NULL,
    "CouponPaymentCompletedOrSkipped" boolean NOT NULL,
    "ValuationCompletedOrNotApplicable" boolean NOT NULL,
    "OciRecyclingCompletedOrNotApplicable" boolean NOT NULL,
    "ImpairmentCompletedOrNotApplicable" boolean NOT NULL,
    "MaturityCompletedOrSkipped" boolean NOT NULL,
    "BlockingExceptions" text,
    "NonBlockingExceptions" text,
    "AccountingEntriesBalanced" boolean NOT NULL,
    "PositionToPortfolioReconciled" boolean NOT NULL,
    "PositionToSubPortfolioReconciled" boolean NOT NULL,
    "ReconciliationDetails" text,
    "PositionSnapshotCount" integer NOT NULL,
    "PortfolioSnapshotCount" integer NOT NULL,
    "SubPortfolioSnapshotCount" integer NOT NULL,
    "GlSnapshotCount" integer NOT NULL,
    "FrozenAt" timestamp with time zone,
    "FrozenBy" text,
    "FailureReason" text,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_BusinessDateFreezes" PRIMARY KEY ("Id")
);


CREATE TABLE "CouponAccrualAndAmortizationEods" (
    "Id" uuid NOT NULL,
    "SecurityBookingId" uuid NOT NULL,
    "AccrualDate" date NOT NULL,
    "OpeningBookValue" numeric NOT NULL,
    "DailyCouponAccrual" numeric NOT NULL,
    "DailyEirInterest" numeric NOT NULL,
    "DailyAmortization" numeric NOT NULL,
    "ClosingBookValue" numeric NOT NULL,
    "Currency" text,
    "CouponAccrualJournalRequest" text,
    "CouponAccrualJournalResponse" text,
    "AmortizationJournalPosted" boolean NOT NULL,
    "AmortizationJournalRequest" text,
    "AmortizationJournalResponse" text,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_CouponAccrualAndAmortizationEods" PRIMARY KEY ("Id")
);


CREATE TABLE "CouponPaymentEodRecords" (
    "Id" uuid NOT NULL,
    "RunId" uuid NOT NULL,
    "BatchId" text,
    "ProcessingDate" date NOT NULL,
    "ProcessingTimestamp" timestamp with time zone NOT NULL,
    "CouponScheduleId" uuid NOT NULL,
    "BookingId" uuid NOT NULL,
    "InstrumentName" text,
    "ISIN" text,
    "SecurityCode" text,
    "Currency" text,
    "Portfolio" integer NOT NULL,
    "SubPortfolioId" uuid,
    "CouponDate" date NOT NULL,
    "CouponDue" numeric NOT NULL,
    "CouponReceived" numeric NOT NULL,
    "OutstandingCoupon" numeric NOT NULL,
    "SettlementAccount" text,
    "CouponReceivableAccount" text,
    "PaymentScenario" integer NOT NULL,
    "PaymentStatus" integer NOT NULL,
    "JournalReference" text,
    "JournalPayload" text,
    "JournalResponse" text,
    "ErrorMessage" text,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_CouponPaymentEodRecords" PRIMARY KEY ("Id")
);


CREATE TABLE "CouponPayments" (
    "Id" uuid NOT NULL,
    "SecurityCode" text,
    "PaymentDate" date NOT NULL,
    "FaceValueHeld" numeric NOT NULL,
    "CouponRate" numeric NOT NULL,
    "CouponAmount" numeric NOT NULL,
    "TransactionReference" text,
    "ProcessingDateTime" timestamp with time zone NOT NULL,
    "HolderType" integer NOT NULL,
    "Currency" text,
    "IsProcessed" boolean NOT NULL,
    "ProcessingStatus" text,
    "ErrorMessage" text,
    "PortfolioType" integer NOT NULL,
    "ProcessedBy" text,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_CouponPayments" PRIMARY KEY ("Id")
);


CREATE TABLE "CustomerCouponRequests" (
    "Id" uuid NOT NULL,
    "InitiatorId" uuid NOT NULL,
    "InitiatorName" text,
    "RequestStatus" integer NOT NULL,
    "MetaInfo" text,
    "LastComment" text,
    "Reason" text,
    "SecurityBookingId" uuid,
    "Request" text,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_CustomerCouponRequests" PRIMARY KEY ("Id")
);


CREATE TABLE "CustomerMaturityRequests" (
    "Id" uuid NOT NULL,
    "InitiatorId" uuid NOT NULL,
    "InitiatorName" text,
    "RequestStatus" integer NOT NULL,
    "MetaInfo" text,
    "LastComment" text,
    "Reason" text,
    "SecurityBookingId" uuid,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_CustomerMaturityRequests" PRIMARY KEY ("Id")
);


CREATE TABLE "CustomerPortfolioRequests" (
    "Id" uuid NOT NULL,
    "CustomerName" text,
    "CustomerId" text,
    "Request" text,
    "RequestType" integer NOT NULL,
    "InitiatorId" uuid NOT NULL,
    "InitiatorName" text,
    "ReviewerName" text,
    "RequestStatus" integer NOT NULL,
    "MetaInfo" text,
    "LastComment" text,
    "CustomerPortfolioId" uuid,
    "RecentlyUpdated" boolean NOT NULL,
    "RecentlyUpdatedMeta" text,
    "Reason" text,
    "RequestId" uuid NOT NULL,
    "AccountId" text,
    "CustomerNumber" text,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_CustomerPortfolioRequests" PRIMARY KEY ("Id")
);


CREATE TABLE "CustomerPortfolios" (
    "Id" uuid NOT NULL,
    "FirstName" text,
    "LastName" text,
    "OtherName" text,
    "CustomerId" text,
    "CustomerType" text,
    "CustomerBVN" text,
    "PhoneNumber" text,
    "KYCStatus" text,
    "Signature" text,
    "CurrentBalance" text,
    "AccountName" text,
    "AccountNumber" text,
    "Status" text,
    "RequestId" uuid NOT NULL,
    "AccountId" text,
    "SubName" text,
    "SubDescription" text,
    "Currency" text,
    "Amount" numeric NOT NULL,
    "IsSubAccount" boolean NOT NULL,
    "SubAccountId" uuid NOT NULL,
    "PortfolioCode" text,
    "CustomerNumber" text,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_CustomerPortfolios" PRIMARY KEY ("Id")
);


CREATE TABLE "CustomerSecuritiesHoldings" (
    "Id" uuid NOT NULL,
    "CustomerId" text,
    "InstrumentId" uuid NOT NULL,
    "SecurityCategory" integer NOT NULL,
    "FaceValue" numeric NOT NULL,
    "AcquisitionCost" numeric NOT NULL,
    "TradeAccruedInterest" numeric NOT NULL,
    "HoldingStartDate" timestamp with time zone NOT NULL,
    "LastAccrualCutoffDate" timestamp with time zone NOT NULL,
    "IsAccrualBearing" boolean NOT NULL,
    "IsCorporateActionEligible" boolean NOT NULL,
    "Status" integer NOT NULL,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_CustomerSecuritiesHoldings" PRIMARY KEY ("Id")
);


CREATE TABLE "CustomerTradeGLMappingRequests" (
    "Id" uuid NOT NULL,
    "Request" text,
    "RequestType" integer NOT NULL,
    "InitiatorId" uuid NOT NULL,
    "InitiatorName" text,
    "RequestStatus" integer NOT NULL,
    "MetaInfo" text,
    "LastComment" text,
    "Reason" text,
    "CustomerTradeGLMappingId" uuid,
    "RecentlyUpdated" boolean NOT NULL,
    "RecentlyUpdatedMeta" text,
    "SecurityCategory" integer NOT NULL,
    "CustomerSecuritiesAssetAccount" text,
    "CustomerSecuritiesAssetAccountName" text,
    "CustomerAccruedInterestAccount" text,
    "CustomerAccruedInterestAccountName" text,
    "CustomerSettlementControlAccount" text,
    "CustomerSettlementControlAccountName" text,
    "PendingSettlementAccount" text,
    "PendingSettlementAccountName" text,
    "FailedSettlementAccount" text,
    "FailedSettlementAccountName" text,
    "SuspenseAccount" text,
    "SuspenseAccountName" text,
    "ReversalAccount" text,
    "ReversalAccountName" text,
    "TradeReceivableAccount" text,
    "TradeReceivableAccountName" text,
    "TradePayableAccount" text,
    "TradePayableAccountName" text,
    "ExternalSettlementAccount" text,
    "ExternalSettlementAccountName" text,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_CustomerTradeGLMappingRequests" PRIMARY KEY ("Id")
);


CREATE TABLE "CustomerTradeGLMappings" (
    "Id" uuid NOT NULL,
    "SecurityCategory" integer NOT NULL,
    "CustomerSecuritiesAssetAccount" text,
    "CustomerSecuritiesAssetAccountName" text,
    "CustomerAccruedInterestAccount" text,
    "CustomerAccruedInterestAccountName" text,
    "CustomerSettlementControlAccount" text,
    "CustomerSettlementControlAccountName" text,
    "PendingSettlementAccount" text,
    "PendingSettlementAccountName" text,
    "FailedSettlementAccount" text,
    "FailedSettlementAccountName" text,
    "SuspenseAccount" text,
    "SuspenseAccountName" text,
    "ReversalAccount" text,
    "ReversalAccountName" text,
    "TradeReceivableAccount" text,
    "TradeReceivableAccountName" text,
    "TradePayableAccount" text,
    "TradePayableAccountName" text,
    "ExternalSettlementAccount" text,
    "ExternalSettlementAccountName" text,
    "State" integer NOT NULL,
    "RecentlyUpdated" boolean NOT NULL,
    "RecentlyUpdatedMeta" text,
    "CustomerTradeGLMappingRequestId" uuid NOT NULL,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_CustomerTradeGLMappings" PRIMARY KEY ("Id")
);


CREATE TABLE "EirRecomputeAuditLogs" (
    "Id" uuid NOT NULL,
    "BookingId" uuid NOT NULL,
    "Portfolio" integer NOT NULL,
    "SubPortfolioId" uuid,
    "InstrumentCode" text,
    "PreviousEIR" numeric NOT NULL,
    "NewEIR" numeric NOT NULL,
    "BookValueUsed" numeric NOT NULL,
    "FaceValueUsed" numeric NOT NULL,
    "RemainingTenorDays" integer NOT NULL,
    "ToleranceUsed" numeric NOT NULL,
    "IterationsCount" integer NOT NULL,
    "Status" integer NOT NULL,
    "FailureReason" text,
    "BatchId" text,
    "Timestamp" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_EirRecomputeAuditLogs" PRIMARY KEY ("Id")
);


CREATE TABLE "EodStageCompletions" (
    "Id" uuid NOT NULL,
    "RunId" uuid NOT NULL,
    "BatchId" text,
    "BusinessDate" date NOT NULL,
    "Stage" integer NOT NULL,
    "Status" integer NOT NULL,
    "TotalEligible" integer NOT NULL,
    "TotalProcessed" integer NOT NULL,
    "TotalSkipped" integer NOT NULL,
    "TotalFailed" integer NOT NULL,
    "TotalPending" integer NOT NULL,
    "StartedAt" timestamp with time zone NOT NULL,
    "CompletedAt" timestamp with time zone,
    "FailureReason" text,
    "Details" text,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_EodStageCompletions" PRIMARY KEY ("Id")
);


CREATE TABLE "GlAccountSnapshots" (
    "Id" uuid NOT NULL,
    "RunId" uuid NOT NULL,
    "BatchId" text,
    "BusinessDate" date NOT NULL,
    "SnapshotVersion" integer NOT NULL,
    "GlAccountNumber" text,
    "GlAccountLabel" text,
    "TotalDebitsToday" numeric NOT NULL,
    "TotalCreditsToday" numeric NOT NULL,
    "PostingCount" integer NOT NULL,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_GlAccountSnapshots" PRIMARY KEY ("Id")
);


CREATE TABLE "InterestAccruals" (
    "Id" uuid NOT NULL,
    "SecurityBookingId" uuid NOT NULL,
    "SecurityCode" text,
    "AccrualDate" date NOT NULL,
    "DailyAccrualAmount" numeric NOT NULL,
    "CumulativeAccruedInterest" numeric NOT NULL,
    "FaceValue" numeric NOT NULL,
    "CouponRate" numeric,
    "NextCouponDate" date NOT NULL,
    "MaturityDate" date NOT NULL,
    "Portfolio" text,
    "TransactionReference" text,
    "DayCountBasis" integer NOT NULL,
    "Currency" text,
    "PortfolioTypeCategory" integer NOT NULL,
    "IsActive" boolean NOT NULL,
    "ProcessingJobId" uuid NOT NULL,
    "ProcessingDate" date NOT NULL,
    "NextBusinessDay" date,
    "DaysAccrued" integer NOT NULL,
    "IsHolidayPeriod" boolean NOT NULL,
    "JournalPostingStatus" text,
    "BookingType" integer NOT NULL,
    "Position" numeric NOT NULL,
    "JournalPostingError" text,
    "Status" integer NOT NULL,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_InterestAccruals" PRIMARY KEY ("Id")
);


CREATE TABLE "MarketDataSnapshots" (
    "Id" uuid NOT NULL,
    "InstrumentId" uuid NOT NULL,
    "InstrumentName" text,
    "EffectiveDate" date NOT NULL,
    "BatchId" uuid,
    "LatestPrice" numeric,
    "Yield" numeric,
    "CreatedAt" timestamp with time zone NOT NULL,
    "ReadyForEodProcessing" boolean NOT NULL,
    "Status" text,
    "IsValidated" boolean NOT NULL,
    CONSTRAINT "PK_MarketDataSnapshots" PRIMARY KEY ("Id")
);


CREATE TABLE "MarkToMarketInstruments" (
    "Id" uuid NOT NULL,
    "MarkToMarketRequestId" uuid NOT NULL,
    "InstrumentName" text,
    "RevaluationDate" date NOT NULL,
    "PreviousPrice" numeric,
    "NewPrice" numeric,
    "ClosingRate" numeric,
    "PreviousYield" numeric,
    "NewYield" numeric,
    "PreviousRate" numeric,
    "NewRate" numeric,
    "MtmAdjustmentAmount" numeric NOT NULL,
    "GainOrLossAmount" numeric,
    "ProductType" integer NOT NULL,
    "IsActive" boolean NOT NULL,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_MarkToMarketInstruments" PRIMARY KEY ("Id")
);


CREATE TABLE "MarkToMarketRequests" (
    "Id" uuid NOT NULL,
    "Request" text,
    "RequestType" integer NOT NULL,
    "InitiatorId" uuid NOT NULL,
    "InitiatorName" text,
    "ReviewerName" text,
    "RequestStatus" integer NOT NULL,
    "MetaInfo" text,
    "LastComment" text,
    "RecentlyUpdated" boolean NOT NULL,
    "RecentlyUpdatedMeta" text,
    "Reason" text,
    "RequestId" uuid NOT NULL,
    "BatchId" uuid,
    "InstrumentsCount" integer NOT NULL,
    "Comment" text,
    "ProductType" integer NOT NULL,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_MarkToMarketRequests" PRIMARY KEY ("Id")
);


CREATE TABLE "OciRecyclingRecords" (
    "Id" uuid NOT NULL,
    "RunId" uuid NOT NULL,
    "ProcessingDate" date NOT NULL,
    "BookingId" uuid NOT NULL,
    "SellTransactionId" uuid NOT NULL,
    "InstrumentName" text,
    "SecurityCode" text,
    "Currency" text,
    "OpeningFaceValue" numeric NOT NULL,
    "FaceValueSold" numeric NOT NULL,
    "RecyclingRatio" numeric NOT NULL,
    "OpeningOciReserve" numeric NOT NULL,
    "OciRecycledAmount" numeric NOT NULL,
    "RemainingOciReserve" numeric NOT NULL,
    "RecyclingType" integer NOT NULL,
    "ReserveGlAccount" text,
    "PorLGlAccount" text,
    "JournalReference" text,
    "JournalPayload" text,
    "JournalResponse" text,
    "RecyclingStatus" integer NOT NULL,
    "ErrorMessage" text,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_OciRecyclingRecords" PRIMARY KEY ("Id")
);


CREATE TABLE "PledgeInstruments" (
    "Id" uuid NOT NULL,
    "SecurityBookingId" uuid NOT NULL,
    "RequestId" uuid NOT NULL,
    "SecurityName" text,
    "SecurityCode" text,
    "BookingType" integer NOT NULL,
    "ProductId" uuid NOT NULL,
    "Portfolio_Type_Category" integer NOT NULL,
    "Portfolio_Type_Sub_Category" integer NOT NULL,
    "CounterPartyId" text,
    "CounterPartyName" text,
    "CustomerPortfolioId" uuid,
    "SubAccountId" uuid,
    "FaceValue" numeric NOT NULL,
    "Narration" text,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_PledgeInstruments" PRIMARY KEY ("Id")
);


CREATE TABLE "PortfolioCategories" (
    "Id" uuid NOT NULL,
    "Category" integer NOT NULL,
    "Sub_Category" integer NOT NULL,
    "FaceValueAccount" text,
    "FaceValueAccountName" text,
    "CouponRecievableAccount" text,
    "CouponRecievableAccountName" text,
    "Discount_PremiumAccount" text,
    "Discount_PremiumAccountName" text,
    "PorLAccount" text,
    "PorLAccountName" text,
    "NewInvestmentAccount" text,
    "NewInvestmentAccountName" text,
    "Mtm_Adjustment_Account" text,
    "Mtm_Adjustment_AccountName" text,
    "CBN_NostroAccount" text,
    "CBN_NostroAccountName" text,
    "ReserveAccount" text,
    "ReserveAccountName" text,
    "InterestBearingNetSettlementAccount" text,
    "InterestBearingNetSettlementAccountName" text,
    "DiscountNetSettlementAccount" text,
    "DiscountNetSettlementAccountName" text,
    "InterestBearingConsiderationAccount" text,
    "InterestBearingConsiderationAccountName" text,
    "DiscountConsiderationAccount" text,
    "DiscountConsiderationAccountName" text,
    "PortfolioRequestId" uuid NOT NULL,
    "State" integer NOT NULL,
    "RecentlyUpdated" boolean NOT NULL,
    "RecentlyUpdatedMeta" text,
    "ShortSaleHoldingAccount" text,
    "ShortSaleHoldingAccountName" text,
    "InterestExpenseAccount" text,
    "InterestExpenseAccountName" text,
    "AccruedInterestPayableAccount" text,
    "AccruedInterestPayableAccountName" text,
    "PremiumAccount" text,
    "PremiumAccountName" text,
    "InterestIncomeAccount" text,
    "InterestIncomeAccountName" text,
    "TbillsHFTAlc" text,
    "TradingSecuritiesLiabilityAccount" text,
    "TradingSecuritiesLiabilityAccountName" text,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_PortfolioCategories" PRIMARY KEY ("Id")
);


CREATE TABLE "PortfolioCategoryRequests" (
    "Id" uuid NOT NULL,
    "Request" text,
    "RequestType" integer NOT NULL,
    "InitiatorId" uuid NOT NULL,
    "InitiatorName" text,
    "RequestStatus" integer NOT NULL,
    "MetaInfo" text,
    "LastComment" text,
    "PortfolioCategoryId" uuid,
    "RecentlyUpdated" boolean NOT NULL,
    "RecentlyUpdatedMeta" text,
    "Reason" text,
    "Portfolio_Type_Category" integer NOT NULL,
    "InterestBearingNetSettlementAccount" text,
    "InterestBearingNetSettlementAccountName" text,
    "DiscountNetSettlementAccount" text,
    "DiscountNetSettlementAccountName" text,
    "InterestBearingConsiderationAccount" text,
    "InterestBearingConsiderationAccountName" text,
    "DiscountConsiderationAccount" text,
    "DiscountConsiderationAccountName" text,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_PortfolioCategoryRequests" PRIMARY KEY ("Id")
);


CREATE TABLE "PortfolioSnapshots" (
    "Id" uuid NOT NULL,
    "RunId" uuid NOT NULL,
    "BatchId" text,
    "BusinessDate" date NOT NULL,
    "SnapshotVersion" integer NOT NULL,
    "Portfolio" integer NOT NULL,
    "Currency" text,
    "OpeningFaceValue" numeric NOT NULL,
    "ClosingFaceValue" numeric NOT NULL,
    "OpeningBookValue" numeric NOT NULL,
    "ClosingBookValue" numeric NOT NULL,
    "OpeningMarketValue" numeric NOT NULL,
    "ClosingMarketValue" numeric NOT NULL,
    "TotalAccruedCoupon" numeric NOT NULL,
    "TotalCouponReceivable" numeric NOT NULL,
    "TotalCouponReceivedToday" numeric NOT NULL,
    "TotalEirInterest" numeric NOT NULL,
    "TotalPremiumAmortized" numeric NOT NULL,
    "TotalFairValueGainLoss" numeric NOT NULL,
    "TotalOciBalance" numeric NOT NULL,
    "TotalEclBalance" numeric NOT NULL,
    "TotalPositions" integer NOT NULL,
    "WeightedAverageEIR" numeric NOT NULL,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_PortfolioSnapshots" PRIMARY KEY ("Id")
);


CREATE TABLE "PositionSnapshots" (
    "Id" uuid NOT NULL,
    "RunId" uuid NOT NULL,
    "BatchId" text,
    "BusinessDate" date NOT NULL,
    "SnapshotVersion" integer NOT NULL,
    "SecurityBookingId" uuid NOT NULL,
    "ProductId" uuid NOT NULL,
    "ISIN" text,
    "InstrumentName" text,
    "InstrumentType" integer NOT NULL,
    "Issuer" text,
    "Portfolio" integer NOT NULL,
    "SubPortfolioId" uuid,
    "Currency" text,
    "BranchOrBookingEntity" text,
    "CustomerId" text,
    "DealerOrTradeReference" text,
    "OpeningFaceValue" numeric NOT NULL,
    "PurchasesDuringDay" numeric NOT NULL,
    "SalesDuringDay" numeric NOT NULL,
    "MaturedAmountDuringDay" numeric NOT NULL,
    "ClosingFaceValue" numeric NOT NULL,
    "OpeningBookValue" numeric NOT NULL,
    "ClosingBookValue" numeric NOT NULL,
    "MarketValue" numeric NOT NULL,
    "CarryingAmount" numeric NOT NULL,
    "CleanPrice" numeric NOT NULL,
    "DirtyPrice" numeric NOT NULL,
    "MarketPriceUsed" numeric NOT NULL,
    "OpeningAccruedCoupon" numeric NOT NULL,
    "DailyCouponAccrued" numeric NOT NULL,
    "CouponReceivedDuringDay" numeric NOT NULL,
    "ClosingAccruedCoupon" numeric NOT NULL,
    "CouponReceivable" numeric NOT NULL,
    "LastCouponDate" date,
    "NextCouponDate" date,
    "CouponRate" numeric NOT NULL,
    "CouponFrequency" integer,
    "DayCountBasis" integer NOT NULL,
    "OpeningEIR" numeric NOT NULL,
    "ClosingEIR" numeric NOT NULL,
    "WeightedAverageEIRApplied" numeric NOT NULL,
    "EIRInterestForDay" numeric NOT NULL,
    "PremiumOpeningBalance" numeric NOT NULL,
    "PremiumAmortizedForDay" numeric NOT NULL,
    "PremiumClosingBalance" numeric NOT NULL,
    "AmortizedCost" numeric NOT NULL,
    "EffectiveInterestIncome" numeric NOT NULL,
    "OpeningMarketValue" numeric NOT NULL,
    "ClosingMarketValue" numeric NOT NULL,
    "MarketPriceDate" date,
    "FairValueGainLossForDay" numeric NOT NULL,
    "CumulativeUnrealizedGainLoss" numeric NOT NULL,
    "ValuationBatchId" uuid,
    "OpeningOciReserve" numeric NOT NULL,
    "OciMovementForDay" numeric NOT NULL,
    "OciRecycledDuringDay" numeric NOT NULL,
    "ClosingOciReserve" numeric NOT NULL,
    "OciBatchId" text,
    "IsImpairmentApplicable" boolean NOT NULL,
    "OpeningEclBalance" numeric NOT NULL,
    "EclChargeForDay" numeric NOT NULL,
    "EclReversalForDay" numeric NOT NULL,
    "ClosingEclBalance" numeric NOT NULL,
    "Ifrs9Stage" text,
    "ProbabilityOfDefault" numeric,
    "LossGivenDefault" numeric,
    "ExposureAtDefault" numeric,
    "ImpairmentBatchId" text,
    "MaturityDate" date NOT NULL,
    "MaturedToday" boolean NOT NULL,
    "PrincipalRedeemedToday" numeric NOT NULL,
    "CouponReceivedAtMaturity" numeric NOT NULL,
    "MaturityStatus" integer NOT NULL,
    "MaturityBatchId" uuid,
    "FinalPositionStatus" integer NOT NULL,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_PositionSnapshots" PRIMARY KEY ("Id")
);


CREATE TABLE "ProductRequests" (
    "Id" uuid NOT NULL,
    "Request" text,
    "RequestType" integer NOT NULL,
    "InitiatorId" uuid NOT NULL,
    "InitiatorName" text,
    "RequestStatus" integer NOT NULL,
    "MetaInfo" text,
    "LastComment" text,
    "ProductId" uuid,
    "RecentUpdated" boolean NOT NULL,
    "RecentlyUpdatedMeta" text,
    "Reason" text,
    "ProductType" integer,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_ProductRequests" PRIMARY KEY ("Id")
);


CREATE TABLE "Products" (
    "Id" uuid NOT NULL,
    "Issuer" text,
    "ProductName" text,
    "InstrumentName" text,
    "InterestBearingInstrumentType" integer,
    "ISIN" text,
    "BloombergRefNo" text,
    "Description" text,
    "Currency" text,
    "IssueDate" date NOT NULL,
    "MaturityDate" date NOT NULL,
    "FirstSettlementDate" date NOT NULL,
    "CouponRate" numeric,
    "CouponFrequency" integer,
    "LastCouponDate" date,
    "NextCouponDate" date,
    "WithouholdingTax" numeric,
    "ProductType" integer NOT NULL,
    "State" integer NOT NULL,
    "ProductRequestId" uuid,
    "RecentlyUpdated" boolean NOT NULL,
    "RecentlyUpdatedMeta" text,
    "CountBasis" integer NOT NULL,
    "SecurityName" text,
    "SecurityCode" text,
    "SecAndFmdqCharge" uuid NOT NULL,
    "Commsission" uuid NOT NULL,
    "FmdqCharge" uuid,
    "CustodyCharge" uuid,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_Products" PRIMARY KEY ("Id")
);


CREATE TABLE "SecurityAmortization" (
    "Id" uuid NOT NULL,
    "SecurityName" text,
    "SecurityCode" text,
    "InitialFaceValue" numeric NOT NULL,
    "FaceValue" numeric NOT NULL,
    "InitialPrice" numeric NOT NULL,
    "PurchasePriceOrInitailCarryingValue" numeric NOT NULL,
    "InitialPremiumOrDiscountAmount" numeric NOT NULL,
    "PremiumOrDiscountAmount" numeric NOT NULL,
    "CouponRate" numeric NOT NULL,
    "CouponFrequency" integer NOT NULL,
    "Currency" text,
    "ValueDate" timestamp with time zone NOT NULL,
    "MaturityDate" timestamp with time zone NOT NULL,
    "FirstSettlementDate" timestamp with time zone NOT NULL,
    "LastAmortizationDate" timestamp with time zone NOT NULL,
    "CurrentCarryingValue" numeric NOT NULL,
    "Portfolio_Type_Category" integer NOT NULL,
    "CreatedAt" timestamp with time zone NOT NULL,
    "PremiumAccount" text,
    "DiscountPremiumAccount" text,
    "InterestIncomeAccount" text,
    "PorLAccount" text,
    CONSTRAINT "PK_SecurityAmortization" PRIMARY KEY ("Id")
);


CREATE TABLE "SecurityAmortizationProcessing" (
    "Id" uuid NOT NULL,
    "SecurityName" text,
    "Consideration" numeric NOT NULL,
    "FaceValue" numeric NOT NULL,
    "PurchasePrice" numeric NOT NULL,
    "Price" numeric NOT NULL,
    "DailyAmortizationAmount" numeric NOT NULL,
    "CouponRate" numeric NOT NULL,
    "TotalDiscount" numeric NOT NULL,
    "Request" text,
    "Response" text,
    "Message" text,
    "MaturityDate" timestamp with time zone NOT NULL,
    "PurchaseDate" timestamp with time zone NOT NULL,
    "LastAmortizationDate" timestamp with time zone NOT NULL,
    "CreatedAt" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_SecurityAmortizationProcessing" PRIMARY KEY ("Id")
);


CREATE TABLE "SecurityBookingActivityLogs" (
    "Id" uuid NOT NULL,
    "SecurityBookingId" uuid,
    "SecurityBookingRequestId" uuid,
    "Description" text,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_SecurityBookingActivityLogs" PRIMARY KEY ("Id")
);


CREATE TABLE "SecurityBookingRequests" (
    "Id" uuid NOT NULL,
    "Request" text,
    "RequestType" integer NOT NULL,
    "InitiatorId" uuid NOT NULL,
    "InitiatorName" text,
    "RequestStatus" integer NOT NULL,
    "MetaInfo" text,
    "LastComment" text,
    "SecurityBookingNumber" text,
    "RecentlyUpdated" boolean NOT NULL,
    "RecentlyUpdatedMeta" text,
    "Reason" text,
    "SecurityBookingId" uuid,
    "BookingTransactionType" integer NOT NULL,
    "JournalPostingReference" text,
    "BuyConsideration" numeric,
    "SellConsideration" numeric,
    "BuyCounterParty" text,
    "SellCounterParty" text,
    "BuyPrice" numeric,
    "SellPrice" numeric,
    "BuyYield" numeric,
    "SellYield" numeric,
    "NetSettlement" numeric,
    "BuyDiscountRate" numeric,
    "SellDiscountRate" numeric,
    "Commission" numeric,
    "SECAndFMDQCharges" numeric,
    "BulkUploadId" uuid,
    "BulkUploadSequence" integer,
    "BulkUploadTotalCount" integer,
    "Tenor" integer NOT NULL,
    "Rate" numeric NOT NULL,
    "HoldingPeriod" integer NOT NULL,
    "CustodyChargeRate" numeric,
    "CustodyChargeMetaInfo" text,
    "TakeCustodyCharge" boolean NOT NULL,
    "GroupIdentifier" text,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_SecurityBookingRequests" PRIMARY KEY ("Id")
);


CREATE TABLE "SecurityBookings" (
    "Id" uuid NOT NULL,
    "ProductId" uuid NOT NULL,
    "GroupIdentifier" text,
    "SecurityName" text,
    "SecurityCode" text,
    "BookingType" integer NOT NULL,
    "Portfolio_Type_Category" integer NOT NULL,
    "Portfolio_Type_Sub_Category" integer NOT NULL,
    "TradeDate" date NOT NULL,
    "ValueDate" date NOT NULL,
    "Depository" text,
    "FaceValue" numeric NOT NULL,
    "Price" numeric NOT NULL,
    "Narration" text,
    "Consideration" numeric NOT NULL,
    "RedemptionApprovalStatus" integer NOT NULL,
    "Tenor" integer NOT NULL,
    "Rate" numeric NOT NULL,
    "HoldingPeriod" integer NOT NULL,
    "CustomerPortfolioId" uuid,
    "SubAccountId" uuid,
    "SubPortfolioId" uuid,
    "CounterPartyId" text,
    "CounterPartyName" text,
    "BuyConsideration" numeric,
    "SellConsideration" numeric,
    "BuyCounterParty" text,
    "SellCounterParty" text,
    "BuyPrice" numeric,
    "SellPrice" numeric,
    "BuyYield" numeric,
    "SellYield" numeric,
    "NetSettlement" numeric,
    "BuyDiscountRate" numeric,
    "SellDiscountRate" numeric,
    "Position" numeric NOT NULL,
    "DirtyPrice" numeric(18,4) NOT NULL,
    "AccruedInterest" numeric(18,4) NOT NULL,
    "Yield" numeric(18,4) NOT NULL,
    "FMDQCharge" numeric,
    "CustodyFee" numeric,
    "WithHoldingTax" numeric,
    "BookingTransactionType" integer NOT NULL,
    "RecentlyUpdated" boolean NOT NULL,
    "RecentlyUpdatedMeta" text,
    "ProductType" integer NOT NULL,
    "SecurityBookingRequestId" uuid,
    "Issuer" text,
    "Discount_Premium" numeric NOT NULL,
    "MaturityDate" date NOT NULL,
    "RedemptionAmount" numeric NOT NULL,
    "Mtm_Adjustment_Amount" numeric NOT NULL,
    "DiscountRate" numeric,
    "DiscountValue" numeric,
    "Commission" numeric,
    "Currency" text,
    "CustodyChargeRate" numeric,
    "CustodyChargeMetaInfo" text,
    "TakeCustodyCharge" boolean NOT NULL,
    "SecAndFMDQCharge" numeric,
    "TransactionId" text,
    "SettlementStatus" integer NOT NULL,
    "SettleDate" date,
    "SettlementRemark" text,
    "IsSettlementFinalized" boolean NOT NULL,
    "BookValue" numeric NOT NULL,
    "WeightedAverage" numeric NOT NULL,
    "Premium" numeric NOT NULL,
    "Discount" numeric NOT NULL,
    "CouponRate" numeric NOT NULL,
    "SettledAccruedInterest" numeric NOT NULL,
    "UnsettledAccruedInterest" numeric NOT NULL,
    "SettledBookValue" numeric NOT NULL,
    "UnsettledBookValue" numeric NOT NULL,
    "SettledFaceValue" numeric NOT NULL,
    "UnsettledFaceValue" numeric NOT NULL,
    "SettledConsideration" numeric NOT NULL,
    "UnsettledConsideration" numeric NOT NULL,
    "SettledPremium" numeric NOT NULL,
    "SettledDiscount" numeric NOT NULL,
    "UnsettledPremium" numeric NOT NULL,
    "UnsettledDiscount" numeric NOT NULL,
    "CouponFrequency" integer NOT NULL,
    "PortfolioEIR" numeric NOT NULL,
    "EIR_Recompute_Flag" boolean NOT NULL,
    "EIR_Last_Recompute_Date" date,
    "FairValue" numeric NOT NULL,
    "UnrealisedGainLoss" numeric NOT NULL,
    "OciReserve" numeric NOT NULL,
    "ValuationDate" date,
    "ValuationStatus" integer NOT NULL,
    "MaturityProcessingStatus" integer NOT NULL,
    "ActualPrincipalReceived" numeric,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_SecurityBookings" PRIMARY KEY ("Id")
);


CREATE TABLE "SecurityMaturityEodJobs" (
    "Id" uuid NOT NULL,
    "ProductId" uuid NOT NULL,
    "SecurityBookingId" uuid NOT NULL,
    "InstrumentName" text,
    "SecurityName" text,
    "MaturityDate" date NOT NULL,
    "FaceValue" numeric NOT NULL,
    "CBN_NostroAccount" text,
    "FaceValueAccount" text,
    "NewInvestmentAccount" text,
    "CouponRecievableAccount" text,
    "Category" integer NOT NULL,
    "Currency" text,
    "JournalPayload" text,
    "JournalResponse" text,
    "TransactionReference" text,
    "IsSuccessful" boolean NOT NULL,
    "Remarks" text,
    "FailureReason" text,
    "RetryCount" integer NOT NULL,
    "IsFinalFailure" boolean NOT NULL,
    "EocRequestModel" text,
    "Status" integer NOT NULL,
    "ISIN" text,
    "SubPortfolioId" uuid,
    "BookValue" numeric NOT NULL,
    "PrincipalRedeemed" numeric NOT NULL,
    "SettlementDate" date NOT NULL,
    "MaturityProcessingStatus" integer NOT NULL,
    "CouponPaid" numeric NOT NULL,
    "ExpectedCoupon" numeric NOT NULL,
    "OutstandingCoupon" numeric NOT NULL,
    "OutstandingPrincipal" numeric NOT NULL,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_SecurityMaturityEodJobs" PRIMARY KEY ("Id")
);


CREATE TABLE "SecurityTransactions" (
    "Id" uuid NOT NULL,
    "SecurityBookingId" uuid NOT NULL,
    "SecurityBookingRequestId" uuid NOT NULL,
    "TradeDate" date NOT NULL,
    "ValueDate" date NOT NULL,
    "FaceValue" numeric NOT NULL,
    "Price" numeric NOT NULL,
    "Consideration" numeric NOT NULL,
    "DirtyPrice" numeric NOT NULL,
    "AccruedInterest" numeric NOT NULL,
    "Yield" numeric NOT NULL,
    "FMDQCharge" numeric,
    "CustodyFee" numeric,
    "WithHoldingTax" numeric,
    "BookingType" integer NOT NULL,
    "BookingTransactionType" integer NOT NULL,
    "CustomerTransactionType" integer,
    "TransactionType" integer,
    "SecurityName" text,
    "SecurityCode" text,
    "OwnerId" text,
    "CustomerPortfolioId" text,
    "SubAccountId" text,
    "CouponRate" numeric NOT NULL,
    "Currency" text,
    "Discount_Premium" numeric NOT NULL,
    "Mtm_Adjustment_Amount" numeric NOT NULL,
    "JournalPayload" text,
    "JournalResponse" text,
    "JournalPostingReference" text,
    "Commission" numeric NOT NULL,
    "TradeDirection" integer,
    "BuyCounterParty" text,
    "SellCounterParty" text,
    "BuyConsideration" numeric NOT NULL,
    "SellConsideration" numeric NOT NULL,
    "BuyPrice" numeric,
    "SellPrice" numeric,
    "BuyYield" numeric,
    "SellYield" numeric,
    "NetSettlement" numeric,
    "BuyDiscountRate" numeric,
    "SellDiscountRate" numeric,
    "TransactionId" text,
    "DestinationCasaAccount" text,
    "Narration" text,
    "IsCompleted" boolean NOT NULL,
    "IsJournalPosted" boolean NOT NULL,
    "Position" numeric NOT NULL,
    "SecAndFMDQCharge" numeric,
    "CommissionJournalRemarks" text,
    "CommissionDebitNarration" text,
    "CommissionCreditNarration" text,
    "FmdqJournalRemarks" text,
    "FmdqDebitNarration" text,
    "FmdqCreditNarration" text,
    "ConsiderationJournalRemarks" text,
    "ConsiderationDebitNarration" text,
    "ConsiderationCreditNarration" text,
    "SecAndFmdqJournalRemarks" text,
    "SecAndFmdqDebitNarration" text,
    "SecAndFmdqCreditNarration" text,
    "CustomerAccountNumber" text,
    "BankInternalAccount" text,
    "BankCommissionAccount" text,
    "BankFmdqAccount" text,
    "IsFutureTransaction" boolean NOT NULL,
    "SettlementStatus" integer NOT NULL,
    "SettleDate" date,
    "SettlementAttemptedAt" timestamp with time zone,
    "IsSettlementSuccessful" boolean NOT NULL,
    "SettlementErrorMessage" text,
    "GroupIdentifier" text,
    "BookValue" numeric NOT NULL,
    "ParentTransactionId" uuid,
    "TransactionSplitType" integer NOT NULL,
    "SplitLongTransactionId" uuid,
    "SplitShortTransactionId" uuid,
    "Premium" numeric NOT NULL,
    "Discount" numeric NOT NULL,
    "OciRecycled" boolean NOT NULL,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_SecurityTransactions" PRIMARY KEY ("Id")
);


CREATE TABLE "SecurityValuationEodEntries" (
    "Id" uuid NOT NULL,
    "SecurityBookingId" uuid NOT NULL,
    "ProductId" uuid NOT NULL,
    "RunId" uuid NOT NULL,
    "BusinessDate" date NOT NULL,
    "InstrumentName" text,
    "SecurityName" text,
    "PortfolioCategory" integer NOT NULL,
    "FaceValue" numeric NOT NULL,
    "MarketPrice" numeric NOT NULL,
    "PreviousFairValue" numeric NOT NULL,
    "CurrentFairValue" numeric NOT NULL,
    "MovementAmount" numeric NOT NULL,
    "BookValue" numeric NOT NULL,
    "IsShortPosition" boolean NOT NULL,
    "JournalPayload" text,
    "JournalResponse" text,
    "JournalTransactionId" text,
    "IsJournalPosted" boolean NOT NULL,
    "JournalPostingError" text,
    "ValuationStatus" integer NOT NULL,
    "IsSuccessful" boolean NOT NULL,
    "FailureReason" text,
    "EocRequestModel" text,
    "Status" integer NOT NULL,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_SecurityValuationEodEntries" PRIMARY KEY ("Id")
);


CREATE TABLE "SubAccountRequests" (
    "Id" uuid NOT NULL,
    "CustomerName" text,
    "CustomerId" text,
    "Request" text,
    "RequestType" integer NOT NULL,
    "InitiatorId" uuid NOT NULL,
    "InitiatorName" text,
    "ReviewerName" text,
    "RequestStatus" integer NOT NULL,
    "MetaInfo" text,
    "LastComment" text,
    "CustomerPortfolioId" uuid,
    "RecentlyUpdated" boolean NOT NULL,
    "RecentlyUpdatedMeta" text,
    "Reason" text,
    "RequestId" uuid NOT NULL,
    "AccountId" text,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_SubAccountRequests" PRIMARY KEY ("Id")
);


CREATE TABLE "SubAccounts" (
    "Id" uuid NOT NULL,
    "Name" text,
    "Description" text,
    "CustomerPortfolioId" uuid,
    "RequestId" uuid NOT NULL,
    "Currency" text,
    "Amount" numeric NOT NULL,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_SubAccounts" PRIMARY KEY ("Id")
);


CREATE TABLE "SubPortfolioRequests" (
    "Id" uuid NOT NULL,
    "RequestId" text,
    "Request" text,
    "RequestType" integer NOT NULL,
    "InitiatorId" uuid NOT NULL,
    "InitiatorName" text,
    "RequestStatus" integer NOT NULL,
    "MetaInfo" text,
    "LastComment" text,
    "SubPortfolioId" uuid,
    "RecentlyUpdated" boolean NOT NULL,
    "RecentlyUpdatedMeta" text,
    "Reason" text,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_SubPortfolioRequests" PRIMARY KEY ("Id")
);


CREATE TABLE "SubPortfolios" (
    "Id" uuid NOT NULL,
    "SubPortfolioName" text,
    "SubPortfolioCode" text,
    "PortfolioCategory" integer NOT NULL,
    "SubPortfolioCurrency" text,
    "Status" integer NOT NULL,
    "Description" text,
    "TotalFaceValue" numeric NOT NULL,
    "TotalBookValue" numeric NOT NULL,
    "TotalPremium" numeric NOT NULL,
    "TotalDiscount" numeric NOT NULL,
    "SubPortfolioEIR" numeric NOT NULL,
    "LastAggregatedAt" timestamp with time zone,
    "TotalFairValue" numeric NOT NULL,
    "TotalUnrealisedGainLoss" numeric NOT NULL,
    "TotalRealisedGainLoss" numeric NOT NULL,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_SubPortfolios" PRIMARY KEY ("Id")
);


CREATE TABLE "SubPortfolioSnapshots" (
    "Id" uuid NOT NULL,
    "RunId" uuid NOT NULL,
    "BatchId" text,
    "BusinessDate" date NOT NULL,
    "SnapshotVersion" integer NOT NULL,
    "SubPortfolioId" uuid NOT NULL,
    "SubPortfolioName" text,
    "ParentPortfolio" integer NOT NULL,
    "Currency" text,
    "OpeningFaceValue" numeric NOT NULL,
    "ClosingFaceValue" numeric NOT NULL,
    "OpeningBookValue" numeric NOT NULL,
    "ClosingBookValue" numeric NOT NULL,
    "OpeningMarketValue" numeric NOT NULL,
    "ClosingMarketValue" numeric NOT NULL,
    "AccruedCoupon" numeric NOT NULL,
    "CouponReceivable" numeric NOT NULL,
    "CouponReceivedToday" numeric NOT NULL,
    "EirInterest" numeric NOT NULL,
    "PremiumAmortization" numeric NOT NULL,
    "OciBalance" numeric NOT NULL,
    "EclBalance" numeric NOT NULL,
    "WeightedAverageEIR" numeric NOT NULL,
    "PositionCount" integer NOT NULL,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_SubPortfolioSnapshots" PRIMARY KEY ("Id")
);


CREATE TABLE "PortfolioCategoryActivityLogs" (
    "Id" uuid NOT NULL,
    "Description" text,
    "PortfolioCategoryRequestId" uuid,
    "PortfolioCategoryId" uuid,
    "CustomerPortfolioId" uuid,
    "CustomerPortfolioRequestId" uuid,
    "SubPortfolioId" uuid,
    "SubPortfolioRequestId" uuid,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_PortfolioCategoryActivityLogs" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_PortfolioCategoryActivityLogs_PortfolioCategories_Portfolio~" FOREIGN KEY ("PortfolioCategoryId") REFERENCES "PortfolioCategories" ("Id"),
    CONSTRAINT "FK_PortfolioCategoryActivityLogs_PortfolioCategoryRequests_Por~" FOREIGN KEY ("PortfolioCategoryRequestId") REFERENCES "PortfolioCategoryRequests" ("Id")
);


CREATE TABLE "ProductActivityLogs" (
    "Id" uuid NOT NULL,
    "Description" text,
    "ProductRequestId" uuid,
    "ProductId" uuid,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_ProductActivityLogs" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_ProductActivityLogs_ProductRequests_ProductRequestId" FOREIGN KEY ("ProductRequestId") REFERENCES "ProductRequests" ("Id"),
    CONSTRAINT "FK_ProductActivityLogs_Products_ProductId" FOREIGN KEY ("ProductId") REFERENCES "Products" ("Id")
);


CREATE TABLE "CorporateCoupons" (
    "Id" uuid NOT NULL,
    "SecurityBookingId" uuid NOT NULL,
    "Portfolio_Type_Category" integer NOT NULL,
    "Security" text,
    "Position" numeric NOT NULL,
    "AmountDue" numeric NOT NULL,
    "CouponDate" date NOT NULL,
    "CouponApprovalStatus" integer NOT NULL,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_CorporateCoupons" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_CorporateCoupons_SecurityBookings_SecurityBookingId" FOREIGN KEY ("SecurityBookingId") REFERENCES "SecurityBookings" ("Id") ON DELETE CASCADE
);


CREATE TABLE "CouponSchedules" (
    "Id" uuid NOT NULL,
    "SecurityBookingId" uuid NOT NULL,
    "Portfolio_Type_Category" integer NOT NULL,
    "CouponDate" date NOT NULL,
    "SecurityCode" text,
    "CouponRate" numeric NOT NULL,
    "CouponFrequency" integer NOT NULL,
    "DayCountBasis" integer NOT NULL,
    "IsProcessed" boolean NOT NULL,
    "ProcessedDate" date,
    "ProcessingStatus" integer NOT NULL,
    "ErrorMessage" text,
    "SuccessfulPayments" integer NOT NULL,
    "FailedPayments" integer NOT NULL,
    "ProcessedAmount" numeric,
    "RetryCount" integer NOT NULL,
    "Currency" text,
    "IssuerAmountReceived" numeric,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_CouponSchedules" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_CouponSchedules_SecurityBookings_SecurityBookingId" FOREIGN KEY ("SecurityBookingId") REFERENCES "SecurityBookings" ("Id") ON DELETE CASCADE
);


CREATE TABLE "CustomerCoupons" (
    "Id" uuid NOT NULL,
    "SecurityBookingId" uuid NOT NULL,
    "Security" text,
    "Position" numeric NOT NULL,
    "AmountDue" numeric NOT NULL,
    "CouponDate" date NOT NULL,
    "CouponApprovalStatus" integer NOT NULL,
    "PortfolioId" uuid NOT NULL,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_CustomerCoupons" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_CustomerCoupons_SecurityBookings_SecurityBookingId" FOREIGN KEY ("SecurityBookingId") REFERENCES "SecurityBookings" ("Id") ON DELETE CASCADE
);


CREATE TABLE "CustomerSecurityBookings" (
    "Id" uuid NOT NULL,
    "SecurityBookingId" uuid NOT NULL,
    "Position" numeric NOT NULL,
    "CustomerPortfolioId" uuid NOT NULL,
    "Created_By" text,
    "Created_By_Id" text,
    "Created_By_Branch" text,
    "Created_By_BranchName" text,
    "Created_At" timestamp with time zone NOT NULL,
    "Updated_At" timestamp with time zone NOT NULL,
    "Deleted" boolean NOT NULL,
    "Deleted_By_Id" text,
    "Deleted_At" timestamp with time zone,
    "Approved_By" text,
    "Approved_By_Id" text,
    "Approved_By_Branch_Id" text,
    "Approved_By_BranchName" text,
    "ApprovedOn" timestamp with time zone,
    "Department" text,
    CONSTRAINT "PK_CustomerSecurityBookings" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_CustomerSecurityBookings_CustomerPortfolios_CustomerPortfol~" FOREIGN KEY ("CustomerPortfolioId") REFERENCES "CustomerPortfolios" ("Id") ON DELETE CASCADE,
    CONSTRAINT "FK_CustomerSecurityBookings_SecurityBookings_SecurityBookingId" FOREIGN KEY ("SecurityBookingId") REFERENCES "SecurityBookings" ("Id") ON DELETE CASCADE
);


CREATE UNIQUE INDEX "IX_BusinessDateFreezes_BusinessDate" ON "BusinessDateFreezes" ("BusinessDate");


CREATE INDEX "IX_BusinessDateFreezes_FreezeStatus" ON "BusinessDateFreezes" ("FreezeStatus");


CREATE INDEX "IX_CorporateCoupons_SecurityBookingId" ON "CorporateCoupons" ("SecurityBookingId");


CREATE INDEX "IX_CouponPaymentEodRecords_BookingId" ON "CouponPaymentEodRecords" ("BookingId");


CREATE INDEX "IX_CouponPaymentEodRecords_CouponScheduleId" ON "CouponPaymentEodRecords" ("CouponScheduleId");


CREATE INDEX "IX_CouponPaymentEodRecords_ProcessingDate" ON "CouponPaymentEodRecords" ("ProcessingDate");


CREATE INDEX "IX_CouponPaymentEodRecords_RunId" ON "CouponPaymentEodRecords" ("RunId");


CREATE INDEX "IX_CouponPaymentEodRecords_SecurityCode" ON "CouponPaymentEodRecords" ("SecurityCode");


CREATE INDEX "IX_CouponSchedules_SecurityBookingId" ON "CouponSchedules" ("SecurityBookingId");


CREATE INDEX "IX_CustomerCoupons_SecurityBookingId" ON "CustomerCoupons" ("SecurityBookingId");


CREATE INDEX "IX_CustomerPortfolios_AccountName" ON "CustomerPortfolios" ("AccountName");


CREATE INDEX "IX_CustomerSecuritiesHoldings_CustomerId" ON "CustomerSecuritiesHoldings" ("CustomerId");


CREATE INDEX "IX_CustomerSecuritiesHoldings_CustomerId_InstrumentId" ON "CustomerSecuritiesHoldings" ("CustomerId", "InstrumentId");


CREATE INDEX "IX_CustomerSecurityBookings_CustomerPortfolioId" ON "CustomerSecurityBookings" ("CustomerPortfolioId");


CREATE INDEX "IX_CustomerSecurityBookings_SecurityBookingId" ON "CustomerSecurityBookings" ("SecurityBookingId");


CREATE INDEX "IX_EodStageCompletions_BusinessDate" ON "EodStageCompletions" ("BusinessDate");


CREATE INDEX "IX_EodStageCompletions_RunId" ON "EodStageCompletions" ("RunId");


CREATE INDEX "IX_EodStageCompletions_Stage_BusinessDate" ON "EodStageCompletions" ("Stage", "BusinessDate");


CREATE INDEX "IX_GlAccountSnapshots_BusinessDate" ON "GlAccountSnapshots" ("BusinessDate");


CREATE INDEX "IX_GlAccountSnapshots_RunId" ON "GlAccountSnapshots" ("RunId");


CREATE INDEX "IX_MarkToMarketInstruments_InstrumentName" ON "MarkToMarketInstruments" ("InstrumentName");


CREATE INDEX "IX_MarkToMarketInstruments_ProductType_Updated_At" ON "MarkToMarketInstruments" ("ProductType", "Updated_At");


CREATE INDEX "IX_OciRecyclingRecords_BookingId" ON "OciRecyclingRecords" ("BookingId");


CREATE INDEX "IX_OciRecyclingRecords_ProcessingDate" ON "OciRecyclingRecords" ("ProcessingDate");


CREATE INDEX "IX_OciRecyclingRecords_RunId" ON "OciRecyclingRecords" ("RunId");


CREATE INDEX "IX_OciRecyclingRecords_SellTransactionId" ON "OciRecyclingRecords" ("SellTransactionId");


CREATE INDEX "IX_PortfolioCategoryActivityLogs_PortfolioCategoryId" ON "PortfolioCategoryActivityLogs" ("PortfolioCategoryId");


CREATE INDEX "IX_PortfolioCategoryActivityLogs_PortfolioCategoryRequestId" ON "PortfolioCategoryActivityLogs" ("PortfolioCategoryRequestId");


CREATE INDEX "IX_PortfolioSnapshots_BusinessDate" ON "PortfolioSnapshots" ("BusinessDate");


CREATE INDEX "IX_PortfolioSnapshots_Portfolio_BusinessDate" ON "PortfolioSnapshots" ("Portfolio", "BusinessDate");


CREATE INDEX "IX_PortfolioSnapshots_RunId" ON "PortfolioSnapshots" ("RunId");


CREATE INDEX "IX_PositionSnapshots_BusinessDate" ON "PositionSnapshots" ("BusinessDate");


CREATE INDEX "IX_PositionSnapshots_RunId" ON "PositionSnapshots" ("RunId");


CREATE INDEX "IX_PositionSnapshots_SecurityBookingId" ON "PositionSnapshots" ("SecurityBookingId");


CREATE INDEX "IX_PositionSnapshots_SecurityBookingId_BusinessDate" ON "PositionSnapshots" ("SecurityBookingId", "BusinessDate");


CREATE INDEX "IX_ProductActivityLogs_ProductId" ON "ProductActivityLogs" ("ProductId");


CREATE INDEX "IX_ProductActivityLogs_ProductRequestId" ON "ProductActivityLogs" ("ProductRequestId");


CREATE INDEX "IX_Products_Created_At" ON "Products" ("Created_At");


CREATE INDEX "IX_Products_SecurityCode" ON "Products" ("SecurityCode");


CREATE INDEX "IX_Products_SecurityName" ON "Products" ("SecurityName");


CREATE INDEX "IX_SecurityBookingRequests_Created_At" ON "SecurityBookingRequests" ("Created_At");


CREATE INDEX "IX_SecurityBookingRequests_Created_By" ON "SecurityBookingRequests" ("Created_By");


CREATE INDEX "IX_SecurityBookingRequests_Request" ON "SecurityBookingRequests" ("Request");


CREATE INDEX "IX_SecurityBookings_Created_At" ON "SecurityBookings" ("Created_At");


CREATE INDEX "IX_SecurityBookings_Created_By" ON "SecurityBookings" ("Created_By");


CREATE INDEX "IX_SecurityBookings_Portfolio_Type_Category" ON "SecurityBookings" ("Portfolio_Type_Category");


CREATE INDEX "IX_SecurityBookings_ProductId" ON "SecurityBookings" ("ProductId");


CREATE INDEX "IX_SecurityBookings_SecurityCode" ON "SecurityBookings" ("SecurityCode");


CREATE INDEX "IX_SecurityBookings_SecurityName" ON "SecurityBookings" ("SecurityName");


CREATE INDEX "IX_SecurityBookings_SubPortfolioId" ON "SecurityBookings" ("SubPortfolioId");


CREATE INDEX "IX_SecurityValuationEodEntries_BusinessDate" ON "SecurityValuationEodEntries" ("BusinessDate");


CREATE INDEX "IX_SecurityValuationEodEntries_RunId" ON "SecurityValuationEodEntries" ("RunId");


CREATE INDEX "IX_SecurityValuationEodEntries_SecurityBookingId" ON "SecurityValuationEodEntries" ("SecurityBookingId");


CREATE INDEX "IX_SubPortfolios_PortfolioCategory" ON "SubPortfolios" ("PortfolioCategory");


CREATE INDEX "IX_SubPortfolios_Status" ON "SubPortfolios" ("Status");


CREATE UNIQUE INDEX "IX_SubPortfolios_SubPortfolioCode" ON "SubPortfolios" ("SubPortfolioCode");


CREATE INDEX "IX_SubPortfolios_SubPortfolioCurrency" ON "SubPortfolios" ("SubPortfolioCurrency");


CREATE INDEX "IX_SubPortfolioSnapshots_BusinessDate" ON "SubPortfolioSnapshots" ("BusinessDate");


CREATE INDEX "IX_SubPortfolioSnapshots_RunId" ON "SubPortfolioSnapshots" ("RunId");


CREATE INDEX "IX_SubPortfolioSnapshots_SubPortfolioId_BusinessDate" ON "SubPortfolioSnapshots" ("SubPortfolioId", "BusinessDate");

-- ---------------------------------------------------------------------------
-- Migration history
-- ---------------------------------------------------------------------------
-- The schema above already reflects every migration, so record them all as
-- applied. Without this, EF would try to re-apply them and fail.

CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL,
    CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId")
);

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion") VALUES
    ('20251208104518_InitialMigration', '8.0.11'),
    ('20251208104820_AddSubPotfolio', '8.0.11'),
    ('20251209162321_RenameSubPotfolioColumn', '8.0.11'),
    ('20251210214056_AddSubPotfolioRequest', '8.0.11'),
    ('20251210215731_UpdateRequestId', '8.0.11'),
    ('20251211234759_AlterTableForTranRequest', '8.0.11'),
    ('20251211235943_UpdateBookingAndTranTables', '8.0.11'),
    ('20251212002343_fixsettlementcolumn', '8.0.11'),
    ('20251212052832_AddTPSGroupIdToSettlementTbl', '8.0.11'),
    ('20251223154704_AlterCustomerPortfolioTable', '8.0.11'),
    ('20260116224701_AlterSecBookingAndtrantables', '8.0.11'),
    ('20260126160702_AddColumnsToSecBookingAndtrantables', '8.0.11'),
    ('20260126162841_ModifyColumnsToSecBookingAndtrantables', '8.0.11'),
    ('20260130110759_AddColumnsToPortfolioCategories', '8.0.11'),
    ('20260130111317_AddColumnsToPortfolioCategoriesTable', '8.0.11'),
    ('20260130113356_AddNewColumnsToPortfolioCategoriesTable', '8.0.11'),
    ('20260130125333_AddedNewColumnsToPortfolioCategoriesTable', '8.0.11'),
    ('20260202071929_AddColumnsToSecuritytransactiontable', '8.0.11'),
    ('20260216181539_AddColumnsToSecuritytransactionAndBookingTables', '8.0.11'),
    ('20260304123810_NewColumnsToPortfolioCategoriesTables', '8.0.11'),
    ('20260304130602_AddNewColumnsToPortfolioCategoriesTables', '8.0.11'),
    ('20260304131911_AddNewColumnsToPortfolioCategory', '8.0.11'),
    ('20260304143717_Migration04032026', '8.0.11'),
    ('20260317132902_EIRColumnToSecurityBooking', '8.0.11'),
    ('20260513095239_TradeSettlementColumnsToPortfolio', '8.0.11'),
    ('20260516114459_AddCustomerTradeAccounts', '8.0.11'),
    ('20260519212404_UpdateCustomerTradeAccounts', '8.0.11'),
    ('20260524180200_EirRecomputeSchemaChanges', '8.0.11'),
    ('20260526173048_RemoveSubPCustomerTradeAccounts', '8.0.11'),
    ('20260610120000_AddIsActiveToMarkToMarketInstrument', '8.0.11'),
    ('20260619092727_CustomerTradeHoldingTable', '8.0.11'),
    ('20260630133310_FairValueValuationEngine', '8.0.11'),
    ('20260630133850_OCIRecycledToSecurityTransaction', '8.0.11'),
    ('20260702000001_AddCouponAccrualAndAmortizationEodTable', '8.0.11'),
    ('20260705143218_SecurityValuationEodEntryTable', '8.0.11'),
    ('20260713181556_AddMaturityColumnsToSecurityMaturityEodJob', '8.0.11'),
    ('20260717131805_AddCouponPaidToSecurityMaturityEodJob', '8.0.11'),
    ('20260720132327_AddOciRecyclingRecordTable', '8.0.11'),
    ('20260720135648_AddCouponPaymentEodRecordTable', '8.0.11'),
    ('20260722202939_AddMaturitySettlementTrackingFields', '8.0.11'),
    ('20260724103047_AddSnapshotAndFreezeTables', '8.0.11'),
    ('20260803101535_AddEodStageCompletionTable', '8.0.11'),
    ('20260806135636_AddCustomerPortfolioAndSubPortfolioColumnsToPortfolioActivitylog', '8.0.11'),
    ('20260810073836_AddMtmEligibilityIndexes', '8.0.11'),
    ('20260814081723_addSecurityBookingNumber_to_SecurityBookingRequest', '8.0.11')
ON CONFLICT ("MigrationId") DO NOTHING;

COMMIT;
