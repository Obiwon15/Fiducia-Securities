using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class addthirdpartytoportfoliocategory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DiscountConsiderationAccount",
                table: "PortfolioCategoryRequests",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DiscountConsiderationAccountName",
                table: "PortfolioCategoryRequests",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DiscountNetSettlementAccount",
                table: "PortfolioCategoryRequests",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DiscountNetSettlementAccountName",
                table: "PortfolioCategoryRequests",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InterestBearingConsiderationAccount",
                table: "PortfolioCategoryRequests",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InterestBearingConsiderationAccountName",
                table: "PortfolioCategoryRequests",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InterestBearingNetSettlementAccount",
                table: "PortfolioCategoryRequests",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InterestBearingNetSettlementAccountName",
                table: "PortfolioCategoryRequests",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DiscountConsiderationAccount",
                table: "PortfolioCategories",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DiscountConsiderationAccountName",
                table: "PortfolioCategories",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DiscountNetSettlementAccount",
                table: "PortfolioCategories",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DiscountNetSettlementAccountName",
                table: "PortfolioCategories",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InterestBearingConsiderationAccount",
                table: "PortfolioCategories",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InterestBearingConsiderationAccountName",
                table: "PortfolioCategories",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InterestBearingNetSettlementAccount",
                table: "PortfolioCategories",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InterestBearingNetSettlementAccountName",
                table: "PortfolioCategories",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DiscountConsiderationAccount",
                table: "PortfolioCategoryRequests");

            migrationBuilder.DropColumn(
                name: "DiscountConsiderationAccountName",
                table: "PortfolioCategoryRequests");

            migrationBuilder.DropColumn(
                name: "DiscountNetSettlementAccount",
                table: "PortfolioCategoryRequests");

            migrationBuilder.DropColumn(
                name: "DiscountNetSettlementAccountName",
                table: "PortfolioCategoryRequests");

            migrationBuilder.DropColumn(
                name: "InterestBearingConsiderationAccount",
                table: "PortfolioCategoryRequests");

            migrationBuilder.DropColumn(
                name: "InterestBearingConsiderationAccountName",
                table: "PortfolioCategoryRequests");

            migrationBuilder.DropColumn(
                name: "InterestBearingNetSettlementAccount",
                table: "PortfolioCategoryRequests");

            migrationBuilder.DropColumn(
                name: "InterestBearingNetSettlementAccountName",
                table: "PortfolioCategoryRequests");

            migrationBuilder.DropColumn(
                name: "DiscountConsiderationAccount",
                table: "PortfolioCategories");

            migrationBuilder.DropColumn(
                name: "DiscountConsiderationAccountName",
                table: "PortfolioCategories");

            migrationBuilder.DropColumn(
                name: "DiscountNetSettlementAccount",
                table: "PortfolioCategories");

            migrationBuilder.DropColumn(
                name: "DiscountNetSettlementAccountName",
                table: "PortfolioCategories");

            migrationBuilder.DropColumn(
                name: "InterestBearingConsiderationAccount",
                table: "PortfolioCategories");

            migrationBuilder.DropColumn(
                name: "InterestBearingConsiderationAccountName",
                table: "PortfolioCategories");

            migrationBuilder.DropColumn(
                name: "InterestBearingNetSettlementAccount",
                table: "PortfolioCategories");

            migrationBuilder.DropColumn(
                name: "InterestBearingNetSettlementAccountName",
                table: "PortfolioCategories");
        }
    }
}
