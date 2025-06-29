using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddedToAccrure : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AccrualDays",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "CurrentAccruedInterest",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "CustomerInvestmentAccount",
                table: "SecurityBookings");

            migrationBuilder.AddColumn<int>(
                name: "Status",
                table: "InterestAccruals",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Status",
                table: "InterestAccruals");

            migrationBuilder.AddColumn<int>(
                name: "AccrualDays",
                table: "SecurityTransactions",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "CurrentAccruedInterest",
                table: "SecurityBookings",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "CustomerInvestmentAccount",
                table: "SecurityBookings",
                type: "text",
                nullable: true);
        }
    }
}
