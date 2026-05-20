using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class UpdateCustomerTradeAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CustomerPortfolioCategory",
                table: "CustomerTradeGLMappings");

            migrationBuilder.DropColumn(
                name: "CustomerPortfolioCategory",
                table: "CustomerTradeGLMappingRequests");

            migrationBuilder.AddColumn<Guid>(
                name: "SubPortfolioId",
                table: "CustomerTradeGLMappings",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "SubPortfolioId",
                table: "CustomerTradeGLMappingRequests",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateIndex(
                name: "IX_CustomerTradeGLMappings_SubPortfolioId",
                table: "CustomerTradeGLMappings",
                column: "SubPortfolioId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerTradeGLMappingRequests_SubPortfolioId",
                table: "CustomerTradeGLMappingRequests",
                column: "SubPortfolioId");

            migrationBuilder.AddForeignKey(
                name: "FK_CustomerTradeGLMappingRequests_SubPortfolios_SubPortfolioId",
                table: "CustomerTradeGLMappingRequests",
                column: "SubPortfolioId",
                principalTable: "SubPortfolios",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_CustomerTradeGLMappings_SubPortfolios_SubPortfolioId",
                table: "CustomerTradeGLMappings",
                column: "SubPortfolioId",
                principalTable: "SubPortfolios",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CustomerTradeGLMappingRequests_SubPortfolios_SubPortfolioId",
                table: "CustomerTradeGLMappingRequests");

            migrationBuilder.DropForeignKey(
                name: "FK_CustomerTradeGLMappings_SubPortfolios_SubPortfolioId",
                table: "CustomerTradeGLMappings");

            migrationBuilder.DropIndex(
                name: "IX_CustomerTradeGLMappings_SubPortfolioId",
                table: "CustomerTradeGLMappings");

            migrationBuilder.DropIndex(
                name: "IX_CustomerTradeGLMappingRequests_SubPortfolioId",
                table: "CustomerTradeGLMappingRequests");

            migrationBuilder.DropColumn(
                name: "SubPortfolioId",
                table: "CustomerTradeGLMappings");

            migrationBuilder.DropColumn(
                name: "SubPortfolioId",
                table: "CustomerTradeGLMappingRequests");

            migrationBuilder.AddColumn<string>(
                name: "CustomerPortfolioCategory",
                table: "CustomerTradeGLMappings",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CustomerPortfolioCategory",
                table: "CustomerTradeGLMappingRequests",
                type: "text",
                nullable: true);
        }
    }
}
