using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class UpdateMaturityEodTable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Currency",
                table: "SecurityMaturityEodJobs",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EocRequestModel",
                table: "SecurityMaturityEodJobs",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Status",
                table: "SecurityMaturityEodJobs",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Currency",
                table: "SecurityMaturityEodJobs");

            migrationBuilder.DropColumn(
                name: "EocRequestModel",
                table: "SecurityMaturityEodJobs");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "SecurityMaturityEodJobs");
        }
    }
}
