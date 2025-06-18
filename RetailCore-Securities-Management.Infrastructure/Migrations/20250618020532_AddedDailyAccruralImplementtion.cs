using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddedDailyAccruralImplementtion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_PledgeInstruments",
                table: "PledgeInstruments");

            migrationBuilder.RenameTable(
                name: "PledgeInstruments",
                newName: "PledgeInstrument");

            migrationBuilder.AddColumn<string>(
                name: "DestinationCasaAccount",
                table: "SecurityTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsCompleted",
                table: "SecurityTransactions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsJournalPosted",
                table: "SecurityTransactions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Narration",
                table: "SecurityTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TransactionId",
                table: "SecurityTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CurrentAccruedInterest",
                table: "Products",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "ExpenseAccount",
                table: "Products",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "FaceValue",
                table: "Products",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "InterestAccount",
                table: "Products",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CouponFrequency",
                table: "CouponSchedules",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "CouponRate",
                table: "CouponSchedules",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "Currency",
                table: "CouponSchedules",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DayCountBasis",
                table: "CouponSchedules",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsProcessed",
                table: "CouponSchedules",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "ProcessedAmount",
                table: "CouponSchedules",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ProcessedDate",
                table: "CouponSchedules",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SecurityCode",
                table: "CouponSchedules",
                type: "text",
                nullable: true);

            migrationBuilder.AddPrimaryKey(
                name: "PK_PledgeInstrument",
                table: "PledgeInstrument",
                column: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_PledgeInstrument",
                table: "PledgeInstrument");

            migrationBuilder.DropColumn(
                name: "DestinationCasaAccount",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "IsCompleted",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "IsJournalPosted",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "Narration",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "TransactionId",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "CurrentAccruedInterest",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "ExpenseAccount",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "FaceValue",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "InterestAccount",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "CouponFrequency",
                table: "CouponSchedules");

            migrationBuilder.DropColumn(
                name: "CouponRate",
                table: "CouponSchedules");

            migrationBuilder.DropColumn(
                name: "Currency",
                table: "CouponSchedules");

            migrationBuilder.DropColumn(
                name: "DayCountBasis",
                table: "CouponSchedules");

            migrationBuilder.DropColumn(
                name: "IsProcessed",
                table: "CouponSchedules");

            migrationBuilder.DropColumn(
                name: "ProcessedAmount",
                table: "CouponSchedules");

            migrationBuilder.DropColumn(
                name: "ProcessedDate",
                table: "CouponSchedules");

            migrationBuilder.DropColumn(
                name: "SecurityCode",
                table: "CouponSchedules");

            migrationBuilder.RenameTable(
                name: "PledgeInstrument",
                newName: "PledgeInstruments");

            migrationBuilder.AddPrimaryKey(
                name: "PK_PledgeInstruments",
                table: "PledgeInstruments",
                column: "Id");
        }
    }
}
