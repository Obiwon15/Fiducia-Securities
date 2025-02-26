using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailCore_Securities_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class portfoliocategory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PortfolioCategories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Category = table.Column<int>(type: "integer", nullable: false),
                    Sub_Category = table.Column<int>(type: "integer", nullable: false),
                    FaceValueAccount = table.Column<string>(type: "text", nullable: true),
                    CouponRecievableAccount = table.Column<string>(type: "text", nullable: true),
                    Discount_PremiumAccount = table.Column<string>(type: "text", nullable: true),
                    PorLAccount = table.Column<string>(type: "text", nullable: true),
                    NewInvestmentAccount = table.Column<string>(type: "text", nullable: true),
                    Mtm_Adjustment_Account = table.Column<string>(type: "text", nullable: true),
                    CBN_NostroAccount = table.Column<string>(type: "text", nullable: true),
                    ReserveAccount = table.Column<string>(type: "text", nullable: true),
                    PortfolioRequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<int>(type: "integer", nullable: false),
                    RecentlyUpdated = table.Column<bool>(type: "boolean", nullable: false),
                    RecentlyUpdatedMeta = table.Column<string>(type: "text", nullable: true),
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
                    table.PrimaryKey("PK_PortfolioCategories", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PortfolioCategoryRequests",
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
                    PortfolioCategoryId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecentUpdated = table.Column<bool>(type: "boolean", nullable: false),
                    RecentlyUpdatedMeta = table.Column<string>(type: "text", nullable: true),
                    Reason = table.Column<string>(type: "text", nullable: true),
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
                    table.PrimaryKey("PK_PortfolioCategoryRequests", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PortfolioCategoryActivityLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: true),
                    PortfolioCategoryRequestId = table.Column<Guid>(type: "uuid", nullable: true),
                    PortfolioCategoryId = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("PK_PortfolioCategoryActivityLogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PortfolioCategoryActivityLogs_PortfolioCategories_Portfolio~",
                        column: x => x.PortfolioCategoryId,
                        principalTable: "PortfolioCategories",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_PortfolioCategoryActivityLogs_PortfolioCategoryRequests_Por~",
                        column: x => x.PortfolioCategoryRequestId,
                        principalTable: "PortfolioCategoryRequests",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_PortfolioCategoryActivityLogs_PortfolioCategoryId",
                table: "PortfolioCategoryActivityLogs",
                column: "PortfolioCategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_PortfolioCategoryActivityLogs_PortfolioCategoryRequestId",
                table: "PortfolioCategoryActivityLogs",
                column: "PortfolioCategoryRequestId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PortfolioCategoryActivityLogs");

            migrationBuilder.DropTable(
                name: "PortfolioCategories");

            migrationBuilder.DropTable(
                name: "PortfolioCategoryRequests");
        }
    }
}
