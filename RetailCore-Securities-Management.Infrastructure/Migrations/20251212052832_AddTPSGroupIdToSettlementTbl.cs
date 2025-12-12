using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddTPSGroupIdToSettlementTbl : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<DateOnly>(
                name: "SettleDate",
                table: "SecurityTransactions",
                type: "date",
                nullable: true,
                oldClrType: typeof(DateOnly),
                oldType: "date");

            migrationBuilder.AddColumn<string>(
                name: "GroupIdentifier",
                table: "SecurityTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AlterColumn<DateOnly>(
                name: "SettleDate",
                table: "SecurityBookings",
                type: "date",
                nullable: true,
                oldClrType: typeof(DateOnly),
                oldType: "date");

            migrationBuilder.AddColumn<string>(
                name: "GroupIdentifier",
                table: "SecurityBookings",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GroupIdentifier",
                table: "SecurityBookingRequests",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GroupIdentifier",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "GroupIdentifier",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "GroupIdentifier",
                table: "SecurityBookingRequests");

            migrationBuilder.AlterColumn<DateOnly>(
                name: "SettleDate",
                table: "SecurityTransactions",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1),
                oldClrType: typeof(DateOnly),
                oldType: "date",
                oldNullable: true);

            migrationBuilder.AlterColumn<DateOnly>(
                name: "SettleDate",
                table: "SecurityBookings",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1),
                oldClrType: typeof(DateOnly),
                oldType: "date",
                oldNullable: true);
        }
    }
}
