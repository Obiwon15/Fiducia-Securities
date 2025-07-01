using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class buypriceandSellprice3 : Migration
    {
        /// <inheritdoc /> 
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "SellPrice",
                table: "SecurityBookings",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "BuyPrice",
                table: "SecurityBookings",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "SellPrice",
                table: "SecurityBookingRequests",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "BuyPrice",
                table: "SecurityBookingRequests",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "SellPrice",
                table: "SecurityTransactions",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "BuyPrice",
                table: "SecurityTransactions",
                type: "numeric",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SellPrice",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "BuyPrice",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "SellPrice",
                table: "SecurityBookingRequests");

            migrationBuilder.DropColumn(
                name: "BuyPrice",
                table: "SecurityBookingRequests");

            migrationBuilder.DropColumn(
                name: "SellPrice",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "BuyPrice",
                table: "SecurityTransactions");
        }
    }
}
