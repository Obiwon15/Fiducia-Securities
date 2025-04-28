using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class closingratemmtentity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ClosingDate",
                table: "MarkToMarketInstruments");

            migrationBuilder.AddColumn<decimal>(
                name: "ClosingRate",
                table: "MarkToMarketInstruments",
                type: "numeric",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ClosingRate",
                table: "MarkToMarketInstruments");

            migrationBuilder.AddColumn<DateOnly>(
                name: "ClosingDate",
                table: "MarkToMarketInstruments",
                type: "date",
                nullable: true);
        }
    }
}
