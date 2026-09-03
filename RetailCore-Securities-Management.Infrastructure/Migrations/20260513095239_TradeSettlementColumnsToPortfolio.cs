using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TradeSettlementColumnsToPortfolio : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "LastAggregatedAt",
                table: "SubPortfolios",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "NeedsEirRecompute",
                table: "SubPortfolios",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "SubPortfolioEIR",
                table: "SubPortfolios",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "TotalBookValue",
                table: "SubPortfolios",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "TotalDiscount",
                table: "SubPortfolios",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "TotalFaceValue",
                table: "SubPortfolios",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "TotalPremium",
                table: "SubPortfolios",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);
 
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LastAggregatedAt",
                table: "SubPortfolios");

            migrationBuilder.DropColumn(
                name: "NeedsEirRecompute",
                table: "SubPortfolios");

            migrationBuilder.DropColumn(
                name: "SubPortfolioEIR",
                table: "SubPortfolios");

            migrationBuilder.DropColumn(
                name: "TotalBookValue",
                table: "SubPortfolios");

            migrationBuilder.DropColumn(
                name: "TotalDiscount",
                table: "SubPortfolios");

            migrationBuilder.DropColumn(
                name: "TotalFaceValue",
                table: "SubPortfolios");

            migrationBuilder.DropColumn(
                name: "TotalPremium",
                table: "SubPortfolios");

        }
    }
}
