using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddedIntrestAccrural : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_PledgeInstrument",
                table: "PledgeInstrument");

            migrationBuilder.RenameTable(
                name: "PledgeInstrument",
                newName: "PledgeInstruments");

            migrationBuilder.AddPrimaryKey(
                name: "PK_PledgeInstruments",
                table: "PledgeInstruments",
                column: "Id");

            migrationBuilder.CreateTable(
                name: "InterestAccruals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SecurityCode = table.Column<string>(type: "text", nullable: true),
                    AccrualDate = table.Column<DateOnly>(type: "date", nullable: false),
                    DailyAccrualAmount = table.Column<decimal>(type: "numeric", nullable: false),
                    CumulativeAccruedInterest = table.Column<decimal>(type: "numeric", nullable: false),
                    FaceValue = table.Column<decimal>(type: "numeric", nullable: false),
                    CouponRate = table.Column<decimal>(type: "numeric", nullable: true),
                    NextCouponDate = table.Column<DateOnly>(type: "date", nullable: false),
                    MaturityDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Portfolio = table.Column<string>(type: "text", nullable: true),
                    TransactionReference = table.Column<string>(type: "text", nullable: true),
                    DayCountBasis = table.Column<int>(type: "integer", nullable: false),
                    Currency = table.Column<string>(type: "text", nullable: true),
                    PortfolioTypeCategory = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    ProcessingJobId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProcessingDate = table.Column<DateOnly>(type: "date", nullable: false),
                    NextBusinessDay = table.Column<DateOnly>(type: "date", nullable: true),
                    DaysAccrued = table.Column<int>(type: "integer", nullable: false),
                    IsHolidayPeriod = table.Column<bool>(type: "boolean", nullable: false),
                    JournalPostingStatus = table.Column<string>(type: "text", nullable: true),
                    JournalPostingError = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InterestAccruals", x => x.Id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InterestAccruals");

            migrationBuilder.DropPrimaryKey(
                name: "PK_PledgeInstruments",
                table: "PledgeInstruments");

            migrationBuilder.RenameTable(
                name: "PledgeInstruments",
                newName: "PledgeInstrument");

            migrationBuilder.AddPrimaryKey(
                name: "PK_PledgeInstrument",
                table: "PledgeInstrument",
                column: "Id");
        }
    }
}
