using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FairValueValuationEngine : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "TotalFairValue",
                table: "SubPortfolios",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "TotalRealisedGainLoss",
                table: "SubPortfolios",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "TotalUnrealisedGainLoss",
                table: "SubPortfolios",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "FairValue",
                table: "SecurityBookings",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "OciReserve",
                table: "SecurityBookings",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "UnrealisedGainLoss",
                table: "SecurityBookings",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ValuationDate",
                table: "SecurityBookings",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ValuationStatus",
                table: "SecurityBookings",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "TradingSecuritiesLiabilityAccount",
                table: "PortfolioCategories",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TradingSecuritiesLiabilityAccountName",
                table: "PortfolioCategories",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TotalFairValue",
                table: "SubPortfolios");

            migrationBuilder.DropColumn(
                name: "TotalRealisedGainLoss",
                table: "SubPortfolios");

            migrationBuilder.DropColumn(
                name: "TotalUnrealisedGainLoss",
                table: "SubPortfolios");

            migrationBuilder.DropColumn(
                name: "FairValue",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "OciReserve",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "UnrealisedGainLoss",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "ValuationDate",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "ValuationStatus",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "TradingSecuritiesLiabilityAccount",
                table: "PortfolioCategories");

            migrationBuilder.DropColumn(
                name: "TradingSecuritiesLiabilityAccountName",
                table: "PortfolioCategories");
        }
    }
}
