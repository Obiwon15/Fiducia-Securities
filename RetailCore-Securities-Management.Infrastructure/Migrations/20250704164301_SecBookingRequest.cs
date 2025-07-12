using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SecBookingRequest : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BuyCounterParty",
                table: "SecurityTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SellCounterParty",
                table: "SecurityTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SecurityAmortization",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SecurityName = table.Column<string>(type: "text", nullable: true),
                    SecurityCode = table.Column<string>(type: "text", nullable: true),
                    InitialFaceValue = table.Column<decimal>(type: "numeric", nullable: false),
                    FaceValue = table.Column<decimal>(type: "numeric", nullable: false),
                    InitialPrice = table.Column<decimal>(type: "numeric", nullable: false),
                    PurchasePriceOrInitailCarryingValue = table.Column<decimal>(type: "numeric", nullable: false),
                    InitialPremiumOrDiscountAmount = table.Column<decimal>(type: "numeric", nullable: false),
                    PremiumOrDiscountAmount = table.Column<decimal>(type: "numeric", nullable: false),
                    CouponRate = table.Column<decimal>(type: "numeric", nullable: false),
                    CouponFrequency = table.Column<int>(type: "integer", nullable: false),
                    Currency = table.Column<string>(type: "text", nullable: true),
                    ValueDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    MaturityDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FirstSettlementDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastAmortizationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CurrentCarryingValue = table.Column<decimal>(type: "numeric", nullable: false),
                    Portfolio_Type_Category = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SecurityAmortization", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SecurityAmortizationProcessing",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SecurityName = table.Column<string>(type: "text", nullable: true),
                    Consideration = table.Column<decimal>(type: "numeric", nullable: false),
                    FaceValue = table.Column<decimal>(type: "numeric", nullable: false),
                    PurchasePrice = table.Column<decimal>(type: "numeric", nullable: false),
                    Price = table.Column<decimal>(type: "numeric", nullable: false),
                    DailyAmortizationAmount = table.Column<decimal>(type: "numeric", nullable: false),
                    CouponRate = table.Column<decimal>(type: "numeric", nullable: false),
                    TotalDiscount = table.Column<decimal>(type: "numeric", nullable: false),
                    Request = table.Column<string>(type: "text", nullable: true),
                    Response = table.Column<string>(type: "text", nullable: true),
                    Message = table.Column<string>(type: "text", nullable: true),
                    MaturityDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PurchaseDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastAmortizationDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SecurityAmortizationProcessing", x => x.Id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SecurityAmortization");

            migrationBuilder.DropTable(
                name: "SecurityAmortizationProcessing");

            migrationBuilder.DropColumn(
                name: "BuyCounterParty",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "SellCounterParty",
                table: "SecurityTransactions");
        }
    }
}
