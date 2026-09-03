using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddMaturitySettlementTrackingFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CouponRecievableAccount",
                table: "SecurityMaturityEodJobs",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ExpectedCoupon",
                table: "SecurityMaturityEodJobs",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "OutstandingCoupon",
                table: "SecurityMaturityEodJobs",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "OutstandingPrincipal",
                table: "SecurityMaturityEodJobs",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ActualPrincipalReceived",
                table: "SecurityBookings",
                type: "numeric",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CouponRecievableAccount",
                table: "SecurityMaturityEodJobs");

            migrationBuilder.DropColumn(
                name: "ExpectedCoupon",
                table: "SecurityMaturityEodJobs");

            migrationBuilder.DropColumn(
                name: "OutstandingCoupon",
                table: "SecurityMaturityEodJobs");

            migrationBuilder.DropColumn(
                name: "OutstandingPrincipal",
                table: "SecurityMaturityEodJobs");

            migrationBuilder.DropColumn(
                name: "ActualPrincipalReceived",
                table: "SecurityBookings");
        }
    }
}
