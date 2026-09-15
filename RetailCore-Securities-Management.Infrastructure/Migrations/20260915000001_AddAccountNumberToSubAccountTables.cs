using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddAccountNumberToSubAccountTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Stores the CASA account number selected during sub-account creation.
            // This becomes the default debit/credit trade posting account for the sub-account.
            migrationBuilder.AddColumn<string>(
                name: "AccountNumber",
                table: "SubAccounts",
                type: "text",
                nullable: true);

            // Captures the selected account number at request submission time so the
            // authorizer can review it before approving. Bound to SubAccount on approval.
            migrationBuilder.AddColumn<string>(
                name: "AccountNumber",
                table: "SubAccountRequests",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AccountNumber",
                table: "SubAccounts");

            migrationBuilder.DropColumn(
                name: "AccountNumber",
                table: "SubAccountRequests");
        }
    }
}
