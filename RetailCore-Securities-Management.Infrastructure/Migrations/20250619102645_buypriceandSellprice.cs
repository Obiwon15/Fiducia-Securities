using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class buypriceandSellprice : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BuyCounterParty",
                table: "SecurityTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BuyPrice",
                table: "SecurityTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SellCounterParty",
                table: "SecurityTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SellPrice",
                table: "SecurityTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BuyPrice",
                table: "SecurityBookings",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SellPrice",
                table: "SecurityBookings",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BuyPrice",
                table: "SecurityBookingRequests",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SellPrice",
                table: "SecurityBookingRequests",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BuyCounterParty",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "BuyPrice",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "SellCounterParty",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "SellPrice",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "BuyPrice",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "SellPrice",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "BuyPrice",
                table: "SecurityBookingRequests");

            migrationBuilder.DropColumn(
                name: "SellPrice",
                table: "SecurityBookingRequests");
        }
    }
}
