using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class moreindex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_SecurityBookings_Created_At",
                table: "SecurityBookings",
                column: "Created_At");

            migrationBuilder.CreateIndex(
                name: "IX_SecurityBookings_Created_By",
                table: "SecurityBookings",
                column: "Created_By");

            migrationBuilder.CreateIndex(
                name: "IX_SecurityBookingRequests_Created_At",
                table: "SecurityBookingRequests",
                column: "Created_At");

            migrationBuilder.CreateIndex(
                name: "IX_SecurityBookingRequests_Created_By",
                table: "SecurityBookingRequests",
                column: "Created_By");

            migrationBuilder.CreateIndex(
                name: "IX_Products_Created_At",
                table: "Products",
                column: "Created_At");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerPortfolios_AccountName",
                table: "CustomerPortfolios",
                column: "AccountName");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SecurityBookings_Created_At",
                table: "SecurityBookings");

            migrationBuilder.DropIndex(
                name: "IX_SecurityBookings_Created_By",
                table: "SecurityBookings");

            migrationBuilder.DropIndex(
                name: "IX_SecurityBookingRequests_Created_At",
                table: "SecurityBookingRequests");

            migrationBuilder.DropIndex(
                name: "IX_SecurityBookingRequests_Created_By",
                table: "SecurityBookingRequests");

            migrationBuilder.DropIndex(
                name: "IX_Products_Created_At",
                table: "Products");

            migrationBuilder.DropIndex(
                name: "IX_CustomerPortfolios_AccountName",
                table: "CustomerPortfolios");
        }
    }
}
