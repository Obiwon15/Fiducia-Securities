CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL,
    CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId")
);

START TRANSACTION;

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
    "ISIN" text,
    "BloombergRefNo" text,
    "Description" text,
    "Currency" text,
    "IssueDate" timestamp with time zone NOT NULL,
    "MaturityDate" timestamp with time zone NOT NULL,
    "FirstSettlementDate" timestamp with time zone NOT NULL,
    "CouponRate" numeric,
    "CouponFrequency" integer,
    "FirstCouponDate" timestamp with time zone,
    "NextCouponDate" timestamp with time zone,
    "WithouholdingTax" numeric,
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

CREATE INDEX "IX_ProductActivityLogs_ProductId" ON "ProductActivityLogs" ("ProductId");

CREATE INDEX "IX_ProductActivityLogs_ProductRequestId" ON "ProductActivityLogs" ("ProductRequestId");

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250205002737_init', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "Products" ADD "ProductRequestId" uuid;

ALTER TABLE "Products" ADD "ProductType" integer NOT NULL DEFAULT 0;

ALTER TABLE "Products" ADD "RecentlyUpdated" boolean NOT NULL DEFAULT FALSE;

ALTER TABLE "Products" ADD "RecentlyUpdatedMeta" text;

ALTER TABLE "Products" ADD "State" integer NOT NULL DEFAULT 0;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250206132650_productupdate', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "Products" ADD "CountBasis" integer NOT NULL DEFAULT 0;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250212123853_basis', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "Products" ADD "SecurityCode" text;

ALTER TABLE "Products" ADD "SecurityName" text;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250212184623_namecodes', '8.0.11');

COMMIT;

START TRANSACTION;

CREATE TABLE "PortfolioCategories" (
    "Id" uuid NOT NULL,
    "Category" integer NOT NULL,
    "Sub_Category" integer NOT NULL,
    "FaceValueAccount" text,
    "CouponRecievableAccount" text,
    "Discount_PremiumAccount" text,
    "PorLAccount" text,
    "NewInvestmentAccount" text,
    "Mtm_Adjustment_Account" text,
    "CBN_NostroAccount" text,
    "ReserveAccount" text,
    "PortfolioRequestId" uuid NOT NULL,
    "State" integer NOT NULL,
    "RecentlyUpdated" boolean NOT NULL,
    "RecentlyUpdatedMeta" text,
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
    "RecentUpdated" boolean NOT NULL,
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
    CONSTRAINT "PK_PortfolioCategoryRequests" PRIMARY KEY ("Id")
);

