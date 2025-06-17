using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSellAndBuyCounterPartyToDb : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "BuyConsideration",
                table: "SecurityBookings",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "BuyCounterParty",
                table: "SecurityBookings",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "SellConsideration",
                table: "SecurityBookings",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "SellCounterParty",
                table: "SecurityBookings",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BuyCounterParty",
                table: "SecurityBookingRequests",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SellCounterParty",
                table: "SecurityBookingRequests",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BuyConsideration",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "BuyCounterParty",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "SellConsideration",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "SellCounterParty",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "BuyCounterParty",
                table: "SecurityBookingRequests");

            migrationBuilder.DropColumn(
                name: "SellCounterParty",
                table: "SecurityBookingRequests");
        }
    }
}
