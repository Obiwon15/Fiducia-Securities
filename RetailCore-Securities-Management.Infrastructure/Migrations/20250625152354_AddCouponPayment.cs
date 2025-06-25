using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCouponPayment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CouponPayments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SecurityCode = table.Column<string>(type: "text", nullable: true),
                    PaymentDate = table.Column<DateOnly>(type: "date", nullable: false),
                    FaceValueHeld = table.Column<decimal>(type: "numeric", nullable: false),
                    CouponRate = table.Column<decimal>(type: "numeric", nullable: false),
                    CouponAmount = table.Column<decimal>(type: "numeric", nullable: false),
                    TransactionReference = table.Column<string>(type: "text", nullable: true),
                    ProcessingDateTime = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    HolderType = table.Column<int>(type: "integer", nullable: false),
                    Currency = table.Column<string>(type: "text", nullable: true),
                    IsProcessed = table.Column<bool>(type: "boolean", nullable: false),
                    ProcessingStatus = table.Column<string>(type: "text", nullable: true),
                    ErrorMessage = table.Column<string>(type: "text", nullable: true),
                    PortfolioType = table.Column<int>(type: "integer", nullable: false),
                    ProcessedBy = table.Column<string>(type: "text", nullable: true),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
                    Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved_By = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CouponPayments", x => x.Id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CouponPayments");
        }
    }
}
