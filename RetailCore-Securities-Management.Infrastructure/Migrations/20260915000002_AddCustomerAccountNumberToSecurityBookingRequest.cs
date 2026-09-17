using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerAccountNumberToSecurityBookingRequest : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Stores the CASA account number selected by the Treasury Ops/Trader at trade
            // submission time. Surfaced directly on the request record so the authorizer's
            // review screen can display Account Number without deserialising the MetaInfo JSON.
            // The value may differ from the sub-account's permanent default account when the
            // trader overrides the pre-populated default for a specific trade.
            migrationBuilder.AddColumn<string>(
                name: "CustomerAccountNumber",
                table: "SecurityBookingRequests",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CustomerAccountNumber",
                table: "SecurityBookingRequests");
        }
    }
}
