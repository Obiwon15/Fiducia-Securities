using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class pledgeinstrumentsupdates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CounterPartyId",
                table: "PledgeInstruments",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CounterPartyName",
                table: "PledgeInstruments",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Portfolio_Type_Category",
                table: "PledgeInstruments",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Portfolio_Type_Sub_Category",
                table: "PledgeInstruments",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "RequestId",
                table: "PledgeInstruments",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CounterPartyId",
                table: "PledgeInstruments");

            migrationBuilder.DropColumn(
                name: "CounterPartyName",
                table: "PledgeInstruments");

            migrationBuilder.DropColumn(
                name: "Portfolio_Type_Category",
                table: "PledgeInstruments");

            migrationBuilder.DropColumn(
                name: "Portfolio_Type_Sub_Category",
                table: "PledgeInstruments");

            migrationBuilder.DropColumn(
                name: "RequestId",
                table: "PledgeInstruments");
        }
    }
}
