using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerTradeAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CustomerTradeGLMappingRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Request = table.Column<string>(type: "text", nullable: true),
                    RequestType = table.Column<int>(type: "integer", nullable: false),
                    InitiatorId = table.Column<Guid>(type: "uuid", nullable: false),
                    InitiatorName = table.Column<string>(type: "text", nullable: true),
                    RequestStatus = table.Column<int>(type: "integer", nullable: false),
                    MetaInfo = table.Column<string>(type: "text", nullable: true),
                    LastComment = table.Column<string>(type: "text", nullable: true),
                    Reason = table.Column<string>(type: "text", nullable: true),
                    CustomerTradeGLMappingId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecentlyUpdated = table.Column<bool>(type: "boolean", nullable: false),
                    RecentlyUpdatedMeta = table.Column<string>(type: "text", nullable: true),
                    CustomerPortfolioCategory = table.Column<string>(type: "text", nullable: true),
                    SecurityCategory = table.Column<int>(type: "integer", nullable: false),
                    CustomerSecuritiesAssetAccount = table.Column<string>(type: "text", nullable: true),
                    CustomerSecuritiesAssetAccountName = table.Column<string>(type: "text", nullable: true),
                    CustomerAccruedInterestAccount = table.Column<string>(type: "text", nullable: true),
                    CustomerAccruedInterestAccountName = table.Column<string>(type: "text", nullable: true),
                    CustomerSettlementControlAccount = table.Column<string>(type: "text", nullable: true),
                    CustomerSettlementControlAccountName = table.Column<string>(type: "text", nullable: true),
                    PendingSettlementAccount = table.Column<string>(type: "text", nullable: true),
                    PendingSettlementAccountName = table.Column<string>(type: "text", nullable: true),
                    FailedSettlementAccount = table.Column<string>(type: "text", nullable: true),
                    FailedSettlementAccountName = table.Column<string>(type: "text", nullable: true),
                    SuspenseAccount = table.Column<string>(type: "text", nullable: true),
                    SuspenseAccountName = table.Column<string>(type: "text", nullable: true),
                    ReversalAccount = table.Column<string>(type: "text", nullable: true),
                    ReversalAccountName = table.Column<string>(type: "text", nullable: true),
                    TradeReceivableAccount = table.Column<string>(type: "text", nullable: true),
                    TradeReceivableAccountName = table.Column<string>(type: "text", nullable: true),
                    TradePayableAccount = table.Column<string>(type: "text", nullable: true),
                    TradePayableAccountName = table.Column<string>(type: "text", nullable: true),
                    ExternalSettlementAccount = table.Column<string>(type: "text", nullable: true),
                    ExternalSettlementAccountName = table.Column<string>(type: "text", nullable: true),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
                    Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved_By = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerTradeGLMappingRequests", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CustomerTradeGLMappings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerPortfolioCategory = table.Column<string>(type: "text", nullable: true),
                    SecurityCategory = table.Column<int>(type: "integer", nullable: false),
                    CustomerSecuritiesAssetAccount = table.Column<string>(type: "text", nullable: true),
                    CustomerSecuritiesAssetAccountName = table.Column<string>(type: "text", nullable: true),
                    CustomerAccruedInterestAccount = table.Column<string>(type: "text", nullable: true),
                    CustomerAccruedInterestAccountName = table.Column<string>(type: "text", nullable: true),
                    CustomerSettlementControlAccount = table.Column<string>(type: "text", nullable: true),
                    CustomerSettlementControlAccountName = table.Column<string>(type: "text", nullable: true),
                    PendingSettlementAccount = table.Column<string>(type: "text", nullable: true),
                    PendingSettlementAccountName = table.Column<string>(type: "text", nullable: true),
                    FailedSettlementAccount = table.Column<string>(type: "text", nullable: true),
                    FailedSettlementAccountName = table.Column<string>(type: "text", nullable: true),
                    SuspenseAccount = table.Column<string>(type: "text", nullable: true),
                    SuspenseAccountName = table.Column<string>(type: "text", nullable: true),
                    ReversalAccount = table.Column<string>(type: "text", nullable: true),
                    ReversalAccountName = table.Column<string>(type: "text", nullable: true),
                    TradeReceivableAccount = table.Column<string>(type: "text", nullable: true),
                    TradeReceivableAccountName = table.Column<string>(type: "text", nullable: true),
                    TradePayableAccount = table.Column<string>(type: "text", nullable: true),
                    TradePayableAccountName = table.Column<string>(type: "text", nullable: true),
                    ExternalSettlementAccount = table.Column<string>(type: "text", nullable: true),
                    ExternalSettlementAccountName = table.Column<string>(type: "text", nullable: true),
                    State = table.Column<int>(type: "integer", nullable: false),
                    RecentlyUpdated = table.Column<bool>(type: "boolean", nullable: false),
                    RecentlyUpdatedMeta = table.Column<string>(type: "text", nullable: true),
                    CustomerTradeGLMappingRequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Created_By = table.Column<string>(type: "text", nullable: true),
                    Created_By_Id = table.Column<string>(type: "text", nullable: true),
                    Created_By_Branch = table.Column<string>(type: "text", nullable: true),
                    Created_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    Created_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Updated_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false),
                    Deleted_By_Id = table.Column<string>(type: "text", nullable: true),
                    Deleted_At = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Approved_By = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_Branch_Id = table.Column<string>(type: "text", nullable: true),
                    Approved_By_BranchName = table.Column<string>(type: "text", nullable: true),
                    ApprovedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Department = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerTradeGLMappings", x => x.Id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CustomerTradeGLMappingRequests");

            migrationBuilder.DropTable(
                name: "CustomerTradeGLMappings");
        }
    }
}
