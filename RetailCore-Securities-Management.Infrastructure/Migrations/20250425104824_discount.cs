using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class discount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "DiscountRate",
                table: "SecurityBookings",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DiscountValue",
                table: "SecurityBookings",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TbillsHFTAlc",
                table: "PortfolioCategories",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DiscountRate",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "DiscountValue",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "TbillsHFTAlc",
                table: "PortfolioCategories");
        }
    }
}
