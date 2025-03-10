using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class secsell : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "RecentUpdated",
                table: "SecurityBookingRequests",
                newName: "RecentlyUpdated");

            migrationBuilder.AddColumn<decimal>(
                name: "CustodyFee",
                table: "SecurityBookings",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "FMDQCharge",
                table: "SecurityBookings",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "WithHoldingTax",
                table: "SecurityBookings",
                type: "numeric",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CustodyFee",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "FMDQCharge",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "WithHoldingTax",
                table: "SecurityBookings");

            migrationBuilder.RenameColumn(
                name: "RecentlyUpdated",
                table: "SecurityBookingRequests",
                newName: "RecentUpdated");
        }
    }
}
