using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddMaturityColumnsToSecurityMaturityEodJob : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SecurityTransactions_OciRecycled",
                table: "SecurityTransactions");

            migrationBuilder.DropIndex(
                name: "IX_CouponAccrualAndAmortizationEods_AccrualDate",
                table: "CouponAccrualAndAmortizationEods");

            migrationBuilder.DropIndex(
                name: "IX_CouponAccrualAndAmortizationEods_BookingId_AccrualDate",
                table: "CouponAccrualAndAmortizationEods");

            migrationBuilder.AddColumn<decimal>(
                name: "BookValue",
                table: "SecurityMaturityEodJobs",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "ISIN",
                table: "SecurityMaturityEodJobs",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaturityProcessingStatus",
                table: "SecurityMaturityEodJobs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "PrincipalRedeemed",
                table: "SecurityMaturityEodJobs",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateOnly>(
                name: "SettlementDate",
                table: "SecurityMaturityEodJobs",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            migrationBuilder.AddColumn<Guid>(
                name: "SubPortfolioId",
                table: "SecurityMaturityEodJobs",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaturityProcessingStatus",
                table: "SecurityBookings",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BookValue",
                table: "SecurityMaturityEodJobs");

            migrationBuilder.DropColumn(
                name: "ISIN",
                table: "SecurityMaturityEodJobs");

            migrationBuilder.DropColumn(
                name: "MaturityProcessingStatus",
                table: "SecurityMaturityEodJobs");

            migrationBuilder.DropColumn(
                name: "PrincipalRedeemed",
                table: "SecurityMaturityEodJobs");

            migrationBuilder.DropColumn(
                name: "SettlementDate",
                table: "SecurityMaturityEodJobs");

            migrationBuilder.DropColumn(
                name: "SubPortfolioId",
                table: "SecurityMaturityEodJobs");

            migrationBuilder.DropColumn(
                name: "MaturityProcessingStatus",
                table: "SecurityBookings");

            migrationBuilder.CreateIndex(
                name: "IX_SecurityTransactions_OciRecycled",
                table: "SecurityTransactions",
                column: "OciRecycled");

            migrationBuilder.CreateIndex(
                name: "IX_CouponAccrualAndAmortizationEods_AccrualDate",
                table: "CouponAccrualAndAmortizationEods",
                column: "AccrualDate");

            migrationBuilder.CreateIndex(
                name: "IX_CouponAccrualAndAmortizationEods_BookingId_AccrualDate",
                table: "CouponAccrualAndAmortizationEods",
                columns: new[] { "SecurityBookingId", "AccrualDate" });
        }
    }
}
