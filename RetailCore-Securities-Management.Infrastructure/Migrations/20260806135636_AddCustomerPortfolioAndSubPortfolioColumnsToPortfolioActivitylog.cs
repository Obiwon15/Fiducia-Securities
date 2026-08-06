using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerPortfolioAndSubPortfolioColumnsToPortfolioActivitylog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CustomerPortfolioId",
                table: "PortfolioCategoryActivityLogs",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CustomerPortfolioRequestId",
                table: "PortfolioCategoryActivityLogs",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SubPortfolioId",
                table: "PortfolioCategoryActivityLogs",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SubPortfolioRequestId",
                table: "PortfolioCategoryActivityLogs",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CustomerPortfolioId",
                table: "PortfolioCategoryActivityLogs");

            migrationBuilder.DropColumn(
                name: "CustomerPortfolioRequestId",
                table: "PortfolioCategoryActivityLogs");

            migrationBuilder.DropColumn(
                name: "SubPortfolioId",
                table: "PortfolioCategoryActivityLogs");

            migrationBuilder.DropColumn(
                name: "SubPortfolioRequestId",
                table: "PortfolioCategoryActivityLogs");
        }
    }
}
