using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class optimizations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_SecurityBookings_SecurityCode",
                table: "SecurityBookings",
                column: "SecurityCode");

            migrationBuilder.CreateIndex(
                name: "IX_SecurityBookings_SecurityName",
                table: "SecurityBookings",
                column: "SecurityName");

            migrationBuilder.CreateIndex(
                name: "IX_SecurityBookingRequests_Request",
                table: "SecurityBookingRequests",
                column: "Request");

            migrationBuilder.CreateIndex(
                name: "IX_Products_SecurityCode",
                table: "Products",
                column: "SecurityCode");

            migrationBuilder.CreateIndex(
                name: "IX_Products_SecurityName",
                table: "Products",
                column: "SecurityName");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SecurityBookings_SecurityCode",
                table: "SecurityBookings");

            migrationBuilder.DropIndex(
                name: "IX_SecurityBookings_SecurityName",
                table: "SecurityBookings");

            migrationBuilder.DropIndex(
                name: "IX_SecurityBookingRequests_Request",
                table: "SecurityBookingRequests");

            migrationBuilder.DropIndex(
                name: "IX_Products_SecurityCode",
                table: "Products");

            migrationBuilder.DropIndex(
                name: "IX_Products_SecurityName",
                table: "Products");
        }
    }
}
