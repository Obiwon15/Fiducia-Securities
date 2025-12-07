using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialMigration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CouponPayments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SecurityCode = table.Column<string>(type: "text", nullable: true),
                    PaymentDate = table.Column<DateOnly>(type: "date", nullable: false),
                    FaceValueHeld = table.Column<decimal>(type: "numeric", nullable: false),
                    CouponRate = table.Column<decimal>(type: "numeric", nullable: false),
                    CouponAmount = table.Column<decimal>(type: "numeric", nullable: false),
                    TransactionReference = table.Column<string>(type: "text", nullable: true),
                    ProcessingDateTime = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    HolderType = table.Column<int>(type: "integer", nullable: false),
                    Currency = table.Column<string>(type: "text", nullable: true),
                    IsProcessed = table.Column<bool>(type: "boolean", nullable: false),
                    ProcessingStatus = table.Column<string>(type: "text", nullable: true),
                    ErrorMessage = table.Column<string>(type: "text", nullable: true),
                    PortfolioType = table.Column<int>(type: "integer", nullable: false),
                    ProcessedBy = table.Column<string>(type: "text", nullable: true),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
                    Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved_By = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CouponPayments", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CustomerCouponRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    InitiatorId = table.Column<Guid>(type: "uuid", nullable: false),
                    InitiatorName = table.Column<string>(type: "text", nullable: true),
                    RequestStatus = table.Column<int>(type: "integer", nullable: false),
                    MetaInfo = table.Column<string>(type: "text", nullable: true),
                    LastComment = table.Column<string>(type: "text", nullable: true),
                    Reason = table.Column<string>(type: "text", nullable: true),
                    SecurityBookingId = table.Column<Guid>(type: "uuid", nullable: true),
                    Request = table.Column<string>(type: "text", nullable: true),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
                    Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved_By = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerCouponRequests", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CustomerMaturityRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    InitiatorId = table.Column<Guid>(type: "uuid", nullable: false),
                    InitiatorName = table.Column<string>(type: "text", nullable: true),
                    RequestStatus = table.Column<int>(type: "integer", nullable: false),
                    MetaInfo = table.Column<string>(type: "text", nullable: true),
                    LastComment = table.Column<string>(type: "text", nullable: true),
                    Reason = table.Column<string>(type: "text", nullable: true),
                    SecurityBookingId = table.Column<Guid>(type: "uuid", nullable: true),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
                    Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved_By = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerMaturityRequests", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CustomerPortfolioRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerName = table.Column<string>(type: "text", nullable: true),
                    CustomerId = table.Column<string>(type: "text", nullable: true),
                    Request = table.Column<string>(type: "text", nullable: true),
                    RequestType = table.Column<int>(type: "integer", nullable: false),
                    InitiatorId = table.Column<Guid>(type: "uuid", nullable: false),
                    InitiatorName = table.Column<string>(type: "text", nullable: true),
                    ReviewerName = table.Column<string>(type: "text", nullable: true),
                    RequestStatus = table.Column<int>(type: "integer", nullable: false),
                    MetaInfo = table.Column<string>(type: "text", nullable: true),
                    LastComment = table.Column<string>(type: "text", nullable: true),
                    CustomerPortfolioId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecentlyUpdated = table.Column<bool>(type: "boolean", nullable: false),
                    RecentlyUpdatedMeta = table.Column<string>(type: "text", nullable: true),
                    Reason = table.Column<string>(type: "text", nullable: true),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<string>(type: "text", nullable: true),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
                    Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved_By = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerPortfolioRequests", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CustomerPortfolios",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FirstName = table.Column<string>(type: "text", nullable: true),
                    LastName = table.Column<string>(type: "text", nullable: true),
                    OtherName = table.Column<string>(type: "text", nullable: true),
                    CustomerId = table.Column<string>(type: "text", nullable: true),
                    CustomerType = table.Column<string>(type: "text", nullable: true),
                    CustomerBVN = table.Column<string>(type: "text", nullable: true),
                    PhoneNumber = table.Column<string>(type: "text", nullable: true),
                    KYCStatus = table.Column<string>(type: "text", nullable: true),
                    Signature = table.Column<string>(type: "text", nullable: true),
                    CurrentBalance = table.Column<string>(type: "text", nullable: true),
                    AccountName = table.Column<string>(type: "text", nullable: true),
                    AccountNumber = table.Column<string>(type: "text", nullable: true),
                    Status = table.Column<string>(type: "text", nullable: true),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<string>(type: "text", nullable: true),
                    SubName = table.Column<string>(type: "text", nullable: true),
                    SubDescription = table.Column<string>(type: "text", nullable: true),
                    Currency = table.Column<string>(type: "text", nullable: true),
                    Amount = table.Column<decimal>(type: "numeric", nullable: false),
                    IsSubAccount = table.Column<bool>(type: "boolean", nullable: false),
                    SubAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    PortfolioCode = table.Column<string>(type: "text", nullable: true),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
                    Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved_By = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerPortfolios", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "InterestAccruals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SecurityBookingId = table.Column<Guid>(type: "uuid", nullable: false),
                    SecurityCode = table.Column<string>(type: "text", nullable: true),
                    AccrualDate = table.Column<DateOnly>(type: "date", nullable: false),
                    DailyAccrualAmount = table.Column<decimal>(type: "numeric", nullable: false),
                    CumulativeAccruedInterest = table.Column<decimal>(type: "numeric", nullable: false),
                    FaceValue = table.Column<decimal>(type: "numeric", nullable: false),
                    CouponRate = table.Column<decimal>(type: "numeric", nullable: true),
                    NextCouponDate = table.Column<DateOnly>(type: "date", nullable: false),
                    MaturityDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Portfolio = table.Column<string>(type: "text", nullable: true),
                    TransactionReference = table.Column<string>(type: "text", nullable: true),
                    DayCountBasis = table.Column<int>(type: "integer", nullable: false),
                    Currency = table.Column<string>(type: "text", nullable: true),
                    PortfolioTypeCategory = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    ProcessingJobId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProcessingDate = table.Column<DateOnly>(type: "date", nullable: false),
                    NextBusinessDay = table.Column<DateOnly>(type: "date", nullable: true),
                    DaysAccrued = table.Column<int>(type: "integer", nullable: false),
                    IsHolidayPeriod = table.Column<bool>(type: "boolean", nullable: false),
                    JournalPostingStatus = table.Column<string>(type: "text", nullable: true),
                    BookingType = table.Column<int>(type: "integer", nullable: false),
                    Position = table.Column<decimal>(type: "numeric", nullable: false),
                    JournalPostingError = table.Column<string>(type: "text", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
                    Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved_By = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InterestAccruals", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MarketDataSnapshots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    InstrumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    InstrumentName = table.Column<string>(type: "text", nullable: true),
                    EffectiveDate = table.Column<DateOnly>(type: "date", nullable: false),
                    LatestPrice = table.Column<decimal>(type: "numeric", nullable: true),
                    Yield = table.Column<decimal>(type: "numeric", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    IsValidated = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MarketDataSnapshots", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MarkToMarketInstruments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MarkToMarketRequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    InstrumentName = table.Column<string>(type: "text", nullable: true),
                    RevaluationDate = table.Column<DateOnly>(type: "date", nullable: false),
                    PreviousPrice = table.Column<decimal>(type: "numeric", nullable: true),
                    NewPrice = table.Column<decimal>(type: "numeric", nullable: true),
                    ClosingRate = table.Column<decimal>(type: "numeric", nullable: true),
                    PreviousYield = table.Column<decimal>(type: "numeric", nullable: true),
                    NewYield = table.Column<decimal>(type: "numeric", nullable: true),
                    PreviousRate = table.Column<decimal>(type: "numeric", nullable: true),
                    NewRate = table.Column<decimal>(type: "numeric", nullable: true),
                    MtmAdjustmentAmount = table.Column<decimal>(type: "numeric", nullable: false),
                    GainOrLossAmount = table.Column<decimal>(type: "numeric", nullable: true),
                    ProductType = table.Column<int>(type: "integer", nullable: false),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
                    Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved_By = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MarkToMarketInstruments", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MarkToMarketRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Request = table.Column<string>(type: "text", nullable: true),
                    RequestType = table.Column<int>(type: "integer", nullable: false),
                    InitiatorId = table.Column<Guid>(type: "uuid", nullable: false),
                    InitiatorName = table.Column<string>(type: "text", nullable: true),
                    ReviewerName = table.Column<string>(type: "text", nullable: true),
                    RequestStatus = table.Column<int>(type: "integer", nullable: false),
                    MetaInfo = table.Column<string>(type: "text", nullable: true),
                    LastComment = table.Column<string>(type: "text", nullable: true),
                    RecentlyUpdated = table.Column<bool>(type: "boolean", nullable: false),
                    RecentlyUpdatedMeta = table.Column<string>(type: "text", nullable: true),
                    Reason = table.Column<string>(type: "text", nullable: true),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    InstrumentsCount = table.Column<int>(type: "integer", nullable: false),
                    Comment = table.Column<string>(type: "text", nullable: true),
                    ProductType = table.Column<int>(type: "integer", nullable: false),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
                    Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved_By = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MarkToMarketRequests", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PledgeInstruments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SecurityBookingId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    SecurityName = table.Column<string>(type: "text", nullable: true),
                    SecurityCode = table.Column<string>(type: "text", nullable: true),
                    BookingType = table.Column<int>(type: "integer", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    Portfolio_Type_Category = table.Column<int>(type: "integer", nullable: false),
                    Portfolio_Type_Sub_Category = table.Column<int>(type: "integer", nullable: false),
                    CounterPartyId = table.Column<string>(type: "text", nullable: true),
                    CounterPartyName = table.Column<string>(type: "text", nullable: true),
                    CustomerPortfolioId = table.Column<Guid>(type: "uuid", nullable: true),
                    SubAccountId = table.Column<Guid>(type: "uuid", nullable: true),
                    FaceValue = table.Column<decimal>(type: "numeric", nullable: false),
                    Narration = table.Column<string>(type: "text", nullable: true),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
                    Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved_By = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PledgeInstruments", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PortfolioCategories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Category = table.Column<int>(type: "integer", nullable: false),
                    Sub_Category = table.Column<int>(type: "integer", nullable: false),
                    FaceValueAccount = table.Column<string>(type: "text", nullable: true),
                    FaceValueAccountName = table.Column<string>(type: "text", nullable: true),
                    CouponRecievableAccount = table.Column<string>(type: "text", nullable: true),
                    CouponRecievableAccountName = table.Column<string>(type: "text", nullable: true),
                    Discount_PremiumAccount = table.Column<string>(type: "text", nullable: true),
                    Discount_PremiumAccountName = table.Column<string>(type: "text", nullable: true),
                    PorLAccount = table.Column<string>(type: "text", nullable: true),
                    PorLAccountName = table.Column<string>(type: "text", nullable: true),
                    NewInvestmentAccount = table.Column<string>(type: "text", nullable: true),
                    NewInvestmentAccountName = table.Column<string>(type: "text", nullable: true),
                    Mtm_Adjustment_Account = table.Column<string>(type: "text", nullable: true),
                    Mtm_Adjustment_AccountName = table.Column<string>(type: "text", nullable: true),
                    CBN_NostroAccount = table.Column<string>(type: "text", nullable: true),
                    CBN_NostroAccountName = table.Column<string>(type: "text", nullable: true),
                    ReserveAccount = table.Column<string>(type: "text", nullable: true),
                    ReserveAccountName = table.Column<string>(type: "text", nullable: true),
                    InterestBearingNetSettlementAccount = table.Column<string>(type: "text", nullable: true),
                    InterestBearingNetSettlementAccountName = table.Column<string>(type: "text", nullable: true),
                    DiscountNetSettlementAccount = table.Column<string>(type: "text", nullable: true),
                    DiscountNetSettlementAccountName = table.Column<string>(type: "text", nullable: true),
                    InterestBearingConsiderationAccount = table.Column<string>(type: "text", nullable: true),
                    InterestBearingConsiderationAccountName = table.Column<string>(type: "text", nullable: true),
                    DiscountConsiderationAccount = table.Column<string>(type: "text", nullable: true),
                    DiscountConsiderationAccountName = table.Column<string>(type: "text", nullable: true),
                    PortfolioRequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<int>(type: "integer", nullable: false),
                    RecentlyUpdated = table.Column<bool>(type: "boolean", nullable: false),
                    RecentlyUpdatedMeta = table.Column<string>(type: "text", nullable: true),
                    TbillsHFTAlc = table.Column<string>(type: "text", nullable: true),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
                    Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved_By = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PortfolioCategories", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PortfolioCategoryRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Request = table.Column<string>(type: "text", nullable: true),
                    RequestType = table.Column<int>(type: "integer", nullable: false),
                    InitiatorId = table.Column<Guid>(type: "uuid", nullable: false),
                    InitiatorName = table.Column<string>(type: "text", nullable: true),
                    RequestStatus = table.Column<int>(type: "integer", nullable: false),
                    MetaInfo = table.Column<string>(type: "text", nullable: true),
                    LastComment = table.Column<string>(type: "text", nullable: true),
                    PortfolioCategoryId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecentlyUpdated = table.Column<bool>(type: "boolean", nullable: false),
                    RecentlyUpdatedMeta = table.Column<string>(type: "text", nullable: true),
                    Reason = table.Column<string>(type: "text", nullable: true),
                    Portfolio_Type_Category = table.Column<int>(type: "integer", nullable: false),
                    InterestBearingNetSettlementAccount = table.Column<string>(type: "text", nullable: true),
                    InterestBearingNetSettlementAccountName = table.Column<string>(type: "text", nullable: true),
                    DiscountNetSettlementAccount = table.Column<string>(type: "text", nullable: true),
                    DiscountNetSettlementAccountName = table.Column<string>(type: "text", nullable: true),
                    InterestBearingConsiderationAccount = table.Column<string>(type: "text", nullable: true),
                    InterestBearingConsiderationAccountName = table.Column<string>(type: "text", nullable: true),
                    DiscountConsiderationAccount = table.Column<string>(type: "text", nullable: true),
                    DiscountConsiderationAccountName = table.Column<string>(type: "text", nullable: true),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
                    Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved_By = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PortfolioCategoryRequests", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ProductRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Request = table.Column<string>(type: "text", nullable: true),
                    RequestType = table.Column<int>(type: "integer", nullable: false),
                    InitiatorId = table.Column<Guid>(type: "uuid", nullable: false),
                    InitiatorName = table.Column<string>(type: "text", nullable: true),
                    RequestStatus = table.Column<int>(type: "integer", nullable: false),
                    MetaInfo = table.Column<string>(type: "text", nullable: true),
                    LastComment = table.Column<string>(type: "text", nullable: true),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecentUpdated = table.Column<bool>(type: "boolean", nullable: false),
                    RecentlyUpdatedMeta = table.Column<string>(type: "text", nullable: true),
                    Reason = table.Column<string>(type: "text", nullable: true),
                    ProductType = table.Column<int>(type: "integer", nullable: true),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
                    Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved_By = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductRequests", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Products",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Issuer = table.Column<string>(type: "text", nullable: true),
                    ProductName = table.Column<string>(type: "text", nullable: true),
                    InstrumentName = table.Column<string>(type: "text", nullable: true),
                    InterestBearingInstrumentType = table.Column<int>(type: "integer", nullable: true),
                    ISIN = table.Column<string>(type: "text", nullable: true),
                    BloombergRefNo = table.Column<string>(type: "text", nullable: true),
                    Description = table.Column<string>(type: "text", nullable: true),
                    Currency = table.Column<string>(type: "text", nullable: true),
                    IssueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    MaturityDate = table.Column<DateOnly>(type: "date", nullable: false),
                    FirstSettlementDate = table.Column<DateOnly>(type: "date", nullable: false),
                    CouponRate = table.Column<decimal>(type: "numeric", nullable: true),
                    CouponFrequency = table.Column<int>(type: "integer", nullable: true),
                    LastCouponDate = table.Column<DateOnly>(type: "date", nullable: true),
                    NextCouponDate = table.Column<DateOnly>(type: "date", nullable: true),
                    WithouholdingTax = table.Column<decimal>(type: "numeric", nullable: true),
                    ProductType = table.Column<int>(type: "integer", nullable: false),
                    State = table.Column<int>(type: "integer", nullable: false),
                    ProductRequestId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecentlyUpdated = table.Column<bool>(type: "boolean", nullable: false),
                    RecentlyUpdatedMeta = table.Column<string>(type: "text", nullable: true),
                    CountBasis = table.Column<int>(type: "integer", nullable: false),
                    SecurityName = table.Column<string>(type: "text", nullable: true),
                    SecurityCode = table.Column<string>(type: "text", nullable: true),
                    SecAndFmdqCharge = table.Column<Guid>(type: "uuid", nullable: false),
                    Commsission = table.Column<Guid>(type: "uuid", nullable: false),
                    FmdqCharge = table.Column<Guid>(type: "uuid", nullable: true),
                    CustodyCharge = table.Column<Guid>(type: "uuid", nullable: true),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
                    Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved_By = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Products", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SecurityAmortization",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SecurityName = table.Column<string>(type: "text", nullable: true),
                    SecurityCode = table.Column<string>(type: "text", nullable: true),
                    InitialFaceValue = table.Column<decimal>(type: "numeric", nullable: false),
                    FaceValue = table.Column<decimal>(type: "numeric", nullable: false),
                    InitialPrice = table.Column<decimal>(type: "numeric", nullable: false),
                    PurchasePriceOrInitailCarryingValue = table.Column<decimal>(type: "numeric", nullable: false),
                    InitialPremiumOrDiscountAmount = table.Column<decimal>(type: "numeric", nullable: false),
                    PremiumOrDiscountAmount = table.Column<decimal>(type: "numeric", nullable: false),
                    CouponRate = table.Column<decimal>(type: "numeric", nullable: false),
                    CouponFrequency = table.Column<int>(type: "integer", nullable: false),
                    Currency = table.Column<string>(type: "text", nullable: true),
                    ValueDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    MaturityDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FirstSettlementDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastAmortizationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CurrentCarryingValue = table.Column<decimal>(type: "numeric", nullable: false),
                    Portfolio_Type_Category = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SecurityAmortization", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SecurityAmortizationProcessing",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SecurityName = table.Column<string>(type: "text", nullable: true),
                    Consideration = table.Column<decimal>(type: "numeric", nullable: false),
                    FaceValue = table.Column<decimal>(type: "numeric", nullable: false),
                    PurchasePrice = table.Column<decimal>(type: "numeric", nullable: false),
                    Price = table.Column<decimal>(type: "numeric", nullable: false),
                    DailyAmortizationAmount = table.Column<decimal>(type: "numeric", nullable: false),
                    CouponRate = table.Column<decimal>(type: "numeric", nullable: false),
                    TotalDiscount = table.Column<decimal>(type: "numeric", nullable: false),
                    Request = table.Column<string>(type: "text", nullable: true),
                    Response = table.Column<string>(type: "text", nullable: true),
                    Message = table.Column<string>(type: "text", nullable: true),
                    MaturityDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PurchaseDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastAmortizationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SecurityAmortizationProcessing", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SecurityBookingActivityLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SecurityBookingId = table.Column<Guid>(type: "uuid", nullable: true),
                    SecurityBookingRequestId = table.Column<Guid>(type: "uuid", nullable: true),
                    Description = table.Column<string>(type: "text", nullable: true),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
                    Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved_By = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SecurityBookingActivityLogs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SecurityBookingRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Request = table.Column<string>(type: "text", nullable: true),
                    RequestType = table.Column<int>(type: "integer", nullable: false),
                    InitiatorId = table.Column<Guid>(type: "uuid", nullable: false),
                    InitiatorName = table.Column<string>(type: "text", nullable: true),
                    RequestStatus = table.Column<int>(type: "integer", nullable: false),
                    MetaInfo = table.Column<string>(type: "text", nullable: true),
                    LastComment = table.Column<string>(type: "text", nullable: true),
                    RecentlyUpdated = table.Column<bool>(type: "boolean", nullable: false),
                    RecentlyUpdatedMeta = table.Column<string>(type: "text", nullable: true),
                    Reason = table.Column<string>(type: "text", nullable: true),
                    SecurityBookingId = table.Column<Guid>(type: "uuid", nullable: true),
                    BookingTransactionType = table.Column<int>(type: "integer", nullable: false),
                    JournalPostingReference = table.Column<string>(type: "text", nullable: true),
                    BuyConsideration = table.Column<decimal>(type: "numeric", nullable: true),
                    SellConsideration = table.Column<decimal>(type: "numeric", nullable: true),
                    BuyCounterParty = table.Column<string>(type: "text", nullable: true),
                    SellCounterParty = table.Column<string>(type: "text", nullable: true),
                    BuyPrice = table.Column<decimal>(type: "numeric", nullable: true),
                    SellPrice = table.Column<decimal>(type: "numeric", nullable: true),
                    BuyYield = table.Column<decimal>(type: "numeric", nullable: true),
                    SellYield = table.Column<decimal>(type: "numeric", nullable: true),
                    NetSettlement = table.Column<decimal>(type: "numeric", nullable: true),
                    BuyDiscountRate = table.Column<decimal>(type: "numeric", nullable: true),
                    SellDiscountRate = table.Column<decimal>(type: "numeric", nullable: true),
                    Commission = table.Column<decimal>(type: "numeric", nullable: true),
                    SECAndFMDQCharges = table.Column<decimal>(type: "numeric", nullable: true),
                    BulkUploadId = table.Column<Guid>(type: "uuid", nullable: true),
                    BulkUploadSequence = table.Column<int>(type: "integer", nullable: true),
                    BulkUploadTotalCount = table.Column<int>(type: "integer", nullable: true),
                    Tenor = table.Column<int>(type: "integer", nullable: false),
                    Rate = table.Column<decimal>(type: "numeric", nullable: false),
                    HoldingPeriod = table.Column<int>(type: "integer", nullable: false),
                    CustodyChargeRate = table.Column<decimal>(type: "numeric", nullable: true),
                    CustodyChargeMetaInfo = table.Column<string>(type: "text", nullable: true),
                    TakeCustodyCharge = table.Column<bool>(type: "boolean", nullable: false),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
                    Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved_By = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SecurityBookingRequests", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SecurityBookings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    SecurityName = table.Column<string>(type: "text", nullable: true),
                    SecurityCode = table.Column<string>(type: "text", nullable: true),
                    BookingType = table.Column<int>(type: "integer", nullable: false),
                    Portfolio_Type_Category = table.Column<int>(type: "integer", nullable: false),
                    Portfolio_Type_Sub_Category = table.Column<int>(type: "integer", nullable: false),
                    TradeDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ValueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Depository = table.Column<string>(type: "text", nullable: true),
                    FaceValue = table.Column<decimal>(type: "numeric", nullable: false),
                    Price = table.Column<decimal>(type: "numeric", nullable: false),
                    Narration = table.Column<string>(type: "text", nullable: true),
                    Consideration = table.Column<decimal>(type: "numeric", nullable: false),
                    RedemptionApprovalStatus = table.Column<int>(type: "integer", nullable: false),
                    Tenor = table.Column<int>(type: "integer", nullable: false),
                    Rate = table.Column<decimal>(type: "numeric", nullable: false),
                    HoldingPeriod = table.Column<int>(type: "integer", nullable: false),
                    CustomerPortfolioId = table.Column<Guid>(type: "uuid", nullable: true),
                    SubAccountId = table.Column<Guid>(type: "uuid", nullable: true),
                    SubPortfolioId = table.Column<Guid>(type: "uuid", nullable: true),
                    CounterPartyId = table.Column<string>(type: "text", nullable: true),
                    CounterPartyName = table.Column<string>(type: "text", nullable: true),
                    BuyConsideration = table.Column<decimal>(type: "numeric", nullable: true),
                    SellConsideration = table.Column<decimal>(type: "numeric", nullable: true),
                    BuyCounterParty = table.Column<string>(type: "text", nullable: true),
                    SellCounterParty = table.Column<string>(type: "text", nullable: true),
                    BuyPrice = table.Column<decimal>(type: "numeric", nullable: true),
                    SellPrice = table.Column<decimal>(type: "numeric", nullable: true),
                    BuyYield = table.Column<decimal>(type: "numeric", nullable: true),
                    SellYield = table.Column<decimal>(type: "numeric", nullable: true),
                    NetSettlement = table.Column<decimal>(type: "numeric", nullable: true),
                    BuyDiscountRate = table.Column<decimal>(type: "numeric", nullable: true),
                    SellDiscountRate = table.Column<decimal>(type: "numeric", nullable: true),
                    Position = table.Column<decimal>(type: "numeric", nullable: false),
                    DirtyPrice = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    AccruedInterest = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    Yield = table.Column<decimal>(type: "numeric(18,4)", nullable: false),
                    FMDQCharge = table.Column<decimal>(type: "numeric", nullable: true),
                    CustodyFee = table.Column<decimal>(type: "numeric", nullable: true),
                    WithHoldingTax = table.Column<decimal>(type: "numeric", nullable: true),
                    BookingTransactionType = table.Column<int>(type: "integer", nullable: false),
                    RecentlyUpdated = table.Column<bool>(type: "boolean", nullable: false),
                    RecentlyUpdatedMeta = table.Column<string>(type: "text", nullable: true),
                    ProductType = table.Column<int>(type: "integer", nullable: false),
                    SecurityBookingRequestId = table.Column<Guid>(type: "uuid", nullable: true),
                    Issuer = table.Column<string>(type: "text", nullable: true),
                    Discount_Premium = table.Column<decimal>(type: "numeric", nullable: false),
                    MaturityDate = table.Column<DateOnly>(type: "date", nullable: false),
                    RedemptionAmount = table.Column<decimal>(type: "numeric", nullable: false),
                    Mtm_Adjustment_Amount = table.Column<decimal>(type: "numeric", nullable: false),
                    DiscountRate = table.Column<decimal>(type: "numeric", nullable: true),
                    DiscountValue = table.Column<decimal>(type: "numeric", nullable: true),
                    Commission = table.Column<decimal>(type: "numeric", nullable: true),
                    Currency = table.Column<string>(type: "text", nullable: true),
                    CustodyChargeRate = table.Column<decimal>(type: "numeric", nullable: true),
                    CustodyChargeMetaInfo = table.Column<string>(type: "text", nullable: true),
                    TakeCustodyCharge = table.Column<bool>(type: "boolean", nullable: false),
                    SecAndFMDQCharge = table.Column<decimal>(type: "numeric", nullable: true),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
                    Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved_By = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SecurityBookings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SecurityMaturityEodJobs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    SecurityBookingId = table.Column<Guid>(type: "uuid", nullable: false),
                    InstrumentName = table.Column<string>(type: "text", nullable: true),
                    SecurityName = table.Column<string>(type: "text", nullable: true),
                    MaturityDate = table.Column<DateOnly>(type: "date", nullable: false),
                    FaceValue = table.Column<decimal>(type: "numeric", nullable: false),
                    CBN_NostroAccount = table.Column<string>(type: "text", nullable: true),
                    FaceValueAccount = table.Column<string>(type: "text", nullable: true),
                    NewInvestmentAccount = table.Column<string>(type: "text", nullable: true),
                    Category = table.Column<int>(type: "integer", nullable: false),
                    Currency = table.Column<string>(type: "text", nullable: true),
                    JournalPayload = table.Column<string>(type: "text", nullable: true),
                    JournalResponse = table.Column<string>(type: "text", nullable: true),
                    TransactionReference = table.Column<string>(type: "text", nullable: true),
                    IsSuccessful = table.Column<bool>(type: "boolean", nullable: false),
                    Remarks = table.Column<string>(type: "text", nullable: true),
                    FailureReason = table.Column<string>(type: "text", nullable: true),
                    RetryCount = table.Column<int>(type: "integer", nullable: false),
                    IsFinalFailure = table.Column<bool>(type: "boolean", nullable: false),
                    EocRequestModel = table.Column<string>(type: "text", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
                    Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved_By = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SecurityMaturityEodJobs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SecurityTransactions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SecurityBookingId = table.Column<Guid>(type: "uuid", nullable: false),
                    SecurityBookingRequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    TradeDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ValueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    FaceValue = table.Column<decimal>(type: "numeric", nullable: false),
                    Price = table.Column<decimal>(type: "numeric", nullable: false),
                    Consideration = table.Column<decimal>(type: "numeric", nullable: false),
                    DirtyPrice = table.Column<decimal>(type: "numeric", nullable: false),
                    AccruedInterest = table.Column<decimal>(type: "numeric", nullable: false),
                    Yield = table.Column<decimal>(type: "numeric", nullable: false),
                    FMDQCharge = table.Column<decimal>(type: "numeric", nullable: true),
                    CustodyFee = table.Column<decimal>(type: "numeric", nullable: true),
                    WithHoldingTax = table.Column<decimal>(type: "numeric", nullable: true),
                    BookingType = table.Column<int>(type: "integer", nullable: false),
                    BookingTransactionType = table.Column<int>(type: "integer", nullable: false),
                    CustomerTransactionType = table.Column<int>(type: "integer", nullable: true),
                    TransactionType = table.Column<int>(type: "integer", nullable: true),
                    SecurityName = table.Column<string>(type: "text", nullable: true),
                    SecurityCode = table.Column<string>(type: "text", nullable: true),
                    OwnerId = table.Column<string>(type: "text", nullable: true),
                    CustomerPortfolioId = table.Column<string>(type: "text", nullable: true),
                    SubAccountId = table.Column<string>(type: "text", nullable: true),
                    CouponRate = table.Column<decimal>(type: "numeric", nullable: false),
                    Currency = table.Column<string>(type: "text", nullable: true),
                    Discount_Premium = table.Column<decimal>(type: "numeric", nullable: false),
                    Mtm_Adjustment_Amount = table.Column<decimal>(type: "numeric", nullable: false),
                    JournalPayload = table.Column<string>(type: "text", nullable: true),
                    JournalResponse = table.Column<string>(type: "text", nullable: true),
                    JournalPostingReference = table.Column<string>(type: "text", nullable: true),
                    Commission = table.Column<decimal>(type: "numeric", nullable: false),
                    TradeDirection = table.Column<int>(type: "integer", nullable: true),
                    BuyCounterParty = table.Column<string>(type: "text", nullable: true),
                    SellCounterParty = table.Column<string>(type: "text", nullable: true),
                    BuyConsideration = table.Column<decimal>(type: "numeric", nullable: false),
                    SellConsideration = table.Column<decimal>(type: "numeric", nullable: false),
                    BuyPrice = table.Column<decimal>(type: "numeric", nullable: true),
                    SellPrice = table.Column<decimal>(type: "numeric", nullable: true),
                    BuyYield = table.Column<decimal>(type: "numeric", nullable: true),
                    SellYield = table.Column<decimal>(type: "numeric", nullable: true),
                    NetSettlement = table.Column<decimal>(type: "numeric", nullable: true),
                    BuyDiscountRate = table.Column<decimal>(type: "numeric", nullable: true),
                    SellDiscountRate = table.Column<decimal>(type: "numeric", nullable: true),
                    TransactionId = table.Column<string>(type: "text", nullable: true),
                    DestinationCasaAccount = table.Column<string>(type: "text", nullable: true),
                    Narration = table.Column<string>(type: "text", nullable: true),
                    IsCompleted = table.Column<bool>(type: "boolean", nullable: false),
                    IsJournalPosted = table.Column<bool>(type: "boolean", nullable: false),
                    Position = table.Column<decimal>(type: "numeric", nullable: false),
                    SecAndFMDQCharge = table.Column<decimal>(type: "numeric", nullable: true),
                    CommissionJournalRemarks = table.Column<string>(type: "text", nullable: true),
                    CommissionDebitNarration = table.Column<string>(type: "text", nullable: true),
                    CommissionCreditNarration = table.Column<string>(type: "text", nullable: true),
                    FmdqJournalRemarks = table.Column<string>(type: "text", nullable: true),
                    FmdqDebitNarration = table.Column<string>(type: "text", nullable: true),
                    FmdqCreditNarration = table.Column<string>(type: "text", nullable: true),
                    ConsiderationJournalRemarks = table.Column<string>(type: "text", nullable: true),
                    ConsiderationDebitNarration = table.Column<string>(type: "text", nullable: true),
                    ConsiderationCreditNarration = table.Column<string>(type: "text", nullable: true),
                    SecAndFmdqJournalRemarks = table.Column<string>(type: "text", nullable: true),
                    SecAndFmdqDebitNarration = table.Column<string>(type: "text", nullable: true),
                    SecAndFmdqCreditNarration = table.Column<string>(type: "text", nullable: true),
                    CustomerAccountNumber = table.Column<string>(type: "text", nullable: true),
                    BankInternalAccount = table.Column<string>(type: "text", nullable: true),
                    BankCommissionAccount = table.Column<string>(type: "text", nullable: true),
                    BankFmdqAccount = table.Column<string>(type: "text", nullable: true),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
                    Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved_By = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SecurityTransactions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SubAccountRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerName = table.Column<string>(type: "text", nullable: true),
                    CustomerId = table.Column<string>(type: "text", nullable: true),
                    Request = table.Column<string>(type: "text", nullable: true),
                    RequestType = table.Column<int>(type: "integer", nullable: false),
                    InitiatorId = table.Column<Guid>(type: "uuid", nullable: false),
                    InitiatorName = table.Column<string>(type: "text", nullable: true),
                    ReviewerName = table.Column<string>(type: "text", nullable: true),
                    RequestStatus = table.Column<int>(type: "integer", nullable: false),
                    MetaInfo = table.Column<string>(type: "text", nullable: true),
                    LastComment = table.Column<string>(type: "text", nullable: true),
                    CustomerPortfolioId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecentlyUpdated = table.Column<bool>(type: "boolean", nullable: false),
                    RecentlyUpdatedMeta = table.Column<string>(type: "text", nullable: true),
                    Reason = table.Column<string>(type: "text", nullable: true),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<string>(type: "text", nullable: true),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
                    Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved_By = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SubAccountRequests", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SubAccounts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: true),
                    Description = table.Column<string>(type: "text", nullable: true),
                    CustomerPortfolioId = table.Column<Guid>(type: "uuid", nullable: true),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Currency = table.Column<string>(type: "text", nullable: true),
                    Amount = table.Column<decimal>(type: "numeric", nullable: false),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
                    Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved_By = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SubAccounts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SubPortfolios",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: true),
                    Code = table.Column<string>(type: "text", nullable: true),
                    Classification = table.Column<int>(type: "integer", nullable: false),
                    Currency = table.Column<string>(type: "text", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: true),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
                    Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved_By = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SubPortfolios", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PortfolioCategoryActivityLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: true),
                    PortfolioCategoryRequestId = table.Column<Guid>(type: "uuid", nullable: true),
                    PortfolioCategoryId = table.Column<Guid>(type: "uuid", nullable: true),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
                    Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved_By = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PortfolioCategoryActivityLogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PortfolioCategoryActivityLogs_PortfolioCategories_Portfolio~",
                        column: x => x.PortfolioCategoryId,
                        principalTable: "PortfolioCategories",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_PortfolioCategoryActivityLogs_PortfolioCategoryRequests_Por~",
                        column: x => x.PortfolioCategoryRequestId,
                        principalTable: "PortfolioCategoryRequests",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ProductActivityLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: true),
                    ProductRequestId = table.Column<Guid>(type: "uuid", nullable: true),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: true),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
                    Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved_By = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductActivityLogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProductActivityLogs_ProductRequests_ProductRequestId",
                        column: x => x.ProductRequestId,
                        principalTable: "ProductRequests",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ProductActivityLogs_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "CorporateCoupons",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SecurityBookingId = table.Column<Guid>(type: "uuid", nullable: false),
                    Portfolio_Type_Category = table.Column<int>(type: "integer", nullable: false),
                    Security = table.Column<string>(type: "text", nullable: true),
                    Position = table.Column<decimal>(type: "numeric", nullable: false),
                    AmountDue = table.Column<decimal>(type: "numeric", nullable: false),
                    CouponDate = table.Column<DateOnly>(type: "date", nullable: false),
                    CouponApprovalStatus = table.Column<int>(type: "integer", nullable: false),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
                    Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved_By = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CorporateCoupons", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CorporateCoupons_SecurityBookings_SecurityBookingId",
                        column: x => x.SecurityBookingId,
                        principalTable: "SecurityBookings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CouponSchedules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SecurityBookingId = table.Column<Guid>(type: "uuid", nullable: false),
                    Portfolio_Type_Category = table.Column<int>(type: "integer", nullable: false),
                    CouponDate = table.Column<DateOnly>(type: "date", nullable: false),
                    SecurityCode = table.Column<string>(type: "text", nullable: true),
                    CouponRate = table.Column<decimal>(type: "numeric", nullable: false),
                    CouponFrequency = table.Column<int>(type: "integer", nullable: false),
                    DayCountBasis = table.Column<int>(type: "integer", nullable: false),
                    IsProcessed = table.Column<bool>(type: "boolean", nullable: false),
                    ProcessedDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ProcessingStatus = table.Column<int>(type: "integer", nullable: false),
                    ErrorMessage = table.Column<string>(type: "text", nullable: true),
                    SuccessfulPayments = table.Column<int>(type: "integer", nullable: false),
                    FailedPayments = table.Column<int>(type: "integer", nullable: false),
                    ProcessedAmount = table.Column<decimal>(type: "numeric", nullable: true),
                    RetryCount = table.Column<int>(type: "integer", nullable: false),
                    Currency = table.Column<string>(type: "text", nullable: true),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
                    Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved_By = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CouponSchedules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CouponSchedules_SecurityBookings_SecurityBookingId",
                        column: x => x.SecurityBookingId,
                        principalTable: "SecurityBookings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CustomerCoupons",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SecurityBookingId = table.Column<Guid>(type: "uuid", nullable: false),
                    Security = table.Column<string>(type: "text", nullable: true),
                    Position = table.Column<decimal>(type: "numeric", nullable: false),
                    AmountDue = table.Column<decimal>(type: "numeric", nullable: false),
                    CouponDate = table.Column<DateOnly>(type: "date", nullable: false),
                    CouponApprovalStatus = table.Column<int>(type: "integer", nullable: false),
                    PortfolioId = table.Column<Guid>(type: "uuid", nullable: false),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
                    Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved_By = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerCoupons", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CustomerCoupons_SecurityBookings_SecurityBookingId",
                        column: x => x.SecurityBookingId,
                        principalTable: "SecurityBookings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CustomerSecurityBookings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SecurityBookingId = table.Column<Guid>(type: "uuid", nullable: false),
                    Position = table.Column<decimal>(type: "numeric", nullable: false),
                    CustomerPortfolioId = table.Column<Guid>(type: "uuid", nullable: false),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
                    Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved_By = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerSecurityBookings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CustomerSecurityBookings_CustomerPortfolios_CustomerPortfol~",
                        column: x => x.CustomerPortfolioId,
                        principalTable: "CustomerPortfolios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CustomerSecurityBookings_SecurityBookings_SecurityBookingId",
                        column: x => x.SecurityBookingId,
                        principalTable: "SecurityBookings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CorporateCoupons_SecurityBookingId",
                table: "CorporateCoupons",
                column: "SecurityBookingId");

            migrationBuilder.CreateIndex(
                name: "IX_CouponSchedules_SecurityBookingId",
                table: "CouponSchedules",
                column: "SecurityBookingId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerCoupons_SecurityBookingId",
                table: "CustomerCoupons",
                column: "SecurityBookingId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerPortfolios_AccountName",
                table: "CustomerPortfolios",
                column: "AccountName");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerSecurityBookings_CustomerPortfolioId",
                table: "CustomerSecurityBookings",
                column: "CustomerPortfolioId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerSecurityBookings_SecurityBookingId",
                table: "CustomerSecurityBookings",
                column: "SecurityBookingId");

            migrationBuilder.CreateIndex(
                name: "IX_PortfolioCategoryActivityLogs_PortfolioCategoryId",
                table: "PortfolioCategoryActivityLogs",
                column: "PortfolioCategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_PortfolioCategoryActivityLogs_PortfolioCategoryRequestId",
                table: "PortfolioCategoryActivityLogs",
                column: "PortfolioCategoryRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductActivityLogs_ProductId",
                table: "ProductActivityLogs",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductActivityLogs_ProductRequestId",
                table: "ProductActivityLogs",
                column: "ProductRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_Products_Created_At",
                table: "Products",
                column: "Created_At");

            migrationBuilder.CreateIndex(
                name: "IX_Products_SecurityCode",
                table: "Products",
                column: "SecurityCode");

            migrationBuilder.CreateIndex(
                name: "IX_Products_SecurityName",
                table: "Products",
                column: "SecurityName");

            migrationBuilder.CreateIndex(
                name: "IX_SecurityBookingRequests_Created_At",
                table: "SecurityBookingRequests",
                column: "Created_At");

            migrationBuilder.CreateIndex(
                name: "IX_SecurityBookingRequests_Created_By",
                table: "SecurityBookingRequests",
                column: "Created_By");

            migrationBuilder.CreateIndex(
                name: "IX_SecurityBookingRequests_Request",
                table: "SecurityBookingRequests",
                column: "Request");

            migrationBuilder.CreateIndex(
                name: "IX_SecurityBookings_Created_At",
                table: "SecurityBookings",
                column: "Created_At");

            migrationBuilder.CreateIndex(
                name: "IX_SecurityBookings_Created_By",
                table: "SecurityBookings",
                column: "Created_By");

            migrationBuilder.CreateIndex(
                name: "IX_SecurityBookings_SecurityCode",
                table: "SecurityBookings",
                column: "SecurityCode");

            migrationBuilder.CreateIndex(
                name: "IX_SecurityBookings_SecurityName",
                table: "SecurityBookings",
                column: "SecurityName");

            migrationBuilder.CreateIndex(
                name: "IX_SubPortfolios_Classification",
                table: "SubPortfolios",
                column: "Classification");

            migrationBuilder.CreateIndex(
                name: "IX_SubPortfolios_Code",
                table: "SubPortfolios",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SubPortfolios_Currency",
                table: "SubPortfolios",
                column: "Currency");

            migrationBuilder.CreateIndex(
                name: "IX_SubPortfolios_Status",
                table: "SubPortfolios",
                column: "Status");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CorporateCoupons");

            migrationBuilder.DropTable(
                name: "CouponPayments");

            migrationBuilder.DropTable(
                name: "CouponSchedules");

            migrationBuilder.DropTable(
                name: "CustomerCouponRequests");

            migrationBuilder.DropTable(
                name: "CustomerCoupons");

            migrationBuilder.DropTable(
                name: "CustomerMaturityRequests");

            migrationBuilder.DropTable(
                name: "CustomerPortfolioRequests");

            migrationBuilder.DropTable(
                name: "CustomerSecurityBookings");

            migrationBuilder.DropTable(
                name: "InterestAccruals");

            migrationBuilder.DropTable(
                name: "MarketDataSnapshots");

            migrationBuilder.DropTable(
                name: "MarkToMarketInstruments");

            migrationBuilder.DropTable(
                name: "MarkToMarketRequests");

            migrationBuilder.DropTable(
                name: "PledgeInstruments");

            migrationBuilder.DropTable(
                name: "PortfolioCategoryActivityLogs");

            migrationBuilder.DropTable(
                name: "ProductActivityLogs");

            migrationBuilder.DropTable(
                name: "SecurityAmortization");

            migrationBuilder.DropTable(
                name: "SecurityAmortizationProcessing");

            migrationBuilder.DropTable(
                name: "SecurityBookingActivityLogs");

            migrationBuilder.DropTable(
                name: "SecurityBookingRequests");

            migrationBuilder.DropTable(
                name: "SecurityMaturityEodJobs");

            migrationBuilder.DropTable(
                name: "SecurityTransactions");

            migrationBuilder.DropTable(
                name: "SubAccountRequests");

            migrationBuilder.DropTable(
                name: "SubAccounts");

            migrationBuilder.DropTable(
                name: "SubPortfolios");

            migrationBuilder.DropTable(
                name: "CustomerPortfolios");

            migrationBuilder.DropTable(
                name: "SecurityBookings");

            migrationBuilder.DropTable(
                name: "PortfolioCategories");

            migrationBuilder.DropTable(
                name: "PortfolioCategoryRequests");

            migrationBuilder.DropTable(
                name: "ProductRequests");

            migrationBuilder.DropTable(
                name: "Products");
        }
    }
}
