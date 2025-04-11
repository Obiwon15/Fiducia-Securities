using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class customerpaymenttype : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CustomerTransactionType",
                table: "SecurityTransactions",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CustomerTransactionType",
                table: "SecurityTransactions");
        }
    }
}
