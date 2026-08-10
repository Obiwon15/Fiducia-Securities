using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddMtmEligibilityIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_SecurityBookings_Portfolio_Type_Category",
                table: "SecurityBookings",
                column: "Portfolio_Type_Category");

            migrationBuilder.CreateIndex(
                name: "IX_SecurityBookings_ProductId",
                table: "SecurityBookings",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_SecurityBookings_SubPortfolioId",
                table: "SecurityBookings",
                column: "SubPortfolioId");

            migrationBuilder.CreateIndex(
                name: "IX_MarkToMarketInstruments_InstrumentName",
                table: "MarkToMarketInstruments",
                column: "InstrumentName");

            migrationBuilder.CreateIndex(
                name: "IX_MarkToMarketInstruments_ProductType_Updated_At",
                table: "MarkToMarketInstruments",
                columns: new[] { "ProductType", "Updated_At" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SecurityBookings_Portfolio_Type_Category",
                table: "SecurityBookings");

            migrationBuilder.DropIndex(
                name: "IX_SecurityBookings_ProductId",
                table: "SecurityBookings");

            migrationBuilder.DropIndex(
                name: "IX_SecurityBookings_SubPortfolioId",
                table: "SecurityBookings");

            migrationBuilder.DropIndex(
                name: "IX_MarkToMarketInstruments_InstrumentName",
                table: "MarkToMarketInstruments");

            migrationBuilder.DropIndex(
                name: "IX_MarkToMarketInstruments_ProductType_Updated_At",
                table: "MarkToMarketInstruments");
        }
    }
}
