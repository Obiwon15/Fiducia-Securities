using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCouponPaymentEodRecordTable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Add IssuerAmountReceived to CouponSchedules
            migrationBuilder.AddColumn<decimal>(
                name: "IssuerAmountReceived",
                table: "CouponSchedules",
                type: "numeric",
                nullable: true);

            // Create the dedicated audit table
            migrationBuilder.CreateTable(
                name: "CouponPaymentEodRecords",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RunId = table.Column<Guid>(type: "uuid", nullable: false),
                    BatchId = table.Column<string>(type: "text", nullable: true),
                    ProcessingDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ProcessingTimestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CouponScheduleId = table.Column<Guid>(type: "uuid", nullable: false),
                    BookingId = table.Column<Guid>(type: "uuid", nullable: false),
                    InstrumentName = table.Column<string>(type: "text", nullable: true),
                    ISIN = table.Column<string>(type: "text", nullable: true),
                    SecurityCode = table.Column<string>(type: "text", nullable: true),
                    Currency = table.Column<string>(type: "text", nullable: true),
                    Portfolio = table.Column<int>(type: "integer", nullable: false),
                    SubPortfolioId = table.Column<Guid>(type: "uuid", nullable: true),
                    CouponDate = table.Column<DateOnly>(type: "date", nullable: false),
                    CouponDue = table.Column<decimal>(type: "numeric", nullable: false),
                    CouponReceived = table.Column<decimal>(type: "numeric", nullable: false),
                    OutstandingCoupon = table.Column<decimal>(type: "numeric", nullable: false),
                    SettlementAccount = table.Column<string>(type: "text", nullable: true),
                    CouponReceivableAccount = table.Column<string>(type: "text", nullable: true),
                    PaymentScenario = table.Column<int>(type: "integer", nullable: false),
                    PaymentStatus = table.Column<int>(type: "integer", nullable: false),
                    JournalReference = table.Column<string>(type: "text", nullable: true),
                    JournalPayload = table.Column<string>(type: "text", nullable: true),
                    JournalResponse = table.Column<string>(type: "text", nullable: true),
                    ErrorMessage = table.Column<string>(type: "text", nullable: true),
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
                    table.PrimaryKey("PK_CouponPaymentEodRecords", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CouponPaymentEodRecords_BookingId",
                table: "CouponPaymentEodRecords",
                column: "BookingId");

            migrationBuilder.CreateIndex(
                name: "IX_CouponPaymentEodRecords_CouponScheduleId",
                table: "CouponPaymentEodRecords",
                column: "CouponScheduleId");

            migrationBuilder.CreateIndex(
                name: "IX_CouponPaymentEodRecords_ProcessingDate",
                table: "CouponPaymentEodRecords",
                column: "ProcessingDate");

            migrationBuilder.CreateIndex(
                name: "IX_CouponPaymentEodRecords_RunId",
                table: "CouponPaymentEodRecords",
                column: "RunId");

            migrationBuilder.CreateIndex(
                name: "IX_CouponPaymentEodRecords_SecurityCode",
                table: "CouponPaymentEodRecords",
                column: "SecurityCode");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "CouponPaymentEodRecords");

            migrationBuilder.DropColumn(
                name: "IssuerAmountReceived",
                table: "CouponSchedules");
        }
    }
}