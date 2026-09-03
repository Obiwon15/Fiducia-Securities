using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSnapshotAndFreezeTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BusinessDateFreezes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RunId = table.Column<Guid>(type: "uuid", nullable: false),
                    BatchId = table.Column<string>(type: "text", nullable: true),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    SnapshotVersion = table.Column<int>(type: "integer", nullable: false),
                    SnapshotStatus = table.Column<int>(type: "integer", nullable: false),
                    FreezeStatus = table.Column<int>(type: "integer", nullable: false),
                    BusinessDateStatus = table.Column<int>(type: "integer", nullable: false),
                    EirRecomputeCompleted = table.Column<bool>(type: "boolean", nullable: false),
                    InterestEngineCompleted = table.Column<bool>(type: "boolean", nullable: false),
                    CouponPaymentCompletedOrSkipped = table.Column<bool>(type: "boolean", nullable: false),
                    ValuationCompletedOrNotApplicable = table.Column<bool>(type: "boolean", nullable: false),
                    OciRecyclingCompletedOrNotApplicable = table.Column<bool>(type: "boolean", nullable: false),
                    ImpairmentCompletedOrNotApplicable = table.Column<bool>(type: "boolean", nullable: false),
                    MaturityCompletedOrSkipped = table.Column<bool>(type: "boolean", nullable: false),
                    BlockingExceptions = table.Column<string>(type: "text", nullable: true),
                    NonBlockingExceptions = table.Column<string>(type: "text", nullable: true),
                    AccountingEntriesBalanced = table.Column<bool>(type: "boolean", nullable: false),
                    PositionToPortfolioReconciled = table.Column<bool>(type: "boolean", nullable: false),
                    PositionToSubPortfolioReconciled = table.Column<bool>(type: "boolean", nullable: false),
                    ReconciliationDetails = table.Column<string>(type: "text", nullable: true),
                    PositionSnapshotCount = table.Column<int>(type: "integer", nullable: false),
                    PortfolioSnapshotCount = table.Column<int>(type: "integer", nullable: false),
                    SubPortfolioSnapshotCount = table.Column<int>(type: "integer", nullable: false),
                    GlSnapshotCount = table.Column<int>(type: "integer", nullable: false),
                    FrozenAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    FrozenBy = table.Column<string>(type: "text", nullable: true),
                    FailureReason = table.Column<string>(type: "text", nullable: true),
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
                    table.PrimaryKey("PK_BusinessDateFreezes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "GlAccountSnapshots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RunId = table.Column<Guid>(type: "uuid", nullable: false),
                    BatchId = table.Column<string>(type: "text", nullable: true),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    SnapshotVersion = table.Column<int>(type: "integer", nullable: false),
                    GlAccountNumber = table.Column<string>(type: "text", nullable: true),
                    GlAccountLabel = table.Column<string>(type: "text", nullable: true),
                    TotalDebitsToday = table.Column<decimal>(type: "numeric", nullable: false),
                    TotalCreditsToday = table.Column<decimal>(type: "numeric", nullable: false),
                    PostingCount = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("PK_GlAccountSnapshots", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PortfolioSnapshots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RunId = table.Column<Guid>(type: "uuid", nullable: false),
                    BatchId = table.Column<string>(type: "text", nullable: true),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    SnapshotVersion = table.Column<int>(type: "integer", nullable: false),
                    Portfolio = table.Column<int>(type: "integer", nullable: false),
                    Currency = table.Column<string>(type: "text", nullable: true),
                    OpeningFaceValue = table.Column<decimal>(type: "numeric", nullable: false),
                    ClosingFaceValue = table.Column<decimal>(type: "numeric", nullable: false),
                    OpeningBookValue = table.Column<decimal>(type: "numeric", nullable: false),
                    ClosingBookValue = table.Column<decimal>(type: "numeric", nullable: false),
                    OpeningMarketValue = table.Column<decimal>(type: "numeric", nullable: false),
                    ClosingMarketValue = table.Column<decimal>(type: "numeric", nullable: false),
                    TotalAccruedCoupon = table.Column<decimal>(type: "numeric", nullable: false),
                    TotalCouponReceivable = table.Column<decimal>(type: "numeric", nullable: false),
                    TotalCouponReceivedToday = table.Column<decimal>(type: "numeric", nullable: false),
                    TotalEirInterest = table.Column<decimal>(type: "numeric", nullable: false),
                    TotalPremiumAmortized = table.Column<decimal>(type: "numeric", nullable: false),
                    TotalFairValueGainLoss = table.Column<decimal>(type: "numeric", nullable: false),
                    TotalOciBalance = table.Column<decimal>(type: "numeric", nullable: false),
                    TotalEclBalance = table.Column<decimal>(type: "numeric", nullable: false),
                    TotalPositions = table.Column<int>(type: "integer", nullable: false),
                    WeightedAverageEIR = table.Column<decimal>(type: "numeric", nullable: false),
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
                    table.PrimaryKey("PK_PortfolioSnapshots", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PositionSnapshots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RunId = table.Column<Guid>(type: "uuid", nullable: false),
                    BatchId = table.Column<string>(type: "text", nullable: true),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    SnapshotVersion = table.Column<int>(type: "integer", nullable: false),
                    SecurityBookingId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    ISIN = table.Column<string>(type: "text", nullable: true),
                    InstrumentName = table.Column<string>(type: "text", nullable: true),
                    InstrumentType = table.Column<int>(type: "integer", nullable: false),
                    Issuer = table.Column<string>(type: "text", nullable: true),
                    Portfolio = table.Column<int>(type: "integer", nullable: false),
                    SubPortfolioId = table.Column<Guid>(type: "uuid", nullable: true),
                    Currency = table.Column<string>(type: "text", nullable: true),
                    BranchOrBookingEntity = table.Column<string>(type: "text", nullable: true),
                    CustomerId = table.Column<string>(type: "text", nullable: true),
                    DealerOrTradeReference = table.Column<string>(type: "text", nullable: true),
                    OpeningFaceValue = table.Column<decimal>(type: "numeric", nullable: false),
                    PurchasesDuringDay = table.Column<decimal>(type: "numeric", nullable: false),
                    SalesDuringDay = table.Column<decimal>(type: "numeric", nullable: false),
                    MaturedAmountDuringDay = table.Column<decimal>(type: "numeric", nullable: false),
                    ClosingFaceValue = table.Column<decimal>(type: "numeric", nullable: false),
                    OpeningBookValue = table.Column<decimal>(type: "numeric", nullable: false),
                    ClosingBookValue = table.Column<decimal>(type: "numeric", nullable: false),
                    MarketValue = table.Column<decimal>(type: "numeric", nullable: false),
                    CarryingAmount = table.Column<decimal>(type: "numeric", nullable: false),
                    CleanPrice = table.Column<decimal>(type: "numeric", nullable: false),
                    DirtyPrice = table.Column<decimal>(type: "numeric", nullable: false),
                    MarketPriceUsed = table.Column<decimal>(type: "numeric", nullable: false),
                    OpeningAccruedCoupon = table.Column<decimal>(type: "numeric", nullable: false),
                    DailyCouponAccrued = table.Column<decimal>(type: "numeric", nullable: false),
                    CouponReceivedDuringDay = table.Column<decimal>(type: "numeric", nullable: false),
                    ClosingAccruedCoupon = table.Column<decimal>(type: "numeric", nullable: false),
                    CouponReceivable = table.Column<decimal>(type: "numeric", nullable: false),
                    LastCouponDate = table.Column<DateOnly>(type: "date", nullable: true),
                    NextCouponDate = table.Column<DateOnly>(type: "date", nullable: true),
                    CouponRate = table.Column<decimal>(type: "numeric", nullable: false),
                    CouponFrequency = table.Column<int>(type: "integer", nullable: true),
                    DayCountBasis = table.Column<int>(type: "integer", nullable: false),
                    OpeningEIR = table.Column<decimal>(type: "numeric", nullable: false),
                    ClosingEIR = table.Column<decimal>(type: "numeric", nullable: false),
                    WeightedAverageEIRApplied = table.Column<decimal>(type: "numeric", nullable: false),
                    EIRInterestForDay = table.Column<decimal>(type: "numeric", nullable: false),
                    PremiumOpeningBalance = table.Column<decimal>(type: "numeric", nullable: false),
                    PremiumAmortizedForDay = table.Column<decimal>(type: "numeric", nullable: false),
                    PremiumClosingBalance = table.Column<decimal>(type: "numeric", nullable: false),
                    AmortizedCost = table.Column<decimal>(type: "numeric", nullable: false),
                    EffectiveInterestIncome = table.Column<decimal>(type: "numeric", nullable: false),
                    OpeningMarketValue = table.Column<decimal>(type: "numeric", nullable: false),
                    ClosingMarketValue = table.Column<decimal>(type: "numeric", nullable: false),
                    MarketPriceDate = table.Column<DateOnly>(type: "date", nullable: true),
                    FairValueGainLossForDay = table.Column<decimal>(type: "numeric", nullable: false),
                    CumulativeUnrealizedGainLoss = table.Column<decimal>(type: "numeric", nullable: false),
                    ValuationBatchId = table.Column<Guid>(type: "uuid", nullable: true),
                    OpeningOciReserve = table.Column<decimal>(type: "numeric", nullable: false),
                    OciMovementForDay = table.Column<decimal>(type: "numeric", nullable: false),
                    OciRecycledDuringDay = table.Column<decimal>(type: "numeric", nullable: false),
                    ClosingOciReserve = table.Column<decimal>(type: "numeric", nullable: false),
                    OciBatchId = table.Column<string>(type: "text", nullable: true),
                    IsImpairmentApplicable = table.Column<bool>(type: "boolean", nullable: false),
                    OpeningEclBalance = table.Column<decimal>(type: "numeric", nullable: false),
                    EclChargeForDay = table.Column<decimal>(type: "numeric", nullable: false),
                    EclReversalForDay = table.Column<decimal>(type: "numeric", nullable: false),
                    ClosingEclBalance = table.Column<decimal>(type: "numeric", nullable: false),
                    Ifrs9Stage = table.Column<string>(type: "text", nullable: true),
                    ProbabilityOfDefault = table.Column<decimal>(type: "numeric", nullable: true),
                    LossGivenDefault = table.Column<decimal>(type: "numeric", nullable: true),
                    ExposureAtDefault = table.Column<decimal>(type: "numeric", nullable: true),
                    ImpairmentBatchId = table.Column<string>(type: "text", nullable: true),
                    MaturityDate = table.Column<DateOnly>(type: "date", nullable: false),
                    MaturedToday = table.Column<bool>(type: "boolean", nullable: false),
                    PrincipalRedeemedToday = table.Column<decimal>(type: "numeric", nullable: false),
                    CouponReceivedAtMaturity = table.Column<decimal>(type: "numeric", nullable: false),
                    MaturityStatus = table.Column<int>(type: "integer", nullable: false),
                    MaturityBatchId = table.Column<Guid>(type: "uuid", nullable: true),
                    FinalPositionStatus = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("PK_PositionSnapshots", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SubPortfolioSnapshots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RunId = table.Column<Guid>(type: "uuid", nullable: false),
                    BatchId = table.Column<string>(type: "text", nullable: true),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    SnapshotVersion = table.Column<int>(type: "integer", nullable: false),
                    SubPortfolioId = table.Column<Guid>(type: "uuid", nullable: false),
                    SubPortfolioName = table.Column<string>(type: "text", nullable: true),
                    ParentPortfolio = table.Column<int>(type: "integer", nullable: false),
                    Currency = table.Column<string>(type: "text", nullable: true),
                    OpeningFaceValue = table.Column<decimal>(type: "numeric", nullable: false),
                    ClosingFaceValue = table.Column<decimal>(type: "numeric", nullable: false),
                    OpeningBookValue = table.Column<decimal>(type: "numeric", nullable: false),
                    ClosingBookValue = table.Column<decimal>(type: "numeric", nullable: false),
                    OpeningMarketValue = table.Column<decimal>(type: "numeric", nullable: false),
                    ClosingMarketValue = table.Column<decimal>(type: "numeric", nullable: false),
                    AccruedCoupon = table.Column<decimal>(type: "numeric", nullable: false),
                    CouponReceivable = table.Column<decimal>(type: "numeric", nullable: false),
                    CouponReceivedToday = table.Column<decimal>(type: "numeric", nullable: false),
                    EirInterest = table.Column<decimal>(type: "numeric", nullable: false),
                    PremiumAmortization = table.Column<decimal>(type: "numeric", nullable: false),
                    OciBalance = table.Column<decimal>(type: "numeric", nullable: false),
                    EclBalance = table.Column<decimal>(type: "numeric", nullable: false),
                    WeightedAverageEIR = table.Column<decimal>(type: "numeric", nullable: false),
                    PositionCount = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("PK_SubPortfolioSnapshots", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BusinessDateFreezes_BusinessDate",
                table: "BusinessDateFreezes",
                column: "BusinessDate",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BusinessDateFreezes_FreezeStatus",
                table: "BusinessDateFreezes",
                column: "FreezeStatus");

            migrationBuilder.CreateIndex(
                name: "IX_GlAccountSnapshots_BusinessDate",
                table: "GlAccountSnapshots",
                column: "BusinessDate");

            migrationBuilder.CreateIndex(
                name: "IX_GlAccountSnapshots_RunId",
                table: "GlAccountSnapshots",
                column: "RunId");

            migrationBuilder.CreateIndex(
                name: "IX_PortfolioSnapshots_BusinessDate",
                table: "PortfolioSnapshots",
                column: "BusinessDate");

            migrationBuilder.CreateIndex(
                name: "IX_PortfolioSnapshots_Portfolio_BusinessDate",
                table: "PortfolioSnapshots",
                columns: new[] { "Portfolio", "BusinessDate" });

            migrationBuilder.CreateIndex(
                name: "IX_PortfolioSnapshots_RunId",
                table: "PortfolioSnapshots",
                column: "RunId");

            migrationBuilder.CreateIndex(
                name: "IX_PositionSnapshots_BusinessDate",
                table: "PositionSnapshots",
                column: "BusinessDate");

            migrationBuilder.CreateIndex(
                name: "IX_PositionSnapshots_RunId",
                table: "PositionSnapshots",
                column: "RunId");

            migrationBuilder.CreateIndex(
                name: "IX_PositionSnapshots_SecurityBookingId",
                table: "PositionSnapshots",
                column: "SecurityBookingId");

            migrationBuilder.CreateIndex(
                name: "IX_PositionSnapshots_SecurityBookingId_BusinessDate",
                table: "PositionSnapshots",
                columns: new[] { "SecurityBookingId", "BusinessDate" });

            migrationBuilder.CreateIndex(
                name: "IX_SubPortfolioSnapshots_BusinessDate",
                table: "SubPortfolioSnapshots",
                column: "BusinessDate");

            migrationBuilder.CreateIndex(
                name: "IX_SubPortfolioSnapshots_RunId",
                table: "SubPortfolioSnapshots",
                column: "RunId");

            migrationBuilder.CreateIndex(
                name: "IX_SubPortfolioSnapshots_SubPortfolioId_BusinessDate",
                table: "SubPortfolioSnapshots",
                columns: new[] { "SubPortfolioId", "BusinessDate" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BusinessDateFreezes");

            migrationBuilder.DropTable(
                name: "GlAccountSnapshots");

            migrationBuilder.DropTable(
                name: "PortfolioSnapshots");

            migrationBuilder.DropTable(
                name: "PositionSnapshots");

            migrationBuilder.DropTable(
                name: "SubPortfolioSnapshots");
        }
    }
}
