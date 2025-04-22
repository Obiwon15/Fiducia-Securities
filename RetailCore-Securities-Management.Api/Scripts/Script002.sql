START TRANSACTION;

ALTER TABLE "SecurityBookings" ALTER COLUMN "Yield" TYPE numeric(18,4);

ALTER TABLE "SecurityBookings" ADD "MaturityDate" date NOT NULL DEFAULT DATE '-infinity';

ALTER TABLE "SecurityBookings" ADD "RedemptionAmount" numeric NOT NULL DEFAULT 0.0;

CREATE TABLE "CorporateCoupons" (
    "Id" uuid NOT NULL,
    "SecurityBookingId" uuid NOT NULL,
    "Security" text,
    "Position" numeric NOT NULL,
    "AmountDue" numeric NOT NULL,
    "CouponDate" timestamp with time zone NOT NULL,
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

CREATE INDEX "IX_CorporateCoupons_SecurityBookingId" ON "CorporateCoupons" ("SecurityBookingId");

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250327085221_couponupdates', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "SecurityTransactions" ADD "Mtm_Adjustment_Amount" numeric NOT NULL DEFAULT 0.0;

ALTER TABLE "SecurityBookings" ADD "Mtm_Adjustment_Amount" numeric NOT NULL DEFAULT 0.0;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250327184556_mtm_adjustment_prop', '8.0.11');

COMMIT;

START TRANSACTION;

CREATE TABLE "CouponSchedules" (
    "Id" uuid NOT NULL,
    "SecurityBookingId" uuid NOT NULL,
    "CouponDate" date NOT NULL,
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

CREATE INDEX "IX_CouponSchedules_SecurityBookingId" ON "CouponSchedules" ("SecurityBookingId");

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250328094655_couponschedule', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "CorporateCoupons" ADD "CouponPaymentFrequency" integer NOT NULL DEFAULT 0;

ALTER TABLE "CorporateCoupons" ADD "CouponRate" text;

ALTER TABLE "CorporateCoupons" ADD "Currency" text;

ALTER TABLE "CorporateCoupons" ADD "Description" text;

ALTER TABLE "CorporateCoupons" ADD "Issuer" text;

ALTER TABLE "CorporateCoupons" ADD "MaturityDate" date NOT NULL DEFAULT DATE '-infinity';

ALTER TABLE "CorporateCoupons" ADD "Reason" text;

ALTER TABLE "CorporateCoupons" ADD "RecentlyUpdated" boolean NOT NULL DEFAULT FALSE;

ALTER TABLE "CorporateCoupons" ADD "RecentlyUpdatedMeta" text;

ALTER TABLE "CorporateCoupons" ADD "WithHoldingTax" numeric;

CREATE TABLE "CorporateRedemptions" (
    "Id" uuid NOT NULL,
    "SecurityBookingId" uuid NOT NULL,
    "Security" text,
    "WithHoldingTax" numeric,
    "Position" numeric NOT NULL,
    "RedemptionAmount" numeric NOT NULL,
    "MaturityDate" date NOT NULL,
    "Issuer" text,
    "Description" text,
    "RedemptionApprovalStatus" integer NOT NULL,
    "Currency" text,
    "DayCountBasis" text,
    "CouponRate" text,
    "FaceValue" numeric NOT NULL,
    "RedemptionDate" date NOT NULL,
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
    CONSTRAINT "PK_CorporateRedemptions" PRIMARY KEY ("Id")
);

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250328175602_corpRedemption', '8.0.11');

COMMIT;

START TRANSACTION;

DROP TABLE "CorporateRedemptions";

ALTER TABLE "CorporateCoupons" DROP COLUMN "CouponPaymentFrequency";

ALTER TABLE "CorporateCoupons" DROP COLUMN "CouponRate";

ALTER TABLE "CorporateCoupons" DROP COLUMN "Currency";

ALTER TABLE "CorporateCoupons" DROP COLUMN "Description";

ALTER TABLE "CorporateCoupons" DROP COLUMN "Issuer";

ALTER TABLE "CorporateCoupons" DROP COLUMN "MaturityDate";

ALTER TABLE "CorporateCoupons" DROP COLUMN "Reason";

ALTER TABLE "CorporateCoupons" DROP COLUMN "RecentlyUpdated";

ALTER TABLE "CorporateCoupons" DROP COLUMN "RecentlyUpdatedMeta";

ALTER TABLE "CorporateCoupons" DROP COLUMN "WithHoldingTax";

ALTER TABLE "SecurityBookings" ADD "RedemptionApprovalStatus" integer NOT NULL DEFAULT 0;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250329193854_updateSecurityBookingtable', '8.0.11');

COMMIT;

START TRANSACTION;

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

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250401164428_maturityrequest', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "CorporateCoupons" ALTER COLUMN "CouponDate" TYPE date;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250401183112_dateforcoupon', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "SecurityTransactions" ADD "CustomerTransactionType" integer;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250403110059_customerpaymenttype', '8.0.11');

COMMIT;

START TRANSACTION;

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

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250403173031_customercouponrequest', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "SecurityBookings" ALTER COLUMN "DirtyPrice" TYPE numeric(18,4);

ALTER TABLE "SecurityBookings" ALTER COLUMN "AccruedInterest" TYPE numeric(18,4);

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250403190400_decimalplaces', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "SecurityTransactions" ADD "CouponRate" numeric NOT NULL DEFAULT 0.0;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250407072203_couponrate', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "CouponSchedules" ADD "Portfolio_Type_Category" integer NOT NULL DEFAULT 0;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250407161014_categoryinschedule', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "CorporateCoupons" ADD "Portfolio_Type_Category" integer NOT NULL DEFAULT 0;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250407174901_categoryforcorpratecoupon', '8.0.11');

COMMIT;

START TRANSACTION;

CREATE TABLE "CustomerCoupons" (
    "Id" uuid NOT NULL,
    "SecurityBookingId" uuid NOT NULL,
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
    CONSTRAINT "PK_CustomerCoupons" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_CustomerCoupons_SecurityBookings_SecurityBookingId" FOREIGN KEY ("SecurityBookingId") REFERENCES "SecurityBookings" ("Id") ON DELETE CASCADE
);

CREATE INDEX "IX_CustomerCoupons_SecurityBookingId" ON "CustomerCoupons" ("SecurityBookingId");

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250411080828_customercoupon', '8.0.11');

COMMIT;

START TRANSACTION;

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

CREATE INDEX "IX_CustomerSecurityBookings_CustomerPortfolioId" ON "CustomerSecurityBookings" ("CustomerPortfolioId");

CREATE INDEX "IX_CustomerSecurityBookings_SecurityBookingId" ON "CustomerSecurityBookings" ("SecurityBookingId");

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250413071952_customersecuritybooking', '8.0.11');

COMMIT;

START TRANSACTION;

ALTER TABLE "CustomerCoupons" ADD "PortfolioId" uuid NOT NULL DEFAULT '00000000-0000-0000-0000-000000000000';

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250414075243_portfolioforcoupon', '8.0.11');

COMMIT;


