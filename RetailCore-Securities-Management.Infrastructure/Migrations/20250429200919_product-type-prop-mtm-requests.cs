using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class producttypepropmtmrequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Comment",
                table: "MarkToMarketRequests",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ProductType",
                table: "MarkToMarketRequests",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Comment",
                table: "MarkToMarketRequests");

            migrationBuilder.DropColumn(
                name: "ProductType",
                table: "MarkToMarketRequests");
        }
    }
}