CREATE TABLE "PortfolioCategoryActivityLogs" (
    "Id" uuid NOT NULL,
    "Description" text,
    "PortfolioCategoryRequestId" uuid,
    "PortfolioCategoryId" uuid,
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

CREATE INDEX "IX_PortfolioCategoryActivityLogs_PortfolioCategoryId" ON "PortfolioCategoryActivityLogs" ("PortfolioCategoryId");

CREATE INDEX "IX_PortfolioCategoryActivityLogs_PortfolioCategoryRequestId" ON "PortfolioCategoryActivityLogs" ("PortfolioCategoryRequestId");

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250221072708_portfoliocategory', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "PortfolioCategoryRequests" RENAME COLUMN "RecentUpdated" TO "RecentlyUpdated";

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250223144553_portfoliocatservice', '8.0.11');

COMMIT;

START TRANSACTION;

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

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250226222601_customerportfolioandcustomerportfoliorequest', '8.0.11');

COMMIT;

START TRANSACTION;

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
    "RecentUpdated" boolean NOT NULL,
    "RecentlyUpdatedMeta" text,
    "Reason" text,
    "SecurityBookingId" uuid,
    "BookingTransactionType" integer NOT NULL,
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
    "CustomerPortfolioId" uuid,
    "SubAccountId" uuid,
    "CounterPartyId" text,
    "CounterPartyName" text,
    "Position" numeric NOT NULL,
    "DirtyPrice" numeric NOT NULL,
    "AccruedInterest" numeric NOT NULL,
    "Yield" numeric NOT NULL,
    "BookingTransactionType" integer NOT NULL,
    "RecentlyUpdated" boolean NOT NULL,
    "RecentlyUpdatedMeta" text,
    "ProductType" integer NOT NULL,
    "SecurityBookingRequestId" uuid,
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

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250301104218_securitybooking', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "SecurityBookingRequests" RENAME COLUMN "RecentUpdated" TO "RecentlyUpdated";

ALTER TABLE "SecurityBookings" ADD "CustodyFee" numeric;

ALTER TABLE "SecurityBookings" ADD "FMDQCharge" numeric;

ALTER TABLE "SecurityBookings" ADD "WithHoldingTax" numeric;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250301124428_secsell', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "PortfolioCategoryRequests" ADD "Portfolio_Type_Category" integer NOT NULL DEFAULT 0;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250301152345_port', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "SecurityBookings" ADD "SecurityCode" text;

ALTER TABLE "SecurityBookings" ADD "SecurityName" text;

ALTER TABLE "Products" ALTER COLUMN "NextCouponDate" TYPE date;

ALTER TABLE "Products" ALTER COLUMN "MaturityDate" TYPE date;

ALTER TABLE "Products" ALTER COLUMN "IssueDate" TYPE date;

ALTER TABLE "Products" ALTER COLUMN "FirstSettlementDate" TYPE date;

ALTER TABLE "Products" ALTER COLUMN "FirstCouponDate" TYPE date;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250301175845_dateupdates', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "PortfolioCategories" ADD "CBN_NostroAccountName" text;

ALTER TABLE "PortfolioCategories" ADD "CouponRecievableAccountName" text;

ALTER TABLE "PortfolioCategories" ADD "Discount_PremiumAccountName" text;

ALTER TABLE "PortfolioCategories" ADD "FaceValueAccountName" text;

ALTER TABLE "PortfolioCategories" ADD "Mtm_Adjustment_AccountName" text;

ALTER TABLE "PortfolioCategories" ADD "NewInvestmentAccountName" text;

ALTER TABLE "PortfolioCategories" ADD "PorLAccountName" text;

ALTER TABLE "PortfolioCategories" ADD "ReserveAccountName" text;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250301181342_accountnames', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "CustomerPortfolios" ADD "AccountId" text;

ALTER TABLE "CustomerPortfolioRequests" ADD "AccountId" text;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250301184125_AddedAccountId', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "CustomerPortfolios" ALTER COLUMN "CustomerId" TYPE text;
ALTER TABLE "CustomerPortfolios" ALTER COLUMN "CustomerId" DROP NOT NULL;

ALTER TABLE "CustomerPortfolioRequests" ALTER COLUMN "CustomerId" TYPE text;
ALTER TABLE "CustomerPortfolioRequests" ALTER COLUMN "CustomerId" DROP NOT NULL;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250302192351_customerIdtostring', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "CustomerPortfolios" ADD "SubAccounts" text;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250303171048_SubAccounts', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "CustomerPortfolios" RENAME COLUMN "SubAccounts" TO "SubName";

ALTER TABLE "CustomerPortfolios" ADD "CustomerPortfolioId" uuid NOT NULL DEFAULT '00000000-0000-0000-0000-000000000000';

ALTER TABLE "CustomerPortfolios" ADD "IsSubAccount" boolean NOT NULL DEFAULT FALSE;

ALTER TABLE "CustomerPortfolios" ADD "SubDescription" text;

CREATE TABLE "SubAccounts" (
    "Id" uuid NOT NULL,
    "Name" text,
    "Description" text,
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
    CONSTRAINT "PK_SubAccounts" PRIMARY KEY ("Id")
);

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250304231427_AddSubaccounts', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "SubAccounts" ALTER COLUMN "CustomerPortfolioId" DROP NOT NULL;

ALTER TABLE "SubAccounts" ADD "RequestId" uuid NOT NULL DEFAULT '00000000-0000-0000-0000-000000000000';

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

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250305161301_subaccountRequest', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "SubAccounts" ADD "Status" integer NOT NULL DEFAULT 0;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250305201815_addStatus', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "SubAccounts" ADD "Amount" numeric NOT NULL DEFAULT 0.0;

ALTER TABLE "SubAccounts" ADD "Currency" text;

ALTER TABLE "CustomerPortfolios" ADD "Amount" numeric NOT NULL DEFAULT 0.0;

ALTER TABLE "CustomerPortfolios" ADD "Currency" text;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250306152515_currencyandamount', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "CustomerPortfolios" ADD "SubAccountId" uuid NOT NULL DEFAULT '00000000-0000-0000-0000-000000000000';

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250306210805_subaccountId', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "SubAccounts" DROP COLUMN "Status";

ALTER TABLE "CustomerPortfolios" DROP COLUMN "CustomerPortfolioId";

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250309202130_removedcustomerportfolioId', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "Products" RENAME COLUMN "FirstCouponDate" TO "LastCouponDate";

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250310140215_lastcoupondaterename', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "CustomerPortfolios" ADD "PortfolioCode" text;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250310183010_portfoliocode', '8.0.11');

COMMIT;

START TRANSACTION;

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
    "SecurityName" text,
    "SecurityCode" text,
    "OwnerId" text,
    "CustomerPortfolioId" text,
    "SubAccountId" text,
    "Currency" text,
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

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250312075016_securitytransaction', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "SecurityBookings" ADD "Issuer" text;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250314121605_issue', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "Products" ADD "InterestBearingInstrumentType" integer NOT NULL DEFAULT 0;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250314130329_instrumenttype', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "SecurityTransactions" ADD "Discount_Premium" numeric NOT NULL DEFAULT 0.0;

ALTER TABLE "SecurityBookings" ADD "Discount_Premium" numeric NOT NULL DEFAULT 0.0;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250316221941_discount_premium_prop', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "Products" ALTER COLUMN "InterestBearingInstrumentType" DROP NOT NULL;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250317184035_nullinstrumenttype', '8.0.11');

COMMIT;

