using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddBuyAndSellYield : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "BuyYield",
                table: "SecurityTransactions",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "SellYield",
                table: "SecurityTransactions",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "BuyYield",
                table: "SecurityBookings",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "SellYield",
                table: "SecurityBookings",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "BuyYield",
                table: "SecurityBookingRequests",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "SellYield",
                table: "SecurityBookingRequests",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BuyYield",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "SellYield",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "BuyYield",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "SellYield",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "BuyYield",
                table: "SecurityBookingRequests");

            migrationBuilder.DropColumn(
                name: "SellYield",
                table: "SecurityBookingRequests");
        }
    }
}
