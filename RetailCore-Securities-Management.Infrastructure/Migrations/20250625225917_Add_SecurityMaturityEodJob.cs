using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Add_SecurityMaturityEodJob : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "JournalPayload",
                table: "SecurityTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "JournalResponse",
                table: "SecurityTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SecurityMaturityEodJobs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    SecurityBookingId = table.Column<Guid>(type: "uuid", nullable: false),
                    InstrumentName = table.Column<string>(type: "text", nullable: true),
                    MaturityDate = table.Column<DateOnly>(type: "date", nullable: false),
                    FaceValue = table.Column<decimal>(type: "numeric", nullable: false),
                    CBN_NostroAccount = table.Column<string>(type: "text", nullable: true),
                    FaceValueAccount = table.Column<string>(type: "text", nullable: true),
                    JournalPayload = table.Column<string>(type: "text", nullable: true),
                    JournalResponse = table.Column<string>(type: "text", nullable: true),
                    TransactionReference = table.Column<string>(type: "text", nullable: true),
                    IsSuccessful = table.Column<bool>(type: "boolean", nullable: false),
                    Remarks = table.Column<string>(type: "text", nullable: true),
                    FailureReason = table.Column<string>(type: "text", nullable: true),
                    RetryCount = table.Column<int>(type: "integer", nullable: false),
                    IsFinalFailure = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("PK_SecurityMaturityEodJobs", x => x.Id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SecurityMaturityEodJobs");

            migrationBuilder.DropColumn(
                name: "JournalPayload",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "JournalResponse",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "Narration",
                table: "SecurityTransactions");
        }
    }
}
