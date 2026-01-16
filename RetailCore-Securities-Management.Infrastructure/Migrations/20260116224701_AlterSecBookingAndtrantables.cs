using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AlterSecBookingAndtrantables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsSettlementSuccessful",
                table: "SecurityTransactions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "SettlementAttemptedAt",
                table: "SecurityTransactions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SettlementErrorMessage",
                table: "SecurityTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SettlementReference",
                table: "SecurityTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsSettlementFinalized",
                table: "SecurityBookings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "SettlementBatchId",
                table: "SecurityBookings",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SettlementRemark",
                table: "SecurityBookings",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsSettlementSuccessful",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "SettlementAttemptedAt",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "SettlementErrorMessage",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "SettlementReference",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "IsSettlementFinalized",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "SettlementBatchId",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "SettlementRemark",
                table: "SecurityBookings");
        }
    }
}
