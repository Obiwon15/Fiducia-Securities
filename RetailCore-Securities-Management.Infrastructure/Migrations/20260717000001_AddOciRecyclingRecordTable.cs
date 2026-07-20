using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddOciRecyclingRecordTable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "OciRecyclingRecords",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RunId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProcessingDate = table.Column<DateOnly>(type: "date", nullable: false),
                    BookingId = table.Column<Guid>(type: "uuid", nullable: false),
                    SellTransactionId = table.Column<Guid>(type: "uuid", nullable: false),
                    InstrumentName = table.Column<string>(type: "text", nullable: true),
                    SecurityCode = table.Column<string>(type: "text", nullable: true),
                    Currency = table.Column<string>(type: "text", nullable: true),
                    OpeningFaceValue = table.Column<decimal>(type: "numeric", nullable: false),
                    FaceValueSold = table.Column<decimal>(type: "numeric", nullable: false),
                    RecyclingRatio = table.Column<decimal>(type: "numeric(18,10)", nullable: false),
                    OpeningOciReserve = table.Column<decimal>(type: "numeric", nullable: false),
                    OciRecycledAmount = table.Column<decimal>(type: "numeric", nullable: false),
                    RemainingOciReserve = table.Column<decimal>(type: "numeric", nullable: false),
                    RecyclingType = table.Column<int>(type: "integer", nullable: false),
                    ReserveGlAccount = table.Column<string>(type: "text", nullable: true),
                    PorLGlAccount = table.Column<string>(type: "text", nullable: true),
                    JournalReference = table.Column<string>(type: "text", nullable: true),
                    JournalPayload = table.Column<string>(type: "text", nullable: true),
                    JournalResponse = table.Column<string>(type: "text", nullable: true),
                    RecyclingStatus = table.Column<int>(type: "integer", nullable: false),
                    ErrorMessage = table.Column<string>(type: "text", nullable: true),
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
                    table.PrimaryKey("PK_OciRecyclingRecords", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OciRecyclingRecords_BookingId",
                table: "OciRecyclingRecords",
                column: "BookingId");

            migrationBuilder.CreateIndex(
                name: "IX_OciRecyclingRecords_ProcessingDate",
                table: "OciRecyclingRecords",
                column: "ProcessingDate");

            migrationBuilder.CreateIndex(
                name: "IX_OciRecyclingRecords_RunId",
                table: "OciRecyclingRecords",
                column: "RunId");

            migrationBuilder.CreateIndex(
                name: "IX_OciRecyclingRecords_SellTransactionId",
                table: "OciRecyclingRecords",
                column: "SellTransactionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OciRecyclingRecords");
        }
    }
}
