using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddJournalPostingDetailsToSecurityTransaction : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BankCommissionAccount",
                table: "SecurityTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BankFmdqAccount",
                table: "SecurityTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BankInternalAccount",
                table: "SecurityTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CommissionCreditNarration",
                table: "SecurityTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CommissionDebitNarration",
                table: "SecurityTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CommissionJournalRemarks",
                table: "SecurityTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ConsiderationCreditNarration",
                table: "SecurityTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ConsiderationDebitNarration",
                table: "SecurityTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ConsiderationJournalRemarks",
                table: "SecurityTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CustomerAccountNumber",
                table: "SecurityTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FmdqCreditNarration",
                table: "SecurityTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FmdqDebitNarration",
                table: "SecurityTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FmdqJournalRemarks",
                table: "SecurityTransactions",
                type: "text",
                nullable: true);

            //migrationBuilder.AddColumn<string>(
            //    name: "Narration",
            //    table: "SecurityTransactions",
            //    type: "text",
            //    nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BankCommissionAccount",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "BankFmdqAccount",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "BankInternalAccount",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "CommissionCreditNarration",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "CommissionDebitNarration",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "CommissionJournalRemarks",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "ConsiderationCreditNarration",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "ConsiderationDebitNarration",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "ConsiderationJournalRemarks",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "CustomerAccountNumber",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "FmdqCreditNarration",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "FmdqDebitNarration",
                table: "SecurityTransactions");

            migrationBuilder.DropColumn(
                name: "FmdqJournalRemarks",
                table: "SecurityTransactions");

            //migrationBuilder.DropColumn(
            //    name: "Narration",
            //    table: "SecurityTransactions");
        }
    }
}
