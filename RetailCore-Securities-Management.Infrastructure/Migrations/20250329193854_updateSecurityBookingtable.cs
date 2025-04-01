using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class updateSecurityBookingtable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CorporateRedemptions");

            migrationBuilder.DropColumn(
                name: "CouponPaymentFrequency",
                table: "CorporateCoupons");

            migrationBuilder.DropColumn(
                name: "CouponRate",
                table: "CorporateCoupons");

            migrationBuilder.DropColumn(
                name: "Currency",
                table: "CorporateCoupons");

            migrationBuilder.DropColumn(
                name: "Description",
                table: "CorporateCoupons");

            migrationBuilder.DropColumn(
                name: "Issuer",
                table: "CorporateCoupons");

            migrationBuilder.DropColumn(
                name: "MaturityDate",
                table: "CorporateCoupons");

            migrationBuilder.DropColumn(
                name: "Reason",
                table: "CorporateCoupons");

            migrationBuilder.DropColumn(
                name: "RecentlyUpdated",
                table: "CorporateCoupons");

            migrationBuilder.DropColumn(
                name: "RecentlyUpdatedMeta",
                table: "CorporateCoupons");

            migrationBuilder.DropColumn(
                name: "WithHoldingTax",
                table: "CorporateCoupons");

            migrationBuilder.AddColumn<int>(
                name: "RedemptionApprovalStatus",
                table: "SecurityBookings",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RedemptionApprovalStatus",
                table: "SecurityBookings");

            migrationBuilder.AddColumn<int>(
                name: "CouponPaymentFrequency",
                table: "CorporateCoupons",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "CouponRate",
                table: "CorporateCoupons",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Currency",
                table: "CorporateCoupons",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Description",
                table: "CorporateCoupons",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Issuer",
                table: "CorporateCoupons",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "MaturityDate",
                table: "CorporateCoupons",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            migrationBuilder.AddColumn<string>(
                name: "Reason",
                table: "CorporateCoupons",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "RecentlyUpdated",
                table: "CorporateCoupons",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "RecentlyUpdatedMeta",
                table: "CorporateCoupons",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "WithHoldingTax",
                table: "CorporateCoupons",
                type: "numeric",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CorporateRedemptions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved_By = table.Column<string>(type: "text", nullable: true),
                    Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Id = table.Column<string>(type: "text", nullable: true),
                    CouponRate = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Currency = table.Column<string>(type: "text", nullable: true),
                    DayCountBasis = table.Column<string>(type: "text", nullable: true),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true),
                    Description = table.Column<string>(type: "text", nullable: true),
                    FaceValue = table.Column<decimal>(type: "numeric", nullable: false),
                    Issuer = table.Column<string>(type: "text", nullable: true),
                    MaturityDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Position = table.Column<decimal>(type: "numeric", nullable: false),
                    Reason = table.Column<string>(type: "text", nullable: true),
                    RecentlyUpdated = table.Column<bool>(type: "boolean", nullable: false),
                    RecentlyUpdatedMeta = table.Column<string>(type: "text", nullable: true),
                    RedemptionAmount = table.Column<decimal>(type: "numeric", nullable: false),
                    RedemptionApprovalStatus = table.Column<int>(type: "integer", nullable: false),
                    RedemptionDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Security = table.Column<string>(type: "text", nullable: true),
                    SecurityBookingId = table.Column<Guid>(type: "uuid", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    WithHoldingTax = table.Column<decimal>(type: "numeric", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CorporateRedemptions", x => x.Id);
                });
        }
    }
}
