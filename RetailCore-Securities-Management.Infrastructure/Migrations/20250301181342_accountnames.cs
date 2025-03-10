using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class accountnames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CBN_NostroAccountName",
                table: "PortfolioCategories",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CouponRecievableAccountName",
                table: "PortfolioCategories",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Discount_PremiumAccountName",
                table: "PortfolioCategories",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FaceValueAccountName",
                table: "PortfolioCategories",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Mtm_Adjustment_AccountName",
                table: "PortfolioCategories",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NewInvestmentAccountName",
                table: "PortfolioCategories",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PorLAccountName",
                table: "PortfolioCategories",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReserveAccountName",
                table: "PortfolioCategories",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CBN_NostroAccountName",
                table: "PortfolioCategories");

            migrationBuilder.DropColumn(
                name: "CouponRecievableAccountName",
                table: "PortfolioCategories");

            migrationBuilder.DropColumn(
                name: "Discount_PremiumAccountName",
                table: "PortfolioCategories");

            migrationBuilder.DropColumn(
                name: "FaceValueAccountName",
                table: "PortfolioCategories");

            migrationBuilder.DropColumn(
                name: "Mtm_Adjustment_AccountName",
                table: "PortfolioCategories");

            migrationBuilder.DropColumn(
                name: "NewInvestmentAccountName",
                table: "PortfolioCategories");

            migrationBuilder.DropColumn(
                name: "PorLAccountName",
                table: "PortfolioCategories");

            migrationBuilder.DropColumn(
                name: "ReserveAccountName",
                table: "PortfolioCategories");
        }
    }
}
