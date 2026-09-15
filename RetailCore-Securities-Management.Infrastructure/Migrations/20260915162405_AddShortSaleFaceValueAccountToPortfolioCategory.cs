using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddShortSaleFaceValueAccountToPortfolioCategory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ShortSaleFaceValueAccount",
                table: "PortfolioCategories",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ShortSaleFaceValueAccountName",
                table: "PortfolioCategories",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ShortSaleFaceValueAccount",
                table: "PortfolioCategories");

            migrationBuilder.DropColumn(
                name: "ShortSaleFaceValueAccountName",
                table: "PortfolioCategories");
        }
    }
}
