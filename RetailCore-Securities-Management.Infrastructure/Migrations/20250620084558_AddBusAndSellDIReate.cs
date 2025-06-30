using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddBusAndSellDIReate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "BuyDiscountRate",
                table: "SecurityTransactions",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "SellDiscountRate",
                table: "SecurityTransactions",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "BuyDiscountRate",
                table: "SecurityBookings",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "SellDiscountRate",
                table: "SecurityBookings",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "BuyDiscountRate",
                table: "SecurityBookingRequests",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "SellDiscountRate",
                table: "SecurityBookingRequests",
                type: "numeric",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BuyDiscountRate",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "SellDiscountRate",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "BuyDiscountRate",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "SellDiscountRate",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "BuyDiscountRate",
                table: "SecurityBookingRequests");

            migrationBuilder.DropColumn(
                name: "SellDiscountRate",
                table: "SecurityBookingRequests");
        }
    }
}
