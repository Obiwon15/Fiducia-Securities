using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSellCondiderationToDb : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "BuyConsideration",
                table: "SecurityTransactions",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "Commission",
                table: "SecurityTransactions",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "SellConsideration",
                table: "SecurityTransactions",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "Commission",
                table: "SecurityBookings",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "BuyConsideration",
                table: "SecurityBookingRequests",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "Commission",
                table: "SecurityBookingRequests",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "SECAndFMDQCharges",
                table: "SecurityBookingRequests",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "SellConsideration",
                table: "SecurityBookingRequests",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BuyConsideration",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "Commission",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "SellConsideration",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "Commission",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "BuyConsideration",
                table: "SecurityBookingRequests");

            migrationBuilder.DropColumn(
                name: "Commission",
                table: "SecurityBookingRequests");

            migrationBuilder.DropColumn(
                name: "SECAndFMDQCharges",
                table: "SecurityBookingRequests");

            migrationBuilder.DropColumn(
                name: "SellConsideration",
                table: "SecurityBookingRequests");
        }
    }
}
