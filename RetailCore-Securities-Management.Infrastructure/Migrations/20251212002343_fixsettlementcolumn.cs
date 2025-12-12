using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class fixsettlementcolumn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // SecurityTransactions.SettleDate
            migrationBuilder.AlterColumn<DateOnly>(
                name: "SettleDate",
                table: "SecurityTransactions",
                type: "date",
                nullable: true,
                oldClrType: typeof(DateOnly),
                oldType: "date");

            migrationBuilder.Sql("""
        UPDATE "SecurityTransactions"
        SET "SettleDate" = NULL
        WHERE "SettleDate" = '-infinity';
    """);

            migrationBuilder.AlterColumn<DateOnly>(
                name: "SettleDate",
                table: "SecurityBookings",
                type: "date",
                nullable: true,
                oldClrType: typeof(DateOnly),
                oldType: "date");

            migrationBuilder.Sql("""
        UPDATE "SecurityBookings"
        SET "SettleDate" = NULL
        WHERE "SettleDate" = '-infinity';
    """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<DateOnly>(
                name: "SettleDate",
                table: "SecurityTransactions",
                type: "date",
                nullable: false);

            migrationBuilder.AlterColumn<DateOnly>(
                name: "SettleDate",
                table: "SecurityBookings",
                type: "date",
                nullable: false);
        }
    }
}
