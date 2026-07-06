using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SecurityValuationEodEntryTable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SecurityValuationEodEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SecurityBookingId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    RunId = table.Column<Guid>(type: "uuid", nullable: false),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    InstrumentName = table.Column<string>(type: "text", nullable: true),
                    SecurityName = table.Column<string>(type: "text", nullable: true),
                    PortfolioCategory = table.Column<int>(type: "integer", nullable: false),
                    FaceValue = table.Column<decimal>(type: "numeric", nullable: false),
                    MarketPrice = table.Column<decimal>(type: "numeric", nullable: false),
                    PreviousFairValue = table.Column<decimal>(type: "numeric", nullable: false),
                    CurrentFairValue = table.Column<decimal>(type: "numeric", nullable: false),
                    MovementAmount = table.Column<decimal>(type: "numeric", nullable: false),
                    BookValue = table.Column<decimal>(type: "numeric", nullable: false),
                    IsShortPosition = table.Column<bool>(type: "boolean", nullable: false),
                    JournalPayload = table.Column<string>(type: "text", nullable: true),
                    JournalResponse = table.Column<string>(type: "text", nullable: true),
                    JournalTransactionId = table.Column<string>(type: "text", nullable: true),
                    IsJournalPosted = table.Column<bool>(type: "boolean", nullable: false),
                    JournalPostingError = table.Column<string>(type: "text", nullable: true),
                    ValuationStatus = table.Column<int>(type: "integer", nullable: false),
                    IsSuccessful = table.Column<bool>(type: "boolean", nullable: false),
                    FailureReason = table.Column<string>(type: "text", nullable: true),
                    EocRequestModel = table.Column<string>(type: "text", nullable: true),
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
                    table.PrimaryKey("PK_SecurityValuationEodEntries", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SecurityValuationEodEntries_BusinessDate",
                table: "SecurityValuationEodEntries",
                column: "BusinessDate");

            migrationBuilder.CreateIndex(
                name: "IX_SecurityValuationEodEntries_RunId",
                table: "SecurityValuationEodEntries",
                column: "RunId");

            migrationBuilder.CreateIndex(
                name: "IX_SecurityValuationEodEntries_SecurityBookingId",
                table: "SecurityValuationEodEntries",
                column: "SecurityBookingId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SecurityValuationEodEntries");
        }
    }
}
