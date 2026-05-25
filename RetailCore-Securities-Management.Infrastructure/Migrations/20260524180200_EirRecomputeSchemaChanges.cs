using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class EirRecomputeSchemaChanges : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ── 1. Add EIR recompute fields to SecurityBookings ──────────────────
            // EIR_Recompute_Flag: set by Phase 1 on BUY settlement; cleared by Phase 3.
            migrationBuilder.AddColumn<bool>(
                name: "EIR_Recompute_Flag",
                table: "SecurityBookings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // EIR_Last_Recompute_Date: stamped by Phase 3 after each successful EIR recompute.
            migrationBuilder.AddColumn<DateOnly>(
                name: "EIR_Last_Recompute_Date",
                table: "SecurityBookings",
                type: "date",
                nullable: true);

            // ── 2. Drop NeedsEirRecompute from SubPortfolios ─────────────────────
            // Holding-level EIR_Recompute_Flag is the single source of truth per PRD §3.
            migrationBuilder.DropColumn(
                name: "NeedsEirRecompute",
                table: "SubPortfolios");

            // ── 3. Create EirRecomputeAuditLogs table (PRD §9) ──────────────────
            migrationBuilder.CreateTable(
                name: "EirRecomputeAuditLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BookingId = table.Column<Guid>(type: "uuid", nullable: false),
                    Portfolio = table.Column<int>(type: "integer", nullable: false),
                    SubPortfolioId = table.Column<Guid>(type: "uuid", nullable: true),
                    InstrumentCode = table.Column<string>(type: "text", nullable: true),
                    PreviousEIR = table.Column<decimal>(type: "numeric", nullable: false),
                    NewEIR = table.Column<decimal>(type: "numeric", nullable: false),
                    BookValueUsed = table.Column<decimal>(type: "numeric", nullable: false),
                    FaceValueUsed = table.Column<decimal>(type: "numeric", nullable: false),
                    RemainingTenorDays = table.Column<int>(type: "integer", nullable: false),
                    ToleranceUsed = table.Column<decimal>(type: "numeric", nullable: false),
                    IterationsCount = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    FailureReason = table.Column<string>(type: "text", nullable: true),
                    BatchId = table.Column<string>(type: "text", nullable: true),
                    Timestamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EirRecomputeAuditLogs", x => x.Id);
                });

            // Index on BookingId for fast per-holding audit history queries
            migrationBuilder.CreateIndex(
                name: "IX_EirRecomputeAuditLogs_BookingId",
                table: "EirRecomputeAuditLogs",
                column: "BookingId");

            // Index on BatchId for batch-level audit queries
            migrationBuilder.CreateIndex(
                name: "IX_EirRecomputeAuditLogs_BatchId",
                table: "EirRecomputeAuditLogs",
                column: "BatchId");

            // Index on EIR_Recompute_Flag for Phase 3 query performance
            migrationBuilder.CreateIndex(
                name: "IX_SecurityBookings_EIR_Recompute_Flag",
                table: "SecurityBookings",
                column: "EIR_Recompute_Flag");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "EirRecomputeAuditLogs");

            migrationBuilder.DropIndex(
                name: "IX_SecurityBookings_EIR_Recompute_Flag",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "EIR_Recompute_Flag",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "EIR_Last_Recompute_Date",
                table: "SecurityBookings");

            migrationBuilder.AddColumn<bool>(
                name: "NeedsEirRecompute",
                table: "SubPortfolios",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }
    }
}
