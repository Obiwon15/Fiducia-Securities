using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class OciRecycledToSecurityTransaction : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // OciRecycled: set to true by the OCI Recycling Engine after processing a FVOCI sell.
            // Prevents double-recycling when the EOD job is retried.
            migrationBuilder.AddColumn<bool>(
                name: "OciRecycled",
                table: "SecurityTransactions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Index to make the EOD query (Sell + Settled + OciRecycled=false) fast.
            migrationBuilder.CreateIndex(
                name: "IX_SecurityTransactions_OciRecycled",
                table: "SecurityTransactions",
                column: "OciRecycled");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SecurityTransactions_OciRecycled",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "OciRecycled",
                table: "SecurityTransactions");
        }
    }
}
