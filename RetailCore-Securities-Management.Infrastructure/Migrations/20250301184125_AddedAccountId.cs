using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddedAccountId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            

            migrationBuilder.AddColumn<string>(
                name: "AccountId",
                table: "CustomerPortfolios",
                type: "text",
                nullable: true);

           
            migrationBuilder.AddColumn<string>(
                name: "AccountId",
                table: "CustomerPortfolioRequests",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AccountId",
                table: "CustomerPortfolios");

            migrationBuilder.DropColumn(
                name: "AccountId",
                table: "CustomerPortfolioRequests");

            migrationBuilder.AlterColumn<string>(
                name: "CustomerId",
                table: "CustomerPortfolios",
                type: "text",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AlterColumn<string>(
                name: "CustomerId",
                table: "CustomerPortfolioRequests",
                type: "text",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");
        }
    }
}
