using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CustomerTradeHoldingTable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CustomerSecuritiesHoldings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerId = table.Column<string>(type: "text", nullable: true),
                    InstrumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    SecurityCategory = table.Column<int>(type: "integer", nullable: false),
                    FaceValue = table.Column<decimal>(type: "numeric", nullable: false),
                    AcquisitionCost = table.Column<decimal>(type: "numeric", nullable: false),
                    TradeAccruedInterest = table.Column<decimal>(type: "numeric", nullable: false),
                    HoldingStartDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastAccrualCutoffDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    IsAccrualBearing = table.Column<bool>(type: "boolean", nullable: false),
                    IsCorporateActionEligible = table.Column<bool>(type: "boolean", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("PK_CustomerSecuritiesHoldings", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerSecuritiesHoldings_CustomerId",
                table: "CustomerSecuritiesHoldings",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerSecuritiesHoldings_CustomerId_InstrumentId",
                table: "CustomerSecuritiesHoldings",
                columns: new[] { "CustomerId", "InstrumentId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CustomerSecuritiesHoldings");
        }
    }
}
