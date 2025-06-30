using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddedAditionalFieldToCOuponPayment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ErrorMessage",
                table: "CouponSchedules",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "FailedPayments",
                table: "CouponSchedules",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ProcessingStatus",
                table: "CouponSchedules",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "RetryCount",
                table: "CouponSchedules",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "SuccessfulPayments",
                table: "CouponSchedules",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ErrorMessage",
                table: "CouponSchedules");

            migrationBuilder.DropColumn(
                name: "FailedPayments",
                table: "CouponSchedules");

            migrationBuilder.DropColumn(
                name: "ProcessingStatus",
                table: "CouponSchedules");

            migrationBuilder.DropColumn(
                name: "RetryCount",
                table: "CouponSchedules");

            migrationBuilder.DropColumn(
                name: "SuccessfulPayments",
                table: "CouponSchedules");
        }
    }
}
