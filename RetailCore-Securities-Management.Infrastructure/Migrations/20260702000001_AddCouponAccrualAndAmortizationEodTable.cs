using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(SecurityDbContext))]
    [Migration("20260702000001_AddCouponAccrualAndAmortizationEodTable")]
    public partial class AddCouponAccrualAndAmortizationEodTable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CouponAccrualAndAmortizationEods",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SecurityBookingId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccrualDate = table.Column<DateOnly>(type: "date", nullable: false),
                    OpeningBookValue = table.Column<decimal>(type: "numeric", nullable: false),
                    DailyCouponAccrual = table.Column<decimal>(type: "numeric", nullable: false),
                    DailyEirInterest = table.Column<decimal>(type: "numeric", nullable: false),
                    DailyAmortization = table.Column<decimal>(type: "numeric", nullable: false),
                    ClosingBookValue = table.Column<decimal>(type: "numeric", nullable: false),
                    Currency = table.Column<string>(type: "text", nullable: true),
                    CouponAccrualJournalRequest = table.Column<string>(type: "text", nullable: true),
                    CouponAccrualJournalResponse = table.Column<string>(type: "text", nullable: true),
                    AmortizationJournalPosted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    AmortizationJournalRequest = table.Column<string>(type: "text", nullable: true),
                    AmortizationJournalResponse = table.Column<string>(type: "text", nullable: true),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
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
                    table.PrimaryKey("PK_CouponAccrualAndAmortizationEods", x => x.Id);
                });

            // Composite index for the idempotency check: SecurityBookingId + AccrualDate
            migrationBuilder.CreateIndex(
                name: "IX_CouponAccrualAndAmortizationEods_BookingId_AccrualDate",
                table: "CouponAccrualAndAmortizationEods",
                columns: new[] { "SecurityBookingId", "AccrualDate" });

            migrationBuilder.CreateIndex(
                name: "IX_CouponAccrualAndAmortizationEods_AccrualDate",
                table: "CouponAccrualAndAmortizationEods",
                column: "AccrualDate");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "CouponAccrualAndAmortizationEods");
        }
    }
}
