using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class NewColumnsToPortfolioCategoriesTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "SettledAccruedInterest",
                table: "SecurityBookings",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "UnsettledAccruedInterest",
                table: "SecurityBookings",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "DiscountPremiumAccount",
                table: "SecurityAmortization",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InterestIncomeAccount",
                table: "SecurityAmortization",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PorLAccount",
                table: "SecurityAmortization",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PremiumAccount",
                table: "SecurityAmortization",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InterestIncomeAccount",
                table: "PortfolioCategories",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InterestIncomeAccountName",
                table: "PortfolioCategories",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SettledAccruedInterest",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "UnsettledAccruedInterest",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "DiscountPremiumAccount",
                table: "SecurityAmortization");

            migrationBuilder.DropColumn(
                name: "InterestIncomeAccount",
                table: "SecurityAmortization");

            migrationBuilder.DropColumn(
                name: "PorLAccount",
                table: "SecurityAmortization");

            migrationBuilder.DropColumn(
                name: "PremiumAccount",
                table: "SecurityAmortization");

            migrationBuilder.DropColumn(
                name: "InterestIncomeAccount",
                table: "PortfolioCategories");

            migrationBuilder.DropColumn(
                name: "InterestIncomeAccountName",
                table: "PortfolioCategories");
        }
    }
}
