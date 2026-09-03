using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RenameSubPotfolioColumn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "Name",
                table: "SubPortfolios",
                newName: "SubPortfolioName");

            migrationBuilder.RenameColumn(
                name: "Currency",
                table: "SubPortfolios",
                newName: "SubPortfolioCurrency");

            migrationBuilder.RenameColumn(
                name: "Code",
                table: "SubPortfolios",
                newName: "SubPortfolioCode");

            migrationBuilder.RenameColumn(
                name: "Classification",
                table: "SubPortfolios",
                newName: "PortfolioCategory");

            migrationBuilder.RenameIndex(
                name: "IX_SubPortfolios_Currency",
                table: "SubPortfolios",
                newName: "IX_SubPortfolios_SubPortfolioCurrency");

            migrationBuilder.RenameIndex(
                name: "IX_SubPortfolios_Code",
                table: "SubPortfolios",
                newName: "IX_SubPortfolios_SubPortfolioCode");

            migrationBuilder.RenameIndex(
                name: "IX_SubPortfolios_Classification",
                table: "SubPortfolios",
                newName: "IX_SubPortfolios_PortfolioCategory");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "SubPortfolioName",
                table: "SubPortfolios",
                newName: "Name");

            migrationBuilder.RenameColumn(
                name: "SubPortfolioCurrency",
                table: "SubPortfolios",
                newName: "Currency");

            migrationBuilder.RenameColumn(
                name: "SubPortfolioCode",
                table: "SubPortfolios",
                newName: "Code");

            migrationBuilder.RenameColumn(
                name: "PortfolioCategory",
                table: "SubPortfolios",
                newName: "Classification");

            migrationBuilder.RenameIndex(
                name: "IX_SubPortfolios_SubPortfolioCurrency",
                table: "SubPortfolios",
                newName: "IX_SubPortfolios_Currency");

            migrationBuilder.RenameIndex(
                name: "IX_SubPortfolios_SubPortfolioCode",
                table: "SubPortfolios",
                newName: "IX_SubPortfolios_Code");

            migrationBuilder.RenameIndex(
                name: "IX_SubPortfolios_PortfolioCategory",
                table: "SubPortfolios",
                newName: "IX_SubPortfolios_Classification");
        }
    }
}
