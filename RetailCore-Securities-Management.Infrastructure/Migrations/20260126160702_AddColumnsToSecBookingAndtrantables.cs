using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddColumnsToSecBookingAndtrantables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SettlementReference",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "SettlementBatchId",
                table: "SecurityBookings");

            migrationBuilder.AddColumn<int>(
                name: "BookValue",
                table: "SecurityTransactions",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "BookValue",
                table: "SecurityBookings",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BookValue",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "BookValue",
                table: "SecurityBookings");

            migrationBuilder.AddColumn<string>(
                name: "SettlementReference",
                table: "SecurityTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SettlementBatchId",
                table: "SecurityBookings",
                type: "text",
                nullable: true);
        }
    }
}
