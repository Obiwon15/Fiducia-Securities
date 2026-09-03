using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddNewColumnsToPortfolioCategoriesTable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AccruedInterestPayableAccount",
                table: "PortfolioCategories",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AccruedInterestPayableAccountName",
                table: "PortfolioCategories",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InterestExpenseAccount",
                table: "PortfolioCategories",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InterestExpenseAccountName",
                table: "PortfolioCategories",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PremiumAccount",
                table: "PortfolioCategories",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ShortSaleHoldingAccount",
                table: "PortfolioCategories",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ShortSaleHoldingAccountName",
                table: "PortfolioCategories",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AccruedInterestPayableAccount",
                table: "PortfolioCategories");

            migrationBuilder.DropColumn(
                name: "AccruedInterestPayableAccountName",
                table: "PortfolioCategories");

            migrationBuilder.DropColumn(
                name: "InterestExpenseAccount",
                table: "PortfolioCategories");

            migrationBuilder.DropColumn(
                name: "InterestExpenseAccountName",
                table: "PortfolioCategories");

            migrationBuilder.DropColumn(
                name: "PremiumAccount",
                table: "PortfolioCategories");

            migrationBuilder.DropColumn(
                name: "ShortSaleHoldingAccount",
                table: "PortfolioCategories");

            migrationBuilder.DropColumn(
                name: "ShortSaleHoldingAccountName",
                table: "PortfolioCategories");
        }
    }
}
