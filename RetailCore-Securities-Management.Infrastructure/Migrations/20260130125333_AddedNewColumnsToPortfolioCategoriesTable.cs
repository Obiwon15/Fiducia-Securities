using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddedNewColumnsToPortfolioCategoriesTable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ParentTransactionId",
                table: "SecurityTransactions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SplitLongTransactionId",
                table: "SecurityTransactions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SplitShortTransactionId",
                table: "SecurityTransactions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TransactionSplitType",
                table: "SecurityTransactions",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "CouponFrequency",
                table: "SecurityBookings",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "CouponRate",
                table: "SecurityBookings",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "Discount",
                table: "SecurityBookings",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "Premium",
                table: "SecurityBookings",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "PremiumAccountName",
                table: "PortfolioCategories",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ParentTransactionId",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "SplitLongTransactionId",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "SplitShortTransactionId",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "TransactionSplitType",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "CouponFrequency",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "CouponRate",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "Discount",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "Premium",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "PremiumAccountName",
                table: "PortfolioCategories");
        }
    }
}
