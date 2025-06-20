using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class updateProductTable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            //migrationBuilder.AddColumn<string>(
            //    name: "DestinationCasaAccount",
            //    table: "SecurityTransactions",
            //    type: "text",
            //    nullable: true);

            //migrationBuilder.AddColumn<bool>(
            //    name: "IsCompleted",
            //    table: "SecurityTransactions",
            //    type: "boolean",
            //    nullable: false,
            //    defaultValue: false);

            //migrationBuilder.AddColumn<bool>(
            //    name: "IsJournalPosted",
            //    table: "SecurityTransactions",
            //    type: "boolean",
            //    nullable: false,
            //    defaultValue: false);

            //migrationBuilder.AddColumn<string>(
            //    name: "Narration",
            //    table: "SecurityTransactions",
            //    type: "text",
            //    nullable: true);

            //migrationBuilder.AddColumn<string>(
            //    name: "TransactionId",
            //    table: "SecurityTransactions",
            //    type: "text",
            //    nullable: true);

            //migrationBuilder.AddColumn<int>(
            //    name: "TransactionType",
            //    table: "SecurityTransactions",
            //    type: "integer",
            //    nullable: true);

            //migrationBuilder.AddColumn<string>(
            //    name: "Currency",
            //    table: "SecurityBookings",
            //    type: "text",
            //    nullable: true);

            //migrationBuilder.AddColumn<decimal>(
            //    name: "CurrentAccruedInterest",
            //    table: "SecurityBookings",
            //    type: "numeric",
            //    nullable: false,
            //    defaultValue: 0m);

            //migrationBuilder.AddColumn<string>(
            //    name: "CustomerInvestmentAccount",
            //    table: "SecurityBookings",
            //    type: "text",
            //    nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Commsission",
                table: "Products",
                type: "text",
                nullable: true);

            //migrationBuilder.AddColumn<decimal>(
            //    name: "CurrentAccruedInterest",
            //    table: "Products",
            //    type: "numeric",
            //    nullable: false,
            //    defaultValue: 0m);

            //migrationBuilder.AddColumn<string>(
            //    name: "ExpenseAccount",
            //    table: "Products",
            //    type: "text",
            //    nullable: true);

            //migrationBuilder.AddColumn<string>(
            //    name: "InterestAccount",
            //    table: "Products",
            //    type: "text",
            //    nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SecAndFmdqCharge",
                table: "Products",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Commsission",
                table: "ProductRequests",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SecAndFmdqCharge",
                table: "ProductRequests",
                type: "text",
                nullable: true);

            //migrationBuilder.AddColumn<int>(
            //    name: "CouponFrequency",
            //    table: "CouponSchedules",
            //    type: "integer",
            //    nullable: false,
            //    defaultValue: 0);

            //migrationBuilder.AddColumn<decimal>(
            //    name: "CouponRate",
            //    table: "CouponSchedules",
            //    type: "numeric",
            //    nullable: false,
            //    defaultValue: 0m);

            //migrationBuilder.AddColumn<string>(
            //    name: "Currency",
            //    table: "CouponSchedules",
            //    type: "text",
            //    nullable: true);

            //migrationBuilder.AddColumn<string>(
            //    name: "DayCountBasis",
            //    table: "CouponSchedules",
            //    type: "text",
            //    nullable: true);

            //migrationBuilder.AddColumn<bool>(
            //    name: "IsProcessed",
            //    table: "CouponSchedules",
            //    type: "boolean",
            //    nullable: false,
            //    defaultValue: false);

            //migrationBuilder.AddColumn<decimal>(
            //    name: "ProcessedAmount",
            //    table: "CouponSchedules",
            //    type: "numeric",
            //    nullable: true);

            //migrationBuilder.AddColumn<DateOnly>(
            //    name: "ProcessedDate",
            //    table: "CouponSchedules",
            //    type: "date",
            //    nullable: true);

            //migrationBuilder.AddColumn<string>(
            //    name: "SecurityCode",
            //    table: "CouponSchedules",
            //    type: "text",
            //    nullable: true);

            //migrationBuilder.CreateTable(
            //    name: "InterestAccruals",
            //    columns: table => new
            //    {
            //        Id = table.Column<Guid>(type: "uuid", nullable: false),
            //        SecurityBookingId = table.Column<Guid>(type: "uuid", nullable: false),
            //        SecurityCode = table.Column<string>(type: "text", nullable: true),
            //        AccrualDate = table.Column<DateOnly>(type: "date", nullable: false),
            //        DailyAccrualAmount = table.Column<decimal>(type: "numeric", nullable: false),
            //        CumulativeAccruedInterest = table.Column<decimal>(type: "numeric", nullable: false),
            //        FaceValue = table.Column<decimal>(type: "numeric", nullable: false),
            //        CouponRate = table.Column<decimal>(type: "numeric", nullable: true),
            //        NextCouponDate = table.Column<DateOnly>(type: "date", nullable: false),
            //        MaturityDate = table.Column<DateOnly>(type: "date", nullable: false),
            //        Portfolio = table.Column<string>(type: "text", nullable: true),
            //        TransactionReference = table.Column<string>(type: "text", nullable: true),
            //        DayCountBasis = table.Column<int>(type: "integer", nullable: false),
            //        Currency = table.Column<string>(type: "text", nullable: true),
            //        PortfolioTypeCategory = table.Column<int>(type: "integer", nullable: false),
            //        IsActive = table.Column<bool>(type: "boolean", nullable: false),
            //        ProcessingJobId = table.Column<Guid>(type: "uuid", nullable: false),
            //        ProcessingDate = table.Column<DateOnly>(type: "date", nullable: false),
            //        NextBusinessDay = table.Column<DateOnly>(type: "date", nullable: true),
            //        DaysAccrued = table.Column<int>(type: "integer", nullable: false),
            //        IsHolidayPeriod = table.Column<bool>(type: "boolean", nullable: false),
            //        JournalPostingStatus = table.Column<string>(type: "text", nullable: true),
            //        BookingType = table.Column<int>(type: "integer", nullable: false),
            //        Position = table.Column<decimal>(type: "numeric", nullable: false),
            //        JournalPostingError = table.Column<string>(type: "text", nullable: true),
            //        Created_By = table.Column<string>(type: "text", nullable: true),
            //        Created_By_Id = table.Column<string>(type: "text", nullable: true),
            //        Created_By_Branch = table.Column<string>(type: "text", nullable: true),
            //        Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
            //        Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
            //        Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
            //        Deleted = table.Column<bool>(type: "boolean", nullable: false),
            //        Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
            //        Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
            //        Approved_By = table.Column<string>(type: "text", nullable: true),
            //        Approved_By_Id = table.Column<string>(type: "text", nullable: true),
            //        Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
            //        Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
            //        ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
            //        Department = table.Column<string>(type: "text", nullable: true)
            //    },
            //    constraints: table =>
            //    {
            //        table.PrimaryKey("PK_InterestAccruals", x => x.Id);
            //    });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InterestAccruals");

            migrationBuilder.DropColumn(
                name: "DestinationCasaAccount",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "IsCompleted",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "IsJournalPosted",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "Narration",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "TransactionId",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "TransactionType",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "Currency",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "CurrentAccruedInterest",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "CustomerInvestmentAccount",
                table: "SecurityBookings");

            migrationBuilder.DropColumn(
                name: "Commsission",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "CurrentAccruedInterest",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "ExpenseAccount",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "InterestAccount",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "SecAndFmdqCharge",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "Commsission",
                table: "ProductRequests");

            migrationBuilder.DropColumn(
                name: "SecAndFmdqCharge",
                table: "ProductRequests");

            migrationBuilder.DropColumn(
                name: "CouponFrequency",
                table: "CouponSchedules");

            migrationBuilder.DropColumn(
                name: "CouponRate",
                table: "CouponSchedules");

            migrationBuilder.DropColumn(
                name: "Currency",
                table: "CouponSchedules");

            migrationBuilder.DropColumn(
                name: "DayCountBasis",
                table: "CouponSchedules");

            migrationBuilder.DropColumn(
                name: "IsProcessed",
                table: "CouponSchedules");

            migrationBuilder.DropColumn(
                name: "ProcessedAmount",
                table: "CouponSchedules");

            migrationBuilder.DropColumn(
                name: "ProcessedDate",
                table: "CouponSchedules");

            migrationBuilder.DropColumn(
                name: "SecurityCode",
                table: "CouponSchedules");
        }
    }
}
