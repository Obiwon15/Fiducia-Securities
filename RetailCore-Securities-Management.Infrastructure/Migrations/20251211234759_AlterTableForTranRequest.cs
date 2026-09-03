using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AlterTableForTranRequest : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsFutureTransaction",
                table: "SecurityTransactions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateOnly>(
                name: "SettleDate",
                table: "SecurityTransactions",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            migrationBuilder.AddColumn<int>(
                name: "SettlementStatus",
                table: "SecurityTransactions",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateOnly>(
                name: "SettleDate",
                table: "SecurityBookings",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            migrationBuilder.AddColumn<int>(
                name: "SettlementStatus",
                table: "SecurityBookings",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "TransactionId",
                table: "SecurityBookings",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsFutureTransaction",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "SettleDate",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "SettlementStatus",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "SettleDate",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "SettlementStatus",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "TransactionId",
                table: "SecurityBookings");
        }
    }
}
