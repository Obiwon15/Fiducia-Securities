using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class UpdateMaturityEodJobTable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Category",
                table: "SecurityMaturityEodJobs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "NewInvestmentAccount",
                table: "SecurityMaturityEodJobs",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SecurityName",
                table: "SecurityMaturityEodJobs",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Category",
                table: "SecurityMaturityEodJobs");

            migrationBuilder.DropColumn(
                name: "NewInvestmentAccount",
                table: "SecurityMaturityEodJobs");

            migrationBuilder.DropColumn(
                name: "SecurityName",
                table: "SecurityMaturityEodJobs");
        }
    }
}
